using Plannr.Services.DTOs;

namespace Plannr.Data.Repositories;

/// <summary>
/// A user's edit to one of their cards: every editable field, as the edit
/// screen shows it (null clears a field), plus the flagged fields the user
/// ticked as right without changing them.
/// </summary>
public sealed record CardEdit(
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
    IReadOnlyCollection<CardField> CheckedFields);
