namespace Plannr.Services.Exceptions;

/// <summary>
/// Joining a group that already has its most members (the Groups:MaxMembers
/// setting). The error middleware answers 409 with <see cref="UserMessage"/>.
/// </summary>
/// <param name="maxMembers">The setting, so the message says the real number.</param>
/// <param name="detail">For the log: which group, and who tried.</param>
public sealed class GroupFullException(int maxMembers, string detail)
    : Exception(detail)
{
    /// <summary>Safe to show a user, as-is.</summary>
    public string UserMessage { get; } = $"This group is full ({maxMembers} people).";
}
