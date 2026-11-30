using Microsoft.AspNetCore.Mvc;
using Plannr.Api.Accounts;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;

namespace Plannr.Api.Controllers;

/// <summary>
/// The wishlist (§3 ⑮-⑯): your cards only. Someone else's card answers
/// exactly as a missing one does, a 404, so nobody can find out what exists.
/// </summary>
[ApiController]
[Route("api/v1/cards")]
public sealed class CardsController(ICardRepository cards) : ControllerBase
{
    private readonly ICardRepository _cards = cards;

    /// <summary>Your wishlist, newest first, each card with its flags.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CardResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<CardResponse>> GetCardsAsync(CancellationToken cancellationToken) =>
        (await _cards.GetUserCardsAsync(User.GetUserId(), cancellationToken)).Select(CardResponse.From).ToList();

    [HttpGet("{cardId:long}")]
    [ProducesResponseType<CardResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<CardResponse> GetCardAsync(long cardId, CancellationToken cancellationToken) =>
        CardResponse.From(await _cards.GetUserCardAsync(cardId, User.GetUserId(), cancellationToken)
            ?? throw CardNotFound(cardId));

    /// <summary>Saves the edit screen. A changed or ticked field loses its flag.</summary>
    [HttpPut("{cardId:long}")]
    [ProducesResponseType<CardResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<CardResponse> UpdateCardAsync(long cardId, UpdateCardRequest request, CancellationToken cancellationToken) =>
        CardResponse.From(await _cards.UpdateUserCardAsync(cardId, User.GetUserId(), request.ToCardEdit(), cancellationToken)
            ?? throw CardNotFound(cardId));

    /// <summary>
    /// Safe to repeat: a card that's already gone (or was never yours) still
    /// answers 204. A card in an open plan is a 409 until the plan is
    /// confirmed or cancelled (R4.3, D55); its finished plans go with it.
    /// </summary>
    [HttpDelete("{cardId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCardAsync(long cardId, CancellationToken cancellationToken)
    {
        await _cards.DeleteUserCardAsync(cardId, User.GetUserId(), cancellationToken);
        return NoContent();
    }

    private EntityNotFoundException CardNotFound(long cardId) => new("card", $"card {cardId} for user {User.GetUserId()}");
}
