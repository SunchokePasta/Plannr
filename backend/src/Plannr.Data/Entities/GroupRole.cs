namespace Plannr.Data.Entities;

/// <summary>
/// What a member may do in a group. Stored as text. The owner removes people
/// and replaces the invite code; every member can see the code and invite
/// friends with it. A group always has exactly one owner while it has members.
/// </summary>
public enum GroupRole
{
    Owner,
    Member,
}
