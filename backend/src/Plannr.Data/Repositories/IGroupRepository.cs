using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>
/// Groups and their members (R3). Everything is for one user, who only ever
/// sees groups they're in: a group they're not in looks like one that
/// doesn't exist. Changes to one group's members happen one at a time (see
/// <see cref="Group.MembersChangedAt"/>), so a group always has exactly one
/// owner while it has members.
/// </summary>
public interface IGroupRepository
{
    /// <summary>Makes a group with a new invite code, and its maker its owner.</summary>
    /// <returns>The group, with its one member.</returns>
    Task<Group> AddGroupAsync(string name, string ownerId, CancellationToken cancellationToken = default);

    /// <summary>The groups the user is in, by name.</summary>
    Task<IReadOnlyList<GroupSummary>> GetUserGroupsAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>One group with its members, earliest joined first, or null if it doesn't exist or the user isn't in it.</summary>
    Task<Group?> GetUserGroupAsync(long groupId, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds the user to the group with this invite code (any case; spaces and
    /// dashes ignored). Someone already in it is left as they are, so joining
    /// twice, even at the same moment, gives the same answer.
    /// </summary>
    /// <returns>The group with its members and whether the user is new to it, or null if no group has this code.</returns>
    /// <exception cref="Services.Exceptions.GroupFullException">The group already has the most members allowed.</exception>
    Task<GroupJoin?> JoinGroupByCodeAsync(string inviteCode, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes <paramref name="memberId"/> out of the group. When that's
    /// <paramref name="removerId"/> themselves, they leave: an owner's role
    /// passes to the member who joined earliest, and the last person leaving
    /// deletes the group. Removing anyone else is the owner's alone. Either
    /// way, the open plans they organised in the group are cancelled and their
    /// answers on its plans removed (R4); confirmed plans stay.
    /// </summary>
    /// <returns>What happened, and what R5 needs to tell the members: who's left, any new owner, the plans cancelled.</returns>
    Task<MemberRemovalResult> RemoveGroupMemberAsync(long groupId, string memberId, string removerId, CancellationToken cancellationToken = default);

    /// <summary>Gives the group a new invite code; the old one stops working at once.</summary>
    /// <returns>The new code, or null if the user isn't this group's owner (or it doesn't exist).</returns>
    Task<string?> ReplaceInviteCodeAsync(long groupId, string ownerId, CancellationToken cancellationToken = default);
}
