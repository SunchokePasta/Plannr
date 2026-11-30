namespace Plannr.Services.Exceptions;

/// <summary>
/// A plan's rules refuse the change (R4): deleting a card that's in an open
/// plan, sending a card that already has an open plan in that group,
/// answering a plan that's been confirmed or cancelled. The error middleware
/// answers 409 with <see cref="UserMessage"/>.
/// </summary>
/// <param name="userMessage">Safe to show, and says what to do: "This card is in a plan; cancel the plan first."</param>
/// <param name="detail">For the log: who tried what, on which.</param>
public sealed class PlanConflictException(string userMessage, string detail)
    : Exception(detail)
{
    /// <summary>Safe to show a user, as-is.</summary>
    public string UserMessage { get; } = userMessage;

    public static PlanConflictException CardInOpenPlan(long cardId) =>
        new("This card is in a plan; cancel the plan first.", $"Card {cardId} has an open plan.");

    public static PlanConflictException AlreadyOpenInGroup(long cardId, long groupId) =>
        new("This card already has an open plan in this group.", $"Card {cardId} already has an open plan in group {groupId}.");
}
