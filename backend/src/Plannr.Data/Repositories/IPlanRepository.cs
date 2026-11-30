using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>
/// Plans and their answers (R4). Only members of a plan's group see it: to
/// anyone else it looks like one that doesn't exist. Answers and changes of
/// status to one plan happen one at a time (see <see cref="Plan.UpdatedAt"/>).
/// </summary>
public interface IPlanRepository
{
    /// <summary>
    /// Sends the organiser's card to a group. The caller has checked the
    /// organiser is in the group.
    /// </summary>
    /// <returns>The new plan's id, or null if the card doesn't exist or isn't the organiser's.</returns>
    /// <exception cref="Services.Exceptions.PlanConflictException">The card already has an open plan in this group.</exception>
    Task<long?> AddPlanAsync(long cardId, long groupId, string organiserId, DateTimeOffset startsAt, bool startTimeKnown, DateTimeOffset? respondBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// A group's plans, newest first, each with its card, organiser and answers
    /// (with names). The caller has checked the user is in the group.
    /// </summary>
    Task<IReadOnlyList<Plan>> GetGroupPlansAsync(long groupId, CancellationToken cancellationToken = default);

    /// <summary>
    /// One plan with its card, organiser, answers and the group's current
    /// members (all with names), or null if it doesn't exist or the user isn't in its group.
    /// </summary>
    Task<Plan?> GetUserPlanAsync(long planId, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the user's yes or no, replacing an earlier one, while the plan is
    /// open. The same answer again is <see cref="PlanChange.NoChange"/>.
    /// </summary>
    Task<PlanAnswerResult> SaveAnswerAsync(long planId, string userId, PlanAnswer answer, CancellationToken cancellationToken = default);

    /// <summary>
    /// The organiser confirms (only an open plan) or cancels (an open or
    /// confirmed one). Repeating either changes nothing: <see cref="PlanChange.NoChange"/>.
    /// </summary>
    Task<PlanChange> SetPlanStatusAsync(long planId, string organiserId, PlanStatus status, CancellationToken cancellationToken = default);
}
