using Microsoft.EntityFrameworkCore;
using Plannr.Data.Entities;
using Plannr.Services.Exceptions;

namespace Plannr.Data.Repositories;

internal sealed class PlanRepository(PlannrDbContext db, TimeProvider time) : IPlanRepository
{
    private readonly PlannrDbContext _db = db;
    private readonly TimeProvider _time = time;

    public async Task<long?> AddPlanAsync(long cardId, long groupId, string organiserId, DateTimeOffset startsAt, bool startTimeKnown, DateTimeOffset? respondBy, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        // The card's lock: two sends of the same card, or a send and a delete, happen one after the other.
        if (!await _db.LockUserCardAsync(cardId, organiserId, cancellationToken))
        {
            return null;
        }

        if (await _db.Plans.AnyAsync(p => p.CardId == cardId && p.GroupId == groupId && p.Status == PlanStatus.Open, cancellationToken))
        {
            throw PlanConflictException.AlreadyOpenInGroup(cardId, groupId);
        }

        var now = _time.GetUtcNow();
        var plan = new Plan
        {
            CardId = cardId,
            GroupId = groupId,
            OrganiserId = organiserId,
            StartsAt = startsAt,
            StartTimeKnown = startTimeKnown,
            RespondBy = respondBy,
            Status = PlanStatus.Open,
            CreatedAt = now,
            UpdatedAt = now,
        };
        _db.Plans.Add(plan);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return plan.Id;
    }

    public async Task<IReadOnlyList<Plan>> GetGroupPlansAsync(long groupId, CancellationToken cancellationToken = default) =>
        await _db.Plans.AsNoTracking()
            .Include(p => p.Card)
            .Include(p => p.Organiser)
            .Include(p => p.Responses).ThenInclude(r => r.User)
            .Where(p => p.GroupId == groupId)
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public Task<Plan?> GetUserPlanAsync(long planId, string userId, CancellationToken cancellationToken = default) =>
        _db.Plans.AsNoTracking()
            .Include(p => p.Card)
            .Include(p => p.Organiser)
            .Include(p => p.Responses).ThenInclude(r => r.User)
            .Include(p => p.Group!).ThenInclude(g => g.Members.OrderBy(m => m.JoinedAt).ThenBy(m => m.UserId)).ThenInclude(m => m.User)
            .AsSplitQuery()
            .SingleOrDefaultAsync(p => p.Id == planId && p.Group!.Members.Any(m => m.UserId == userId), cancellationToken);

    public async Task<PlanAnswerResult> SaveAnswerAsync(long planId, string userId, PlanAnswer answer, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (await LockUserPlanAsync(planId, userId, cancellationToken) is not { } plan)
        {
            return new(PlanChange.NotFound, null);
        }

        if (plan.OrganiserId == userId)
        {
            return new(PlanChange.IsOrganiser, null);
        }

        if (plan.Status != PlanStatus.Open)
        {
            return new(Closed(plan.Status), null);
        }

        var response = await _db.PlanResponses.SingleOrDefaultAsync(r => r.PlanId == planId && r.UserId == userId, cancellationToken);
        var previous = response?.Answer;
        if (previous == answer)
        {
            return new(PlanChange.NoChange, previous);
        }

        if (response is null)
        {
            _db.PlanResponses.Add(new PlanResponse { PlanId = planId, UserId = userId, Answer = answer, AnsweredAt = _time.GetUtcNow() });
        }
        else
        {
            response.Answer = answer;
            response.AnsweredAt = _time.GetUtcNow();
        }

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(PlanChange.Done, previous);
    }

    public async Task<PlanChange> SetPlanStatusAsync(long planId, string organiserId, PlanStatus status, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (await LockUserPlanAsync(planId, organiserId, cancellationToken) is not { } plan)
        {
            return PlanChange.NotFound;
        }

        if (plan.OrganiserId != organiserId)
        {
            return PlanChange.NotOrganiser;
        }

        // Confirm: only an open plan (a confirmed one is already so). Cancel: open or confirmed.
        if (status == PlanStatus.Confirmed && plan.Status == PlanStatus.Cancelled)
        {
            return PlanChange.AlreadyCancelled;
        }

        if (plan.Status == status)
        {
            return PlanChange.NoChange;
        }

        await _db.Plans.Where(p => p.Id == planId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, status), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return PlanChange.Done;
    }

    /// <summary>
    /// The first statement of every answer and change of status: updating the
    /// plan's row makes MySQL hold its lock until the transaction ends, so a
    /// second change to the same plan waits here, then reads what the first
    /// saved (in MySQL's REPEATABLE READ, the snapshot starts at the first plain read, after this).
    /// </summary>
    /// <returns>The plan's organiser and status, or null if it doesn't exist or the user isn't in its group.</returns>
    private async Task<(string OrganiserId, PlanStatus Status)?> LockUserPlanAsync(long planId, string userId, CancellationToken cancellationToken)
    {
        var locked = await _db.Plans
            .Where(p => p.Id == planId && p.Group!.Members.Any(m => m.UserId == userId))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, _time.GetUtcNow()), cancellationToken);
        if (locked == 0)
        {
            return null;
        }

        var plan = await _db.Plans.Where(p => p.Id == planId).Select(p => new { p.OrganiserId, p.Status }).SingleAsync(cancellationToken);
        return (plan.OrganiserId, plan.Status);
    }

    private static PlanChange Closed(PlanStatus status) =>
        status == PlanStatus.Cancelled ? PlanChange.AlreadyCancelled : PlanChange.AlreadyConfirmed;
}
