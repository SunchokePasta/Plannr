using System.ComponentModel.DataAnnotations;
using Plannr.Data.Entities;
using Plannr.Services.DTOs;
using Plannr.Services.Extraction;

namespace Plannr.Api.Contracts;

// The shapes /api/v1/plans and /api/v1/groups/{id}/plans read and write (R4.2).

/// <summary>
/// Sending one of your cards to a group you're in, for a date. The app fills
/// the date in from the card's own; the organiser can change it, and must
/// give one when the card has none. A date-only plan is sent as midnight UK
/// time with StartTimeKnown false, as card edits are.
/// </summary>
public sealed record CreatePlanRequest(
    long CardId,
    long GroupId,
    [Required(ErrorMessage = "Choose a date for the plan.")]
    DateTimeOffset? StartsAt,
    bool StartTimeKnown,
    DateTimeOffset? RespondBy) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartsAt is not { } startsAt)
        {
            yield break;
        }

        var time = validationContext.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;
        var now = UkTime.Now(time);

        // A date-only plan for today is still fine all day.
        var passed = StartTimeKnown
            ? startsAt <= now
            : DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startsAt, UkTime.Zone).DateTime) < DateOnly.FromDateTime(now.DateTime);
        if (passed)
        {
            yield return new ValidationResult("That date has already passed.", [nameof(StartsAt)]);
            yield break;
        }

        if (RespondBy is { } respondBy)
        {
            // A date-only plan's answers can be asked for by the end of that day.
            var latest = StartTimeKnown ? startsAt : startsAt.AddDays(1);
            if (respondBy <= now)
            {
                yield return new ValidationResult("The answer-by date has already passed.", [nameof(RespondBy)]);
            }
            else if (respondBy > latest)
            {
                yield return new ValidationResult("Ask for answers before the plan's date.", [nameof(RespondBy)]);
            }
        }
    }
}

public sealed record AnswerPlanRequest(
    [Required(ErrorMessage = "Answer yes or no.")]
    PlanAnswer? Answer);

/// <summary>Someone in a plan: the name they chose, never their email.</summary>
public sealed record PlanPersonResponse(string UserId, string DisplayName)
{
    public static PlanPersonResponse From(string userId, PlannrUser? user) => new(userId, user?.DisplayName ?? string.Empty);
}

/// <summary>
/// The card inside a plan, read-only for members (D55): what the activity
/// is, without its flags or how it was made, which are the owner's.
/// </summary>
public sealed record PlanCardResponse(
    long Id,
    SourceType SourceType,
    Uri? SourceUrl,
    string? Title,
    string? Description,
    DateTimeOffset? StartsAt,
    bool StartTimeKnown,
    DateTimeOffset? EndsAt,
    bool EndTimeKnown,
    string? LocationName,
    string? Address,
    int? PriceMinPence,
    int? PriceMaxPence,
    string? Currency,
    string? Category,
    Uri? ThumbnailUrl)
{
    public static PlanCardResponse From(ActivityCard card) => new(
        card.Id, card.SourceType, card.SourceUrl, card.Title, card.Description,
        card.StartsAt, card.StartTimeKnown, card.EndsAt, card.EndTimeKnown,
        card.LocationName, card.Address, card.PriceMinPence, card.PriceMaxPence, card.Currency,
        card.Category, card.ThumbnailUrl);
}

/// <summary>
/// One plan as the person asking may see it. <see cref="Going"/> is the
/// organiser, then everyone who said yes. Only the organiser gets
/// <see cref="NotGoing"/> and <see cref="Waiting"/> (null for everyone else):
/// a "no" is the organiser's to see, and a waiting list would let others
/// work it out.
/// </summary>
public sealed record PlanDetailsResponse(
    long Id,
    long GroupId,
    PlanStatus Status,
    DateTimeOffset StartsAt,
    bool StartTimeKnown,
    DateTimeOffset? RespondBy,
    PlanPersonResponse Organiser,
    bool YouAreOrganiser,
    PlanAnswer? YourAnswer,
    PlanCardResponse Card,
    IReadOnlyList<PlanPersonResponse> Going,
    IReadOnlyList<PlanPersonResponse>? NotGoing,
    IReadOnlyList<PlanPersonResponse>? Waiting,
    DateTimeOffset CreatedAt)
{
    public static PlanDetailsResponse From(Plan plan, string userId)
    {
        var isOrganiser = plan.OrganiserId == userId;
        var answers = plan.Responses.OrderBy(r => r.AnsweredAt).ThenBy(r => r.UserId).ToList();
        var answered = answers.Select(r => r.UserId).ToHashSet();

        return new(
            plan.Id,
            plan.GroupId,
            plan.Status,
            plan.StartsAt,
            plan.StartTimeKnown,
            plan.RespondBy,
            PlanPersonResponse.From(plan.OrganiserId, plan.Organiser),
            isOrganiser,
            answers.SingleOrDefault(r => r.UserId == userId)?.Answer,
            PlanCardResponse.From(plan.Card!),
            [PlanPersonResponse.From(plan.OrganiserId, plan.Organiser),
                .. answers.Where(r => r.Answer == PlanAnswer.Yes).Select(r => PlanPersonResponse.From(r.UserId, r.User))],
            isOrganiser
                ? answers.Where(r => r.Answer == PlanAnswer.No).Select(r => PlanPersonResponse.From(r.UserId, r.User)).ToList()
                : null,
            isOrganiser
                ? (plan.Group?.Members ?? []).Where(m => m.UserId != plan.OrganiserId && !answered.Contains(m.UserId))
                    .Select(m => PlanPersonResponse.From(m.UserId, m.User)).ToList()
                : null,
            plan.CreatedAt);
    }
}

/// <summary>One line of a group's plans: enough for the list, with how many are going (the organiser included).</summary>
public sealed record PlanSummaryResponse(
    long Id,
    PlanStatus Status,
    DateTimeOffset StartsAt,
    bool StartTimeKnown,
    DateTimeOffset? RespondBy,
    string? CardTitle,
    PlanPersonResponse Organiser,
    bool YouAreOrganiser,
    PlanAnswer? YourAnswer,
    int GoingCount)
{
    public static PlanSummaryResponse From(Plan plan, string userId) => new(
        plan.Id,
        plan.Status,
        plan.StartsAt,
        plan.StartTimeKnown,
        plan.RespondBy,
        plan.Card?.Title,
        PlanPersonResponse.From(plan.OrganiserId, plan.Organiser),
        plan.OrganiserId == userId,
        plan.Responses.SingleOrDefault(r => r.UserId == userId)?.Answer,
        1 + plan.Responses.Count(r => r.Answer == PlanAnswer.Yes));
}
