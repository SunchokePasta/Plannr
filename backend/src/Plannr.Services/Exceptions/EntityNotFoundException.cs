namespace Plannr.Services.Exceptions;

/// <summary>
/// The thing asked for doesn't exist, or isn't the caller's: they're never
/// told which, so nobody can find out what exists by trying ids. The error
/// middleware answers 404 with <see cref="UserMessage"/>.
///
/// As with <see cref="CaptureException"/>, <see cref="Exception.Message"/> is
/// for the log and may name ids; <see cref="UserMessage"/> is safe to show.
/// </summary>
/// <param name="thing">What the user would call it: "card", later "group", "plan", "invite".</param>
/// <param name="detail">For the log: which one, and for whom.</param>
public sealed class EntityNotFoundException(string thing, string detail)
    : Exception($"No {thing} found: {detail}.")
{
    /// <summary>Safe to show a user, as-is.</summary>
    public string UserMessage { get; } = $"We couldn't find that {thing}.";
}
