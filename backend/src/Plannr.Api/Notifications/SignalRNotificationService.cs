using Microsoft.AspNetCore.SignalR;
using Plannr.Api.Contracts;
using Plannr.Api.Hubs;
using Plannr.Data.Entities;

namespace Plannr.Api.Notifications;

/// <summary>
/// Tells the users' open apps through the live connection (§3 ⑬-⑭, §13). A
/// message to someone with no app open goes nowhere, which isn't an error:
/// they see the change next time they look.
/// </summary>
public sealed class SignalRNotificationService(IHubContext<UpdatesHub, IUpdatesClient> hub) : INotificationService
{
    // TODO(R6.3): push as well as the live message, every time; the app hides it while open (docs/guides/rest-of-server.md).
    private readonly IHubContext<UpdatesHub, IUpdatesClient> _hub = hub;

    public Task CaptureFinishedAsync(Capture capture, CancellationToken cancellationToken = default) =>
        _hub.Clients.User(capture.UserId).CaptureFinished(new CaptureFinishedMessage(
            capture.Id, capture.Status, capture.Card?.Id, capture.FailureMessage, capture.FailureReference));

    // Users(...): every open connection of every user listed (SubUserIdProvider says whose a connection is).
    public Task PlanCreatedAsync(IReadOnlyList<string> userIds, PlanCreatedMessage message, CancellationToken cancellationToken = default) =>
        userIds.Count == 0 ? Task.CompletedTask : _hub.Clients.Users(userIds).PlanCreated(message);

    public Task PlanAnsweredAsync(string organiserId, PlanAnsweredMessage message, CancellationToken cancellationToken = default) =>
        _hub.Clients.User(organiserId).PlanAnswered(message);

    public Task PlanGoingChangedAsync(IReadOnlyList<string> userIds, PlanGoingChangedMessage message, CancellationToken cancellationToken = default) =>
        userIds.Count == 0 ? Task.CompletedTask : _hub.Clients.Users(userIds).PlanGoingChanged(message);

    public Task PlanStatusChangedAsync(IReadOnlyList<string> userIds, PlanStatusChangedMessage message, CancellationToken cancellationToken = default) =>
        userIds.Count == 0 ? Task.CompletedTask : _hub.Clients.Users(userIds).PlanStatusChanged(message);

    public Task GroupMembersChangedAsync(IReadOnlyList<string> userIds, GroupMembersChangedMessage message, CancellationToken cancellationToken = default) =>
        userIds.Count == 0 ? Task.CompletedTask : _hub.Clients.Users(userIds).GroupMembersChanged(message);
}
