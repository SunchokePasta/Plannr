namespace Plannr.Data.Entities;

/// <summary>
/// A card sent to a group, for one date (§13 ②-④, D55, D61). It points at
/// the card rather than copying it, so the owner's later edits show inside
/// the plan; members see the card only through the plan, never in their own
/// wishlist. The organiser picks the date when sending, starting from the
/// card's own; members answer for that date and confirming fixes it. Plain
/// properties only; the rules are in <see cref="Repositories.IPlanRepository"/>.
/// </summary>
public sealed class Plan
{
    public long Id { get; set; }

    /// <summary>The organiser's card. A card with an open plan can't be deleted (R4.3).</summary>
    public long CardId { get; set; }

    public long GroupId { get; set; }

    /// <summary>Who sent it: the card's owner. Only they confirm or cancel it, and they count as going.</summary>
    public string OrganiserId { get; set; } = string.Empty;

    /// <summary>The date members answer for, in UK time, as cards' times are.</summary>
    public DateTimeOffset StartsAt { get; set; }

    /// <summary>False when only the day is set: StartsAt is then midnight UK time.</summary>
    public bool StartTimeKnown { get; set; }

    /// <summary>A reminder for members, not a cut-off: answers stay open until the organiser confirms (D61).</summary>
    public DateTimeOffset? RespondBy { get; set; }

    public PlanStatus Status { get; set; } = PlanStatus.Open;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Set by every answer and every change of status. Updating this row first
    /// makes MySQL hold its lock until the change is saved, so an answer and
    /// a confirm can't cross (R4.2).
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    public ActivityCard? Card { get; set; }

    public Group? Group { get; set; }

    public PlannrUser? Organiser { get; set; }

    public List<PlanResponse> Responses { get; set; } = [];
}
