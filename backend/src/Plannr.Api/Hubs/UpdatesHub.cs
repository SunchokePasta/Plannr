using Microsoft.AspNetCore.SignalR;
using Plannr.Api.Contracts;

namespace Plannr.Api.Hubs;

/// <summary>
/// The messages the server can send to an open app, written as an interface
/// so sending one is a call the compiler checks rather than a name in quotes.
/// The method names are the message names the app listens for.
/// </summary>
public interface IUpdatesClient
{
    Task CaptureFinished(CaptureFinishedMessage message);

    // R5: plans and groups (§13).
    Task PlanCreated(PlanCreatedMessage message);

    Task PlanAnswered(PlanAnsweredMessage message);

    Task PlanGoingChanged(PlanGoingChangedMessage message);

    Task PlanStatusChanged(PlanStatusChangedMessage message);

    Task GroupMembersChanged(GroupMembersChangedMessage message);
}

/// <summary>
/// The live connection an open app keeps (§3 ⑭). It needs the login, like
/// every endpoint; the app only listens, so it has no methods of its own.
/// Messages are addressed to a user, so every phone they're logged in on hears.
/// </summary>
public sealed class UpdatesHub : Hub<IUpdatesClient>
{
    public const string Path = "/hubs/updates";
}
