using Microsoft.AspNetCore.SignalR;
using Plannr.Api.Contracts;
using Plannr.Api.Hubs;
using Plannr.Data.Entities;

namespace Plannr.Api.Notifications;

/// <summary>
/// Tells users through both routes (§3 ⑬-⑱, §13): the live message to their
/// open apps, and (R6) a push for their phones, every time, which the app
/// hides while it's open (D61). A live message to someone with no app open
/// goes nowhere, which isn't an error; a push is queued and sent in the
/// background (<see cref="PushSender"/>), so it never slows the caller.
/// </summary>
public sealed class SignalRNotificationService(IHubContext<UpdatesHub, IUpdatesClient> hub, PushQueue pushes) : INotificationService
{
    private readonly IHubContext<UpdatesHub, IUpdatesClient> _hub = hub;
    private readonly PushQueue _pushes = pushes;

    public async Task CaptureFinishedAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        await _hub.Clients.User(capture.UserId).CaptureFinished(new CaptureFinishedMessage(
            capture.Id, capture.Status, capture.Card?.Id, capture.FailureMessage, capture.FailureReference));
        _pushes.Add(PushWording.CardFinished(capture));
    }

    // Users(...): every open connection of every user listed (SubUserIdProvider says whose a connection is).
    public async Task PlanCreatedAsync(IReadOnlyList<string> userIds, PlanCreatedMessage message, CancellationToken cancellationToken = default)
    {
        if (userIds.Count > 0)
        {
            await _hub.Clients.Users(userIds).PlanCreated(message);
            _pushes.Add(PushWording.PlanCreated(userIds, message));
        }
    }

    public async Task PlanAnsweredAsync(string organiserId, PlanAnsweredMessage message, CancellationToken cancellationToken = default)
    {
        await _hub.Clients.User(organiserId).PlanAnswered(message);
        _pushes.Add(PushWording.PlanAnswered(organiserId, message));
    }

    /// <summary>Live only: in a busy group it would buzz everyone's phone all day (D68).</summary>
    public Task PlanGoingChangedAsync(IReadOnlyList<string> userIds, PlanGoingChangedMessage message, CancellationToken cancellationToken = default) =>
        userIds.Count == 0 ? Task.CompletedTask : _hub.Clients.Users(userIds).PlanGoingChanged(message);

    public async Task PlanStatusChangedAsync(IReadOnlyList<string> userIds, PlanStatusChangedMessage message, CancellationToken cancellationToken = default)
    {
        if (userIds.Count > 0)
        {
            await _hub.Clients.Users(userIds).PlanStatusChanged(message);
            _pushes.Add(PushWording.PlanStatusChanged(userIds, message));
        }
    }

    /// <summary>Live to everyone listed; pushed only to someone removed or made owner.</summary>
    public async Task GroupMembersChangedAsync(IReadOnlyList<string> userIds, GroupMembersChangedMessage message, CancellationToken cancellationToken = default)
    {
        if (userIds.Count > 0)
        {
            await _hub.Clients.Users(userIds).GroupMembersChanged(message);
            if (PushWording.GroupMembersChanged(userIds, message) is { } push)
            {
                _pushes.Add(push);
            }
        }
    }
}
