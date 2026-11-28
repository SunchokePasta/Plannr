using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plannr.Data.Configurations;
using Plannr.Data.Entities;
using Plannr.Services.DTOs;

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

    public async Task<bool> DeleteUserCardAsync(long cardId, string userId, CancellationToken cancellationToken = default) =>
        await _db.Cards.Where(c => c.Id == cardId && c.UserId == userId).ExecuteDeleteAsync(cancellationToken) == 1;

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
