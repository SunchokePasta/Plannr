using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plannr.Data.Entities;
using Plannr.Data.Options;
using Plannr.Services.Exceptions;

namespace Plannr.Data.Repositories;

internal sealed class GroupRepository(PlannrDbContext db, TimeProvider time, GroupOptions options) : IGroupRepository
{
    /// <summary>Tries at a code no other group has; a clash is about one in 852 billion per group.</summary>
    private const int CodeAttempts = 3;

    private readonly PlannrDbContext _db = db;
    private readonly TimeProvider _time = time;
    private readonly GroupOptions _options = options;

    public async Task<Group> AddGroupAsync(string name, string ownerId, CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        for (var attempt = 1; ; attempt++)
        {
            var group = new Group
            {
                Name = name,
                InviteCode = InviteCodes.NewCode(),
                CreatedAt = now,
                MembersChangedAt = now,
                Members = [new GroupMember { UserId = ownerId, Role = GroupRole.Owner, JoinedAt = now }],
            };
            _db.Groups.Add(group);
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                return group;
            }
            catch (DbUpdateException exception) when (attempt < CodeAttempts && IsDuplicate(exception))
            {
                // Another group has this code: forget this try and make another.
                _db.ChangeTracker.Clear();
            }
        }
    }

    public async Task<IReadOnlyList<GroupSummary>> GetUserGroupsAsync(string userId, CancellationToken cancellationToken = default) =>
        await _db.Groups.AsNoTracking()
            .Where(g => g.Members.Any(m => m.UserId == userId))
            .OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Select(g => new GroupSummary(g.Id, g.Name, g.Members.First(m => m.UserId == userId).Role, g.Members.Count))
            .ToListAsync(cancellationToken);

    public Task<Group?> GetUserGroupAsync(long groupId, string userId, CancellationToken cancellationToken = default) =>
        _db.Groups.AsNoTracking()
            .Include(g => g.Members.OrderBy(m => m.JoinedAt).ThenBy(m => m.UserId)).ThenInclude(m => m.User)
            .SingleOrDefaultAsync(g => g.Id == groupId && g.Members.Any(m => m.UserId == userId), cancellationToken);

    public async Task<Group?> JoinGroupByCodeAsync(string inviteCode, string userId, CancellationToken cancellationToken = default)
    {
        var code = InviteCodes.Normalise(inviteCode);
        var groupId = await _db.Groups.Where(g => g.InviteCode == code).Select(g => (long?)g.Id).SingleOrDefaultAsync(cancellationToken);
        if (groupId is null)
        {
            return null;
        }

        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            // Gone since the code was looked up (its last member left)? Then it's as if the code was wrong.
            if (!await LockGroupAsync(groupId.Value, cancellationToken))
            {
                return null;
            }

            var members = await _db.GroupMembers.Where(m => m.GroupId == groupId).Select(m => m.UserId).ToListAsync(cancellationToken);
            if (!members.Contains(userId))
            {
                if (members.Count >= _options.MaxMembers)
                {
                    throw new GroupFullException(_options.MaxMembers, $"Group {groupId} is full ({members.Count}); user {userId} tried to join.");
                }

                _db.GroupMembers.Add(new GroupMember { GroupId = groupId.Value, UserId = userId, Role = GroupRole.Member, JoinedAt = _time.GetUtcNow() });
                await _db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return await GetUserGroupAsync(groupId.Value, userId, cancellationToken);
    }

    public async Task<MemberRemoval> RemoveGroupMemberAsync(long groupId, string memberId, string removerId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (!await LockGroupAsync(groupId, cancellationToken))
        {
            return MemberRemoval.NotInGroup;
        }

        var members = await _db.GroupMembers.AsNoTracking()
            .Where(m => m.GroupId == groupId)
            .OrderBy(m => m.JoinedAt).ThenBy(m => m.UserId)
            .ToListAsync(cancellationToken);
        var remover = members.SingleOrDefault(m => m.UserId == removerId);
        if (remover is null)
        {
            return MemberRemoval.NotInGroup;
        }

        var leaving = memberId == removerId;
        if (!leaving && remover.Role != GroupRole.Owner)
        {
            return MemberRemoval.NotOwner;
        }

        if (members.All(m => m.UserId != memberId))
        {
            return MemberRemoval.AlreadyGone;
        }

        MemberRemoval outcome;
        if (leaving && members.Count == 1)
        {
            // The last person out: the group goes, and its one member row with it.
            await _db.Groups.Where(g => g.Id == groupId).ExecuteDeleteAsync(cancellationToken);
            outcome = MemberRemoval.LeftAndGroupDeleted;
        }
        else
        {
            if (leaving && remover.Role == GroupRole.Owner)
            {
                // The member who joined earliest takes over (a tie goes to the lower id, so it's always the same one).
                var successor = members.First(m => m.UserId != removerId).UserId;
                await _db.GroupMembers.Where(m => m.GroupId == groupId && m.UserId == successor)
                    .ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, GroupRole.Owner), cancellationToken);
                outcome = MemberRemoval.LeftAndHandedOver;
            }
            else
            {
                outcome = leaving ? MemberRemoval.Left : MemberRemoval.Removed;
            }

            // Their plans in this group (R4): the open ones they organised are
            // cancelled, since nobody else can confirm them, and their answers
            // go, so "going" never names someone who's left. Confirmed plans stay.
            await _db.Plans.Where(p => p.GroupId == groupId && p.OrganiserId == memberId && p.Status == PlanStatus.Open)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PlanStatus.Cancelled).SetProperty(p => p.UpdatedAt, _time.GetUtcNow()), cancellationToken);
            await _db.PlanResponses.Where(r => r.UserId == memberId && _db.Plans.Any(p => p.Id == r.PlanId && p.GroupId == groupId))
                .ExecuteDeleteAsync(cancellationToken);

            await _db.GroupMembers.Where(m => m.GroupId == groupId && m.UserId == memberId).ExecuteDeleteAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return outcome;
    }

    public async Task<string?> ReplaceInviteCodeAsync(long groupId, string ownerId, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var code = InviteCodes.NewCode();
            try
            {
                // One statement: only the group's current owner changes it.
                var changed = await _db.Groups
                    .Where(g => g.Id == groupId && g.Members.Any(m => m.UserId == ownerId && m.Role == GroupRole.Owner))
                    .ExecuteUpdateAsync(s => s.SetProperty(g => g.InviteCode, code), cancellationToken);
                return changed == 1 ? code : null;
            }
            catch (MySqlException exception) when (attempt < CodeAttempts && exception.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                // Another group has this code: make another.
            }
        }
    }

    /// <summary>
    /// The first statement of every change to a group's members. An UPDATE
    /// makes MySQL lock the group's row until the transaction ends, so a second
    /// change to the same group waits here for the first to be saved. Every
    /// read after it then sees what the first did: in MySQL's default
    /// REPEATABLE READ, a transaction's snapshot starts at its first plain
    /// read, which comes after this.
    /// </summary>
    /// <returns>False if the group doesn't exist.</returns>
    private async Task<bool> LockGroupAsync(long groupId, CancellationToken cancellationToken) =>
        await _db.Groups.Where(g => g.Id == groupId)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.MembersChangedAt, _time.GetUtcNow()), cancellationToken) == 1;

    private static bool IsDuplicate(DbUpdateException exception) =>
        exception.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry };
}
