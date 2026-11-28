using System.ComponentModel.DataAnnotations;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Services.Extraction;

namespace Plannr.Api.Contracts;

// The shapes /api/v1/cards reads and writes (S5.1).

/// <summary>
/// A card as the app shows it. Times are in UK time ("+01:00" in summer), so
/// a date-only card's day can be shown as it is. How it was made (UsedLlm and
/// so on) and the flags' confidence stay on the server.
/// </summary>
public sealed record CardResponse(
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
    Uri? ThumbnailUrl,
    IReadOnlyList<CardFlagResponse> Flags,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static CardResponse From(ActivityCard card) => new(
        card.Id, card.SourceType, card.SourceUrl, card.Title, card.Description,
        card.StartsAt, card.StartTimeKnown, card.EndsAt, card.EndTimeKnown,
        card.LocationName, card.Address, card.PriceMinPence, card.PriceMaxPence, card.Currency,
        card.Category, card.ThumbnailUrl,
        card.Flags.OrderBy(f => f.Field).Select(f => new CardFlagResponse(f.Field, f.Reason)).ToList(),
        card.CreatedAt, card.UpdatedAt);
}

/// <summary>A field to check, and why: e.g. Price, Uncertain.</summary>
public sealed record CardFlagResponse(CardField Field, FlagReason Reason);

/// <summary>
/// The whole edit screen (PUT): every editable field as the user left it,
/// null to clear one. <see cref="CheckedFields"/> lists flagged fields the
/// user ticked as right without changing them. A date-only start is sent as
/// midnight UK time with StartTimeKnown false.
/// </summary>
public sealed record UpdateCardRequest(
    [StringLength(ActivityCard.TitleMaxLength, ErrorMessage = "Titles are 200 characters at most.")]
    string? Title,
    string? Description,
    DateTimeOffset? StartsAt,
    bool StartTimeKnown,
    DateTimeOffset? EndsAt,
    bool EndTimeKnown,
    [StringLength(ActivityCard.LocationNameMaxLength, ErrorMessage = "Places are 200 characters at most.")]
    string? LocationName,
    [StringLength(ActivityCard.AddressMaxLength, ErrorMessage = "Addresses are 300 characters at most.")]
    string? Address,
    [Range(0, int.MaxValue, ErrorMessage = "Prices can't be negative.")]
    int? PriceMinPence,
    [Range(0, int.MaxValue, ErrorMessage = "Prices can't be negative.")]
    int? PriceMaxPence,
    [RegularExpression("^[A-Z]{3}$", ErrorMessage = "Currencies are three capital letters, like GBP.")]
    string? Currency,
    string? Category,
    IReadOnlyList<CardField>? CheckedFields) : IValidatableObject
{
    /// <summary>The checks that need more than one field. ASP.NET runs them after the single-field ones pass.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartsAt is not null && EndsAt is not null && EndsAt < StartsAt)
        {
            yield return new ValidationResult("The end can't be before the start.", [nameof(EndsAt)]);
        }

        if (PriceMinPence is not null && PriceMaxPence is not null && PriceMaxPence < PriceMinPence)
        {
            yield return new ValidationResult("The highest price can't be below the lowest.", [nameof(PriceMaxPence)]);
        }

        if (Category is not null && !ActivityCategories.IsKnown(Category))
        {
            yield return new ValidationResult("That isn't one of Plannr's categories.", [nameof(Category)]);
        }
    }

    /// <summary>Blank text counts as cleared, and text is trimmed, so " " can't become a title.</summary>
    public CardEdit ToCardEdit() => new(
        Clean(Title), Clean(Description), StartsAt, StartTimeKnown, EndsAt, EndTimeKnown,
        Clean(LocationName), Clean(Address), PriceMinPence, PriceMaxPence, Clean(Currency), Clean(Category),
        CheckedFields ?? []);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
