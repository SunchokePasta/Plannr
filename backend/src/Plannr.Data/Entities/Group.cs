namespace Plannr.Data.Entities;

/// <summary>
/// A group of friends who plan together (§13 ①). Who owns it is stored once,
/// as one member's <see cref="GroupRole.Owner"/> role, not here, so the two
/// can't disagree. Plain properties only; the rules for changing members are
/// in <see cref="Repositories.IGroupRepository"/>.
/// </summary>
public sealed class Group
{
    /// <summary>The longest name: the column's limit, and creating a group's check.</summary>
    public const int NameMaxLength = 50;

    public const int InviteCodeLength = 8;

    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 8 characters without look-alikes (no 0/O or 1/I/L), unique, never
    /// expiring. Replacing it stops the old one working. The app's invite link
    /// (plannr://join/CODE, A8) carries it.
    /// </summary>
    public string InviteCode { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Set by every change to the members. Updating this row first makes
    /// MySQL hold its lock until the change is saved, so two changes to the
    /// same group's members happen one after the other (R3.2).
    /// </summary>
    public DateTimeOffset MembersChangedAt { get; set; }

    public List<GroupMember> Members { get; set; } = [];
}
