namespace Plannr.Services.Exceptions;

/// <summary>
/// The caller can see the thing but may not do this to it, e.g. confirming a
/// plan they didn't organise (M7). The error middleware answers 403 with
/// <see cref="UserMessage"/>. Nothing throws it in M3: a card has one owner,
/// who can do everything to it.
/// </summary>
/// <param name="userMessage">Safe to show, and specific: "Only the organiser can confirm this plan."</param>
/// <param name="detail">For the log: who tried what, on which.</param>
public sealed class NotAllowedException(string userMessage, string detail)
    : Exception(detail)
{
    /// <summary>Safe to show a user, as-is.</summary>
    public string UserMessage { get; } = userMessage;
}
