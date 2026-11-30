using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;

namespace Plannr.Api.Services;

/// <summary>
/// Plans (§13 ②-④, R4.2): sending a card to a group, answering, confirming
/// and cancelling. It checks who may do what through the group and plan
/// repositories and turns their outcomes into the answers the error
/// middleware gives (404, 403, 409). R5 adds telling the members here.
/// </summary>
public sealed class PlanService(IGroupRepository groups, IPlanRepository plans)
{
    private readonly IGroupRepository _groups = groups;
    private readonly IPlanRepository _plans = plans;

    public async Task<Plan> SendPlanAsync(
        string userId, long cardId, long groupId, DateTimeOffset startsAt, bool startTimeKnown, DateTimeOffset? respondBy, CancellationToken cancellationToken)
    {
        _ = await _groups.GetUserGroupAsync(groupId, userId, cancellationToken)
            ?? throw new EntityNotFoundException("group", $"group {groupId} for user {userId}");
        var planId = await _plans.AddPlanAsync(cardId, groupId, userId, startsAt, startTimeKnown, respondBy, cancellationToken)
            ?? throw new EntityNotFoundException("card", $"card {cardId} for user {userId}");
        return await GetPlanAsync(planId, userId, cancellationToken);
    }

    public async Task<IReadOnlyList<Plan>> GetGroupPlansAsync(long groupId, string userId, CancellationToken cancellationToken)
    {
        _ = await _groups.GetUserGroupAsync(groupId, userId, cancellationToken)
            ?? throw new EntityNotFoundException("group", $"group {groupId} for user {userId}");
        return await _plans.GetGroupPlansAsync(groupId, cancellationToken);
    }

    public async Task<Plan> GetPlanAsync(long planId, string userId, CancellationToken cancellationToken) =>
        await _plans.GetUserPlanAsync(planId, userId, cancellationToken) ?? throw PlanNotFound(planId, userId);

    public async Task<Plan> AnswerPlanAsync(long planId, string userId, PlanAnswer answer, CancellationToken cancellationToken)
    {
        var change = await _plans.SaveAnswerAsync(planId, userId, answer, cancellationToken);
        ThrowUnlessDone(change, planId, userId, "answer");
        return await GetPlanAsync(planId, userId, cancellationToken);
    }

    public async Task<Plan> SetPlanStatusAsync(long planId, string userId, PlanStatus status, CancellationToken cancellationToken)
    {
        var change = await _plans.SetPlanStatusAsync(planId, userId, status, cancellationToken);
        ThrowUnlessDone(change, planId, userId, status == PlanStatus.Confirmed ? "confirm" : "cancel");
        return await GetPlanAsync(planId, userId, cancellationToken);
    }

    private static void ThrowUnlessDone(PlanChange change, long planId, string userId, string action)
    {
        var detail = $"user {userId} tried to {action} plan {planId}";
        switch (change)
        {
            case PlanChange.Done:
                return;
            case PlanChange.NotFound:
                throw PlanNotFound(planId, userId);
            case PlanChange.NotOrganiser:
                throw new NotAllowedException($"Only the plan's organiser can {action} it.", detail);
            case PlanChange.IsOrganiser:
                throw new PlanConflictException("You're organising this plan, so you're already going.", detail);
            case PlanChange.AlreadyConfirmed:
                throw new PlanConflictException("This plan is already confirmed.", detail);
            case PlanChange.AlreadyCancelled:
                throw new PlanConflictException("This plan was cancelled.", detail);
            default:
                throw new InvalidOperationException($"Unknown plan change {change}.");
        }
    }

    private static EntityNotFoundException PlanNotFound(long planId, string userId) => new("plan", $"plan {planId} for user {userId}");
}
