using Microsoft.AspNetCore.SignalR;
using Plannr.Api.Contracts;

namespace Plannr.Api.Hubs;

/// <summary>
/// The messages the server can send to an open app, written as an interface
/// so sending one is a call the compiler checks rather than a name in quotes.
/// M7 adds the plan messages (a new plan, an answer, a confirmed date).
/// </summary>
public interface IUpdatesClient
{
    // TODO(R5.1): the plan messages (docs/guides/rest-of-server.md).
    Task CaptureFinished(CaptureFinishedMessage message);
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
