using Plannr.Services.DTOs;

namespace Plannr.Data.Entities;

/// <summary>
/// A saved card: one activity in a user's wishlist, made from the
/// <see cref="CardDraft"/> a worker produced for one <see cref="Capture"/>.
/// Plain properties only; its mapping (limits, indexes, UK times) is in
/// Configurations/ActivityCardConfiguration.
/// </summary>
public sealed class ActivityCard
{
    // Column limits: the mapping's, a draft's cut-to-fit, and an edit's checks.
    public const int TitleMaxLength = 200;
    public const int LocationNameMaxLength = 200;
    public const int AddressMaxLength = 300;

    public long Id { get; set; }

    /// <summary>The owner. Only they ever see or change it.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The capture it was made from. Unique: a capture makes at most one card (issue #41).</summary>
    public long CaptureId { get; set; }

    public SourceType SourceType { get; set; }

    /// <summary>The page it came from; null for a screenshot.</summary>
    public Uri? SourceUrl { get; set; }

    public string? Title { get; set; }

    public string? Description { get; set; }

    /// <summary>In UK time (GMT or BST), as the extractor made it; see the mapping for how it's stored.</summary>
    public DateTimeOffset? StartsAt { get; set; }

    /// <summary>False when only the day is known: StartsAt is then midnight UK time.</summary>
    public bool StartTimeKnown { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    public bool EndTimeKnown { get; set; }

    public string? LocationName { get; set; }

    public string? Address { get; set; }

    /// <summary>Whole pence. 0 means free; null means unknown.</summary>
    public int? PriceMinPence { get; set; }

    public int? PriceMaxPence { get; set; }

    /// <summary>ISO 4217, e.g. "GBP".</summary>
    public string? Currency { get; set; }

    /// <summary>One of ActivityCategories.All, or null.</summary>
    public string? Category { get; set; }

    public Uri? ThumbnailUrl { get; set; }

    /// <summary>How it was made, for the trial's figures: was the AI asked?</summary>
    public bool UsedLlm { get; set; }

    /// <summary>How it was made: did the page have event data built in?</summary>
    public bool HasEventData { get; set; }

    /// <summary>How it was made: plain download or the hidden browser (null for a screenshot).</summary>
    public FetchMethod? FetchedWith { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The fields to check. Editing a field clears its flag (S5.2).</summary>
    public List<CardFieldFlag> Flags { get; set; } = [];
}
