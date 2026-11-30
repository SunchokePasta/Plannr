using Plannr.Data.Entities;
using Plannr.Services.DTOs;

namespace Plannr.Data.Repositories;

/// <summary>
/// ActivityCards and their CardFieldFlags. Everything but saving a worker's
/// card is for one user, and only ever sees that user's cards: someone else's
/// card looks like one that doesn't exist.
/// </summary>
public interface ICardRepository
{
    /// <summary>
    /// Saves the card a worker made from <paramref name="captureId"/>, with its
    /// flags, unless that capture already has one: a capture makes at most one
    /// card (issue #41), so a repeated result, or two copies at once, get the
    /// first card's id and change nothing. Too-long text is cut to fit.
    /// </summary>
    /// <returns>The capture's card id: new, or the one it already had.</returns>
    Task<long> AddCardFromDraftAsync(long captureId, string userId, CardDraft draft, CancellationToken cancellationToken = default);

    /// <summary>The user's wishlist: all their cards with their flags, newest first.</summary>
    Task<IReadOnlyList<ActivityCard>> GetUserCardsAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>One of the user's cards with its flags, or null if it doesn't exist or isn't theirs.</summary>
    Task<ActivityCard?> GetUserCardAsync(long cardId, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies the user's edit to one of their cards. A field whose value
    /// changes, or that's in <see cref="CardEdit.CheckedFields"/>, loses its flag.
    /// </summary>
    /// <returns>The edited card with its remaining flags, or null if it doesn't exist or isn't theirs.</returns>
    Task<ActivityCard?> UpdateUserCardAsync(long cardId, string userId, CardEdit edit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes one of the user's cards, its flags and its finished plans (its
    /// capture stays, Done). A card in an open plan stays (R4.3, D55).
    /// </summary>
    /// <returns>False if it doesn't exist or isn't theirs.</returns>
    /// <exception cref="Plannr.Services.Exceptions.PlanConflictException">The card is in an open plan.</exception>
    Task<bool> DeleteUserCardAsync(long cardId, string userId, CancellationToken cancellationToken = default);
}
