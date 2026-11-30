namespace Plannr.Data.Entities;

/// <summary>
/// One person in one group. The key is (GroupId, UserId), so the database
/// itself refuses a second row for the same person in the same group.
/// </summary>
public sealed class GroupMember
{
    public long GroupId { get; set; }

    /// <summary>The Identity user (Identity's ids are strings).</summary>
    public string UserId { get; set; } = string.Empty;

    public GroupRole Role { get; set; } = GroupRole.Member;

    /// <summary>When they joined: members are listed earliest first, and the earliest takes over from an owner who leaves.</summary>
    public DateTimeOffset JoinedAt { get; set; }

    /// <summary>Read only, for the name members see; never their email.</summary>
    public PlannrUser? User { get; set; }
}
