using Plannr.Api.Contracts;
using Plannr.Api.Notifications;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;

namespace Plannr.Api.Services;

/// <summary>
/// Plans (§13 ②-④, R4.2): sending a card to a group, answering, confirming
/// and cancelling. It checks who may do what through the group and plan
/// repositories and turns their outcomes into the answers the error
/// middleware gives (404, 403, 409). After a change is saved it tells the
/// right people (R5): never the person who made the change, whose app
/// already has the answer.
/// </summary>
public sealed class PlanService(IGroupRepository groups, IPlanRepository plans, INotificationService notifications, ILogger<PlanService> logger)
{
    private readonly IGroupRepository _groups = groups;
    private readonly IPlanRepository _plans = plans;
    private readonly INotificationService _notifications = notifications;
    private readonly ILogger<PlanService> _logger = logger;

    public async Task<Plan> SendPlanAsync(
        string userId, long cardId, long groupId, DateTimeOffset startsAt, bool startTimeKnown, DateTimeOffset? respondBy, CancellationToken cancellationToken)
    {
        _ = await _groups.GetUserGroupAsync(groupId, userId, cancellationToken)
            ?? throw new EntityNotFoundException("group", $"group {groupId} for user {userId}");
        var planId = await _plans.AddPlanAsync(cardId, groupId, userId, startsAt, startTimeKnown, respondBy, cancellationToken)
            ?? throw new EntityNotFoundException("card", $"card {cardId} for user {userId}");
        var plan = await GetPlanAsync(planId, userId, cancellationToken);

        // Everyone in the group but the organiser.
        await LiveMessages.SendSafelyAsync(_logger, $"plan {plan.Id} created", () => _notifications.PlanCreatedAsync(
            MembersBut(plan, plan.OrganiserId),
            new PlanCreatedMessage(plan.Id, plan.GroupId, plan.Group?.Name ?? string.Empty, plan.Card?.Title,
                plan.Organiser?.DisplayName ?? string.Empty, plan.StartsAt, plan.StartTimeKnown),
            CancellationToken.None));
        return plan;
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
        var result = await _plans.SaveAnswerAsync(planId, userId, answer, cancellationToken);
        ThrowUnlessDone(result.Change, planId, userId, "answer");
        var plan = await GetPlanAsync(planId, userId, cancellationToken);
        if (result.Change != PlanChange.Done)
        {
            return plan;
        }

        var name = plan.Responses.SingleOrDefault(r => r.UserId == userId)?.User?.DisplayName ?? string.Empty;

        // The organiser hears every answer, a no included.
        await LiveMessages.SendSafelyAsync(_logger, $"answer to plan {planId}", () => _notifications.PlanAnsweredAsync(
            plan.OrganiserId, new PlanAnsweredMessage(plan.Id, plan.Card?.Title, userId, name, answer), CancellationToken.None));

        // The other members hear only when "going" changes: a yes, or a yes taken back. A first no changes nothing they can see.
        var wasGoing = result.PreviousAnswer == PlanAnswer.Yes;
        var isGoing = answer == PlanAnswer.Yes;
        if (wasGoing != isGoing)
        {
            await LiveMessages.SendSafelyAsync(_logger, $"going changed on plan {planId}", () => _notifications.PlanGoingChangedAsync(
                MembersBut(plan, plan.OrganiserId, userId), new PlanGoingChangedMessage(plan.Id, plan.Card?.Title, userId, name, isGoing), CancellationToken.None));
        }

        return plan;
    }

    public async Task<Plan> SetPlanStatusAsync(long planId, string userId, PlanStatus status, CancellationToken cancellationToken)
    {
        var change = await _plans.SetPlanStatusAsync(planId, userId, status, cancellationToken);
        ThrowUnlessDone(change, planId, userId, status == PlanStatus.Confirmed ? "confirm" : "cancel");
        var plan = await GetPlanAsync(planId, userId, cancellationToken);
        if (change == PlanChange.Done)
        {
            await LiveMessages.SendSafelyAsync(_logger, $"plan {planId} {status}", () => _notifications.PlanStatusChangedAsync(
                MembersBut(plan, plan.OrganiserId),
                new PlanStatusChangedMessage(plan.Id, plan.GroupId, plan.Card?.Title, plan.Status, plan.StartsAt, plan.StartTimeKnown),
                CancellationToken.None));
        }

        return plan;
    }

    /// <summary>The plan's group as it is now, without the people named.</summary>
    private static List<string> MembersBut(Plan plan, params string[] leaveOut) =>
        (plan.Group?.Members ?? []).Select(m => m.UserId).Where(id => !leaveOut.Contains(id)).ToList();

    private static void ThrowUnlessDone(PlanChange change, long planId, string userId, string action)
    {
        var detail = $"user {userId} tried to {action} plan {planId}";
        switch (change)
        {
            case PlanChange.Done:
            case PlanChange.NoChange:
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
