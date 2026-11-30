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
    // TODO(R6.3): push as well as the live message, every time; the app hides it while open (docs/guides/rest-of-server.md).
    private readonly IHubContext<UpdatesHub, IUpdatesClient> _hub = hub;

    public Task CaptureFinishedAsync(Capture capture, CancellationToken cancellationToken = default) =>
        _hub.Clients.User(capture.UserId).CaptureFinished(new CaptureFinishedMessage(
            capture.Id, capture.Status, capture.Card?.Id, capture.FailureMessage, capture.FailureReference));
}
