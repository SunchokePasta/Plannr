using Plannr.Api.Contracts;
using Plannr.Api.Notifications;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;

namespace Plannr.Api.Services;

/// <summary>
/// The group changes others should hear about (R5): joining, leaving and
/// removing. It turns the repository's outcomes into answers (404, 403) and,
/// once a change is saved, tells the right people: never the person who made
/// the change, except someone removed, who didn't.
/// </summary>
public sealed class GroupService(IGroupRepository groups, INotificationService notifications, ILogger<GroupService> logger)
{
    private readonly IGroupRepository _groups = groups;
    private readonly INotificationService _notifications = notifications;
    private readonly ILogger<GroupService> _logger = logger;

    public async Task<Group> JoinGroupAsync(string inviteCode, string userId, CancellationToken cancellationToken)
    {
        var join = await _groups.JoinGroupByCodeAsync(inviteCode, userId, cancellationToken)
            ?? throw new EntityNotFoundException("invite code", $"invite code tried by user {userId}");
        var group = join.Group;

        // Joining again changes nothing, so nobody is told.
        if (join.NewlyJoined)
        {
            var name = group.Members.SingleOrDefault(m => m.UserId == userId)?.User?.DisplayName ?? string.Empty;
            await TellAsync(
                group.Members.Select(m => m.UserId).Where(id => id != userId).ToList(),
                new GroupMembersChangedMessage(group.Id, group.Name, GroupMemberChange.Joined, userId, name));
        }

        return group;
    }

    public async Task RemoveGroupMemberAsync(long groupId, string memberId, string removerId, CancellationToken cancellationToken)
    {
        var result = await _groups.RemoveGroupMemberAsync(groupId, memberId, removerId, cancellationToken);
        switch (result.Outcome)
        {
            case MemberRemoval.NotInGroup:
                throw new EntityNotFoundException("group", $"group {groupId} for user {removerId}");
            case MemberRemoval.NotOwner:
                throw new NotAllowedException("Only the group's owner can remove people.", $"user {removerId} tried to remove {memberId} from group {groupId}");
            case MemberRemoval.AlreadyGone or MemberRemoval.LeftAndGroupDeleted:
                return;
        }

        // Everyone still in the group; someone removed hears too, so their app can drop the group.
        var removed = result.Outcome == MemberRemoval.Removed;
        var told = result.RemainingMemberIds.Where(id => id != removerId).ToList();
        await TellAsync(
            removed ? [.. told, memberId] : told,
            new GroupMembersChangedMessage(groupId, result.GroupName, removed ? GroupMemberChange.Removed : GroupMemberChange.Left, memberId, result.MemberName));

        if (result.NewOwner is { } owner)
        {
            await TellAsync(
                result.RemainingMemberIds,
                new GroupMembersChangedMessage(groupId, result.GroupName, GroupMemberChange.OwnerChanged, owner.UserId, owner.DisplayName));
        }

        // The open plans the person who went had organised were cancelled (R4).
        foreach (var plan in result.CancelledPlans)
        {
            await LiveMessages.SendSafelyAsync(_logger, $"plan {plan.PlanId} cancelled", () => _notifications.PlanStatusChangedAsync(
                result.RemainingMemberIds,
                new PlanStatusChangedMessage(plan.PlanId, groupId, plan.CardTitle, PlanStatus.Cancelled, plan.StartsAt, plan.StartTimeKnown),
                CancellationToken.None));
        }
    }

    private Task TellAsync(IReadOnlyList<string> userIds, GroupMembersChangedMessage message) =>
        LiveMessages.SendSafelyAsync(_logger, $"group {message.GroupId} {message.Change}", () =>
            _notifications.GroupMembersChangedAsync(userIds, message, CancellationToken.None));
}
