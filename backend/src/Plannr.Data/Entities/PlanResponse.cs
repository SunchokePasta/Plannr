namespace Plannr.Data.Entities;

/// <summary>
/// One member's yes or no to one plan. The key is (PlanId, UserId), so each
/// member has one answer, which they can change while the plan is open. A
/// "no" is shown to the organiser only (the spec's social section).
/// </summary>
public sealed class PlanResponse
{
    public long PlanId { get; set; }

    public string UserId { get; set; } = string.Empty;

    public PlanAnswer Answer { get; set; }

    public DateTimeOffset AnsweredAt { get; set; }

    /// <summary>Read only, for the name others see.</summary>
    public PlannrUser? User { get; set; }
}
