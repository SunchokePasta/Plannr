using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;

namespace Plannr.Tests.Data;

/// <summary>
/// S3.2 and H7.1: CaptureRepository against real MySQL (plannr_test), on a
/// clock the tests move. Each test starts with no captures at all, because the
/// claim looks at every capture.
/// </summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class CaptureRepositoryTests : IAsyncLifetime
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);
    private const int MaxAttempts = 3;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeLogger<CaptureRepository> _logger = new();
    private ServiceProvider _services = null!;
    private string _userId = null!;

    public async Task InitializeAsync()
    {
        _services = await TestDatabase.ServicesAsync();
        _userId = await WithDbAsync(async db =>
        {
            await db.Captures.ExecuteDeleteAsync();
            var id = Guid.NewGuid().ToString();
            db.Users.Add(new PlannrUser { Id = id, UserName = $"{id}@example.test", Email = $"{id}@example.test", DisplayName = "Sam" });
            await db.SaveChangesAsync();
            return id;
        });
    }

    public async Task DisposeAsync() => await _services.DisposeAsync();

    /// <summary>Each call gets its own request-sized scope, as the server would, with the test's clock.</summary>
    private async Task<T> WithCapturesAsync<T>(Func<ICaptureRepository, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(new CaptureRepository(scope.ServiceProvider.GetRequiredService<PlannrDbContext>(), _time, _logger));
    }

    private async Task<T> WithDbAsync<T>(Func<PlannrDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<PlannrDbContext>());
    }

    private async Task<long> NewCaptureAsync()
    {
        var capture = await WithCapturesAsync(captures => captures.AddCaptureAsync(_userId, new Uri("https://example.test/market")));
        _time.Advance(TimeSpan.FromSeconds(1));
        return capture.Id;
    }

    private Task<Capture?> ClaimAsync(string workerId = "worker-1") =>
        WithCapturesAsync(captures => captures.ClaimNextCaptureAsync(workerId, Lease, MaxAttempts));

    private Task<Capture?> GetAsync(long captureId) => WithCapturesAsync(captures => captures.GetCaptureAsync(captureId));

    [Fact]
    public async Task ANewCapture_IsWaiting()
    {
        var capture = await GetAsync(await NewCaptureAsync());

        Assert.Equal(CaptureStatus.Waiting, capture!.Status);
        Assert.Equal(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero), capture.CreatedAt);
    }

    [Fact]
    public async Task MarkingDone_WinsOnlyOnce()
    {
        var captureId = await NewCaptureAsync();

        Assert.True(await WithCapturesAsync(captures => captures.MarkCaptureDoneAsync(captureId)));
        Assert.False(await WithCapturesAsync(captures => captures.MarkCaptureDoneAsync(captureId)));

        var capture = await GetAsync(captureId);
        Assert.Equal(CaptureStatus.Done, capture!.Status);
        Assert.Equal(_time.GetUtcNow(), capture.CompletedAt);
    }

    [Fact]
    public async Task MarkingFailed_SavesTheMessageAndReference_AndBeatsALaterDone()
    {
        var captureId = await NewCaptureAsync();

        Assert.True(await WithCapturesAsync(captures => captures.MarkCaptureFailedAsync(captureId, "Couldn't read this page.", "ab12cd34:01:01")));
        Assert.False(await WithCapturesAsync(captures => captures.MarkCaptureDoneAsync(captureId)));

        var capture = await GetAsync(captureId);
        Assert.Equal(CaptureStatus.Failed, capture!.Status);
        Assert.Equal("Couldn't read this page.", capture.FailureMessage);
        Assert.Equal("ab12cd34:01:01", capture.FailureReference);
    }

    [Fact]
    public async Task TheAnnouncer_GetsFinishedUntoldCaptures_OldestFirst_WithTheirCards()
    {
        var done = await NewCaptureAsync();
        var failed = await NewCaptureAsync();
        await NewCaptureAsync();
        var cardId = await WithDbAsync(async db =>
        {
            var card = new ActivityCard { UserId = _userId, CaptureId = done, Title = "Thrift Market", CreatedAt = _time.GetUtcNow(), UpdatedAt = _time.GetUtcNow() };
            db.Cards.Add(card);
            await db.SaveChangesAsync();
            return card.Id;
        });
        await WithCapturesAsync(captures => captures.MarkCaptureDoneAsync(done));
        _time.Advance(TimeSpan.FromSeconds(1));
        await WithCapturesAsync(captures => captures.MarkCaptureFailedAsync(failed, "Couldn't read this page.", "ab12cd34:01:01"));

        var untold = await WithCapturesAsync(captures => captures.GetUnannouncedCapturesAsync(10));

        Assert.Equal(new[] { done, failed }, untold.Select(c => c.Id));
        Assert.Equal(cardId, untold[0].Card?.Id);

        await WithCapturesAsync(async captures => { await captures.MarkCaptureAnnouncedAsync(done); return true; });
        Assert.Equal(new[] { failed }, (await WithCapturesAsync(captures => captures.GetUnannouncedCapturesAsync(10))).Select(c => c.Id));
    }

    [Fact]
    public async Task TheClaim_TakesTheOldestWaitingCapture()
    {
        var oldest = await NewCaptureAsync();
        await NewCaptureAsync();

        var claimed = await ClaimAsync("worker-7");

        Assert.Equal(oldest, claimed!.Id);
        Assert.Equal(CaptureStatus.Processing, claimed.Status);
        Assert.Equal("worker-7", claimed.ClaimedBy);
        Assert.Equal(_time.GetUtcNow(), claimed.ClaimedAt);
        Assert.Equal(1, claimed.Attempts);
    }

    [Fact]
    public async Task TheClaim_ReturnsNothing_WhenNothingIsWaiting()
    {
        var captureId = await NewCaptureAsync();
        await WithCapturesAsync(captures => captures.MarkCaptureDoneAsync(captureId));

        Assert.Null(await ClaimAsync());
    }

    [Fact]
    public async Task TwoClaimsRacing_NeverGetTheSameCapture()
    {
        // A few rounds, so the two claims really do overlap at least once.
        for (var round = 0; round < 10; round++)
        {
            await WithDbAsync(db => db.Captures.ExecuteDeleteAsync());
            await NewCaptureAsync();

            var claims = await Task.WhenAll(Task.Run(() => ClaimAsync("worker-a")), Task.Run(() => ClaimAsync("worker-b")));

            Assert.Single(claims, c => c is not null);
        }
    }

    [Fact]
    public async Task TwoClaimsRacingForTwoCaptures_GetOneEach()
    {
        for (var round = 0; round < 10; round++)
        {
            await WithDbAsync(db => db.Captures.ExecuteDeleteAsync());
            await NewCaptureAsync();
            await NewCaptureAsync();

            var claims = await Task.WhenAll(Task.Run(() => ClaimAsync("worker-a")), Task.Run(() => ClaimAsync("worker-b")));

            Assert.All(claims, c => Assert.NotNull(c));
            Assert.NotEqual(claims[0]!.Id, claims[1]!.Id);
        }
    }

    [Fact]
    public async Task ALeaseStillRunning_IsNotClaimedAgain()
    {
        await NewCaptureAsync();
        await ClaimAsync("worker-1");
        _time.Advance(Lease - TimeSpan.FromSeconds(1));

        Assert.Null(await ClaimAsync("worker-2"));
    }

    [Fact]
    public async Task AnExpiredLease_IsClaimedAgain_WithOneMoreAttempt()
    {
        var captureId = await NewCaptureAsync();
        await ClaimAsync("worker-1");
        _time.Advance(Lease + TimeSpan.FromSeconds(1));

        var claimed = await ClaimAsync("worker-2");

        Assert.Equal(captureId, claimed!.Id);
        Assert.Equal("worker-2", claimed.ClaimedBy);
        Assert.Equal(2, claimed.Attempts);
    }

    [Fact]
    public async Task ACaptureOutOfAttempts_IsFailed_NotHandedOut()
    {
        var captureId = await NewCaptureAsync();
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            Assert.NotNull(await ClaimAsync($"worker-{attempt}"));
            _time.Advance(Lease + TimeSpan.FromSeconds(1));
        }

        Assert.Null(await ClaimAsync("worker-last"));

        var capture = await GetAsync(captureId);
        Assert.Equal(CaptureStatus.Failed, capture!.Status);
        Assert.Equal(CaptureRepository.OutOfAttemptsMessage, capture.FailureMessage);
        var warning = _logger.Collector.LatestRecord;
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(capture.FailureReference!, warning.Message);
    }
}
