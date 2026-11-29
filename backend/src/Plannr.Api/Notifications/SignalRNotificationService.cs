using Microsoft.AspNetCore.SignalR;
using Plannr.Api.Contracts;
using Plannr.Api.Hubs;
using Plannr.Data.Entities;

namespace Plannr.Api.Notifications;

/// <summary>
/// Tells the user's open apps through the live connection (§3 ⑬-⑭). If no app
/// is open the message goes nowhere, which isn't an error: the card is in the
/// wishlist next time. A push to a closed app comes in M7.
/// </summary>
public sealed class SignalRNotificationService(IHubContext<UpdatesHub, IUpdatesClient> hub) : INotificationService
{
    private readonly IHubContext<UpdatesHub, IUpdatesClient> _hub = hub;

    public Task CaptureFinishedAsync(Capture capture, CancellationToken cancellationToken = default) =>
        _hub.Clients.User(capture.UserId).CaptureFinished(new CaptureFinishedMessage(
            capture.Id, capture.Status, capture.Card?.Id, capture.FailureMessage, capture.FailureReference));
}
