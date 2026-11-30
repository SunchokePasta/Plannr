using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plannr.Data.Configurations;
using Plannr.Data.Entities;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;

namespace Plannr.Data.Repositories;

internal sealed class CardRepository(PlannrDbContext db, TimeProvider time) : ICardRepository
{
    private readonly PlannrDbContext _db = db;
    private readonly TimeProvider _time = time;

    public async Task<long> AddCardFromDraftAsync(long captureId, string userId, CardDraft draft, CancellationToken cancellationToken = default)
    {
        var card = BuildCardFromDraft(captureId, userId, draft, _time.GetUtcNow());
        _db.Cards.Add(card);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return card.Id;
        }
        catch (DbUpdateException exception) when (exception.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
        {
            // The capture already has its card: the first stays. Forget the refused
            // one, or the next save in this request would try to insert it again.
            _db.Entry(card).State = EntityState.Detached;
            return await _db.Cards.Where(c => c.CaptureId == captureId).Select(c => c.Id).SingleAsync(cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ActivityCard>> GetUserCardsAsync(string userId, CancellationToken cancellationToken = default) =>
        await _db.Cards.AsNoTracking()
            .Include(c => c.Flags)
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

    public Task<ActivityCard?> GetUserCardAsync(long cardId, string userId, CancellationToken cancellationToken = default) =>
        _db.Cards.AsNoTracking()
            .Include(c => c.Flags)
            .SingleOrDefaultAsync(c => c.Id == cardId && c.UserId == userId, cancellationToken);

    public async Task<ActivityCard?> UpdateUserCardAsync(long cardId, string userId, CardEdit edit, CancellationToken cancellationToken = default)
    {
        var card = await _db.Cards.Include(c => c.Flags).SingleOrDefaultAsync(c => c.Id == cardId && c.UserId == userId, cancellationToken);
        if (card is null)
        {
            return null;
        }

        // Which flags go: the fields the user ticked, plus every field whose value changes below.
        var checkedFields = new HashSet<CardField>(edit.CheckedFields);

        void Change<T>(CardField field, T current, T updated, Action<T> set)
        {
            if (!EqualityComparer<T>.Default.Equals(current, updated))
            {
                set(updated);
                checkedFields.Add(field);
            }
        }

        Change(CardField.Title, card.Title, edit.Title, v => card.Title = v);
        Change(CardField.Description, card.Description, edit.Description, v => card.Description = v);
        Change(CardField.StartsAt, (card.StartsAt, card.StartTimeKnown), (edit.StartsAt, edit.StartTimeKnown),
            v => (card.StartsAt, card.StartTimeKnown) = v);
        Change(CardField.EndsAt, (card.EndsAt, card.EndTimeKnown), (edit.EndsAt, edit.EndTimeKnown),
            v => (card.EndsAt, card.EndTimeKnown) = v);
        Change(CardField.LocationName, card.LocationName, edit.LocationName, v => card.LocationName = v);
        Change(CardField.Address, card.Address, edit.Address, v => card.Address = v);

        // One flag covers the whole price.
        Change(CardField.Price, (card.PriceMinPence, card.PriceMaxPence, card.Currency), (edit.PriceMinPence, edit.PriceMaxPence, edit.Currency),
            v => (card.PriceMinPence, card.PriceMaxPence, card.Currency) = v);
        Change(CardField.Category, card.Category, edit.Category, v => card.Category = v);

        // Taken out of the card's list, EF deletes them: a flag can't exist without its card.
        card.Flags.RemoveAll(f => checkedFields.Contains(f.Field));
        card.UpdatedAt = _time.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
        return card;
    }

    public async Task<bool> DeleteUserCardAsync(long cardId, string userId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        // The card's lock: a plan can't be sent while it's being deleted, or the other way round.
        if (!await _db.LockUserCardAsync(cardId, userId, cancellationToken))
        {
            return false;
        }

        // R4.3 (D55): an open plan keeps the card; finished plans (confirmed or cancelled) go with it.
        if (await _db.Plans.AnyAsync(p => p.CardId == cardId && p.Status == PlanStatus.Open, cancellationToken))
        {
            throw PlanConflictException.CardInOpenPlan(cardId);
        }

        await _db.Plans.Where(p => p.CardId == cardId).ExecuteDeleteAsync(cancellationToken);
        await _db.Cards.Where(c => c.Id == cardId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static ActivityCard BuildCardFromDraft(long captureId, string userId, CardDraft draft, DateTimeOffset now) => new()
    {
        UserId = userId,
        CaptureId = captureId,
        SourceType = draft.SourceType,
        SourceUrl = TextFit.LinkIfItFits(draft.SourceUrl, ActivityCardConfiguration.UrlMaxLength),
        Title = TextFit.CutToFit(draft.Title, ActivityCardConfiguration.TitleMaxLength),
        Description = draft.Description,
        StartsAt = draft.StartsAt,
        StartTimeKnown = draft.StartTimeKnown,
        EndsAt = draft.EndsAt,
        EndTimeKnown = draft.EndTimeKnown,
        LocationName = TextFit.CutToFit(draft.LocationName, ActivityCardConfiguration.LocationNameMaxLength),
        Address = TextFit.CutToFit(draft.Address, ActivityCardConfiguration.AddressMaxLength),
        PriceMinPence = draft.PriceMinPence,
        PriceMaxPence = draft.PriceMaxPence,
        Currency = draft.Currency is { Length: 3 } ? draft.Currency : null,
        Category = TextFit.CutToFit(draft.Category, ActivityCardConfiguration.CategoryMaxLength),
        ThumbnailUrl = TextFit.LinkIfItFits(draft.ThumbnailUrl, ActivityCardConfiguration.UrlMaxLength),
        UsedLlm = draft.UsedLlm,
        HasEventData = draft.HasEventData,
        FetchedWith = draft.FetchedWith,
        CreatedAt = now,
        UpdatedAt = now,
        Flags = draft.Flags.Select(f => new CardFieldFlag { Field = f.Field, Reason = f.Reason, Confidence = f.Confidence }).ToList(),
    };
}
