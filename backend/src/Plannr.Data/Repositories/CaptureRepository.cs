using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Plannr.Data.Configurations;
using Plannr.Data.Entities;
using Plannr.Services.DTOs;
using Plannr.Services.Diagnostics;

namespace Plannr.Data.Repositories;

internal sealed class CaptureRepository(PlannrDbContext db, TimeProvider time, ILogger<CaptureRepository> logger) : ICaptureRepository
{
    /// <summary>Shown to the user when a capture's worker went quiet too many times.</summary>
    public const string OutOfAttemptsMessage = "We couldn't make a card from this. Try sharing it again.";

    /// <summary>How many times one claim looks again after another worker took its candidate first.</summary>
    internal const int MaxClaimTries = 5;

    private readonly PlannrDbContext _db = db;
    private readonly TimeProvider _time = time;
    private readonly ILogger<CaptureRepository> _logger = logger;

    public async Task<Capture> AddCaptureAsync(string userId, Uri sourceUrl, CancellationToken cancellationToken = default)
    {
        var capture = new Capture { UserId = userId, SourceUrl = sourceUrl, Status = CaptureStatus.Waiting, CreatedAt = _time.GetUtcNow() };
        _db.Captures.Add(capture);
        await _db.SaveChangesAsync(cancellationToken);
        return capture;
    }

    public Task<Capture?> GetCaptureAsync(long captureId, CancellationToken cancellationToken = default) =>
        _db.Captures.AsNoTracking().SingleOrDefaultAsync(c => c.Id == captureId, cancellationToken);

    public Task<Capture?> GetUserCaptureAsync(long captureId, string userId, CancellationToken cancellationToken = default) =>
        _db.Captures.AsNoTracking().Include(c => c.Card)
            .SingleOrDefaultAsync(c => c.Id == captureId && c.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<Capture>> GetUserOpenCapturesAsync(string userId, CancellationToken cancellationToken = default) =>
        await _db.Captures.AsNoTracking()
            .Where(c => c.UserId == userId && c.Status != CaptureStatus.Done)
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

    public Task<Capture?> GetUserUnfinishedCaptureForLinkAsync(string userId, Uri link, CancellationToken cancellationToken = default) =>
        _db.Captures.AsNoTracking()
            .Where(c => c.UserId == userId && c.SourceUrl == link
                && (c.Status == CaptureStatus.Waiting || c.Status == CaptureStatus.Processing))
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<Capture> AddImageCaptureAsync(string userId, byte[] bytes, string mediaType, byte[] fingerprint, CancellationToken cancellationToken = default)
    {
        var capture = new Capture { UserId = userId, Kind = CaptureKind.Image, Status = CaptureStatus.Waiting, CreatedAt = _time.GetUtcNow() };

        // One save: EF inserts the capture, then its picture with the capture's new id.
        _db.CaptureImages.Add(new CaptureImage { Capture = capture, Bytes = bytes, MediaType = mediaType, Fingerprint = fingerprint });
        await _db.SaveChangesAsync(cancellationToken);
        return capture;
    }

    public Task<Capture?> GetUserUnfinishedCaptureForImageAsync(string userId, byte[] fingerprint, CancellationToken cancellationToken = default) =>
        _db.CaptureImages.AsNoTracking()
            .Where(i => i.Fingerprint == fingerprint && i.Capture!.UserId == userId
                && (i.Capture.Status == CaptureStatus.Waiting || i.Capture.Status == CaptureStatus.Processing))
            .OrderByDescending(i => i.Capture!.CreatedAt).ThenByDescending(i => i.CaptureId)
            .Select(i => i.Capture!)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<CaptureImage?> GetProcessingCaptureImageAsync(long captureId, CancellationToken cancellationToken = default) =>
        _db.CaptureImages.AsNoTracking()
            .SingleOrDefaultAsync(i => i.CaptureId == captureId && i.Capture!.Status == CaptureStatus.Processing, cancellationToken);

    public Task DeleteUserUnfinishedCaptureAsync(long captureId, string userId, CancellationToken cancellationToken = default) =>
        _db.Captures.Where(c => c.Id == captureId && c.UserId == userId && c.Status != CaptureStatus.Done)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<Capture?> ClaimNextCaptureAsync(string workerId, TimeSpan lease, int maxAttempts, CancellationToken cancellationToken = default)
    {
        for (var tries = 0; tries < MaxClaimTries; tries++)
        {
            var now = _time.GetUtcNow();
            var expiredBefore = now - lease;

            var candidate = await GetOldestClaimableCaptureAsync(expiredBefore, cancellationToken);
            if (candidate is null)
            {
                return null;
            }

            if (candidate.Attempts >= maxAttempts)
            {
                await MarkCaptureOutOfAttemptsAsync(candidate.Id, candidate.Attempts, expiredBefore, cancellationToken);
                continue;
            }

            if (await TryTakeCaptureAsync(candidate.Id, workerId, expiredBefore, now, cancellationToken))
            {
                return await GetCaptureAsync(candidate.Id, cancellationToken);
            }
        }

        // Lost every race: the worker's next nudge or sweep asks again.
        return null;
    }

    public async Task<bool> MarkCaptureDoneAsync(long captureId, CancellationToken cancellationToken = default)
    {
        var done = await Unfinished(captureId).ExecuteUpdateAsync(set => set
            .SetProperty(c => c.Status, CaptureStatus.Done)
            .SetProperty(c => c.CompletedAt, _time.GetUtcNow()), cancellationToken) == 1;

        await DeleteCaptureImageAsync(captureId, cancellationToken);
        return done;
    }

    public async Task<bool> MarkCaptureFailedAsync(long captureId, string userMessage, string errorReference, CancellationToken cancellationToken = default)
    {
        var message = TextFit.CutToFit(userMessage, CaptureConfiguration.FailureMessageMaxLength);
        var reference = TextFit.CutToFit(errorReference, CaptureConfiguration.FailureReferenceMaxLength);
        var failed = await Unfinished(captureId).ExecuteUpdateAsync(set => set
            .SetProperty(c => c.Status, CaptureStatus.Failed)
            .SetProperty(c => c.CompletedAt, _time.GetUtcNow())
            .SetProperty(c => c.FailureMessage, message)
            .SetProperty(c => c.FailureReference, reference), cancellationToken) == 1;

        await DeleteCaptureImageAsync(captureId, cancellationToken);
        return failed;
    }

    public async Task<IReadOnlyList<Capture>> GetUnannouncedCapturesAsync(int max, CancellationToken cancellationToken = default) =>
        await _db.Captures.AsNoTracking()
            .Include(c => c.Card)
            .Where(c => (c.Status == CaptureStatus.Done || c.Status == CaptureStatus.Failed) && c.AnnouncedAt == null)
            .OrderBy(c => c.CompletedAt).ThenBy(c => c.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

    public Task MarkCaptureAnnouncedAsync(long captureId, CancellationToken cancellationToken = default) =>
        _db.Captures.Where(c => c.Id == captureId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.AnnouncedAt, _time.GetUtcNow()), cancellationToken);

    /// <summary>
    /// A finished capture's picture isn't needed any more, and screenshots
    /// can show other people's messages and names (D61): gone as soon as it
    /// finishes. Safe to repeat: a second call deletes nothing.
    /// </summary>
    private Task DeleteCaptureImageAsync(long captureId, CancellationToken cancellationToken) =>
        _db.CaptureImages.Where(i => i.CaptureId == captureId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>A capture that's neither Done nor Failed: the condition that makes "first result wins" one step.</summary>
    private IQueryable<Capture> Unfinished(long captureId) =>
        _db.Captures.Where(c => c.Id == captureId && c.Status != CaptureStatus.Done && c.Status != CaptureStatus.Failed);

    /// <summary>Waiting, or Processing with a lease that ran out (its worker went quiet).</summary>
    private IQueryable<Capture> Claimable(DateTimeOffset expiredBefore) =>
        _db.Captures.Where(c => c.Status == CaptureStatus.Waiting
            || (c.Status == CaptureStatus.Processing && c.ClaimedAt < expiredBefore));

    /// <summary>Just a look: two workers may both pick the same one, which <see cref="TryTakeCaptureAsync"/> settles.</summary>
    private Task<ClaimCandidate?> GetOldestClaimableCaptureAsync(DateTimeOffset expiredBefore, CancellationToken cancellationToken) =>
        Claimable(expiredBefore).AsNoTracking()
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Select(c => new ClaimCandidate(c.Id, c.Attempts))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Takes it only if it's still claimable: MySQL checks and changes the row
    /// in one step, so of two workers taking the same capture, one changes it
    /// and the other changes nothing.
    /// </summary>
    private async Task<bool> TryTakeCaptureAsync(long captureId, string workerId, DateTimeOffset expiredBefore, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Claimable(expiredBefore).Where(c => c.Id == captureId).ExecuteUpdateAsync(set => set
            .SetProperty(c => c.Status, CaptureStatus.Processing)
            .SetProperty(c => c.ClaimedBy, workerId)
            .SetProperty(c => c.ClaimedAt, now)
            .SetProperty(c => c.Attempts, c => c.Attempts + 1), cancellationToken) == 1;

    private async Task MarkCaptureOutOfAttemptsAsync(long captureId, int attempts, DateTimeOffset expiredBefore, CancellationToken cancellationToken)
    {
        var reference = ErrorReference.New();
        var failed = await Claimable(expiredBefore).Where(c => c.Id == captureId).ExecuteUpdateAsync(set => set
            .SetProperty(c => c.Status, CaptureStatus.Failed)
            .SetProperty(c => c.CompletedAt, _time.GetUtcNow())
            .SetProperty(c => c.FailureMessage, OutOfAttemptsMessage)
            .SetProperty(c => c.FailureReference, reference), cancellationToken) == 1;

        if (failed)
        {
            await DeleteCaptureImageAsync(captureId, cancellationToken);
            _logger.LogWarning("[{Reference}] Capture {CaptureId} ran out of attempts ({Attempts}); its workers kept going quiet. Marked Failed.",
                reference, captureId, attempts);
        }
    }

    private sealed record ClaimCandidate(long Id, int Attempts);
}
