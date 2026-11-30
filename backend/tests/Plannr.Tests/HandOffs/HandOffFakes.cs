using Plannr.Api.Contracts;
using System.Net;
using System.Net.Http.Headers;
using Plannr.Api.HandOffs;
using Plannr.Api.Notifications;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.APIs;
using Plannr.Services.DTOs;
using Plannr.Services.HandOffs;
using Plannr.Services.Interfaces;
using Refit;

namespace Plannr.Tests.HandOffs;

// Stand-ins for everything the hand-off classes talk to. Deliberately dumb:
// they hold what the test puts in and record what they're asked, so each
// test decides exactly what the other side "did". The real rules (which
// capture a claim takes, leases) belong to the MySQL repository and are
// tested against MySQL (H7).

/// <summary>
/// Captures in a list; the next claim hands out whatever the test queued.
/// Locked throughout, because the announcer's loop reads it from another
/// thread while a test adds to it.
/// </summary>
public sealed class FakeCaptureRepository : ICaptureRepository
{
    private readonly Lock _lock = new();

    public List<Capture> Saved { get; } = [];

    public Queue<Capture?> NextClaims { get; } = new();

    public List<(string WorkerId, TimeSpan Lease, int MaxAttempts)> ClaimCalls { get; } = [];

    public List<long> Completed { get; } = [];

    public List<(long CaptureId, string UserMessage, string Reference)> FailedCalls { get; } = [];

    public List<long> Announced { get; } = [];

    /// <summary>Screenshot captures' pictures, by capture id, as AddImageCaptureAsync saved them.</summary>
    public Dictionary<long, CaptureImage> Images { get; } = [];

    /// <summary>Adds a capture the way a test sets one up, under the same lock the loop reads with.</summary>
    public Capture Add(Capture capture)
    {
        lock (_lock)
        {
            Saved.Add(capture);
            return capture;
        }
    }

    public Task<Capture> AddCaptureAsync(string userId, Uri sourceUrl, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(Add(new Capture { Id = Saved.Count + 1, UserId = userId, SourceUrl = sourceUrl }));
        }
    }

    public Task<Capture> AddImageCaptureAsync(string userId, byte[] bytes, string mediaType, byte[] fingerprint, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            var capture = Add(new Capture { Id = Saved.Count + 1, UserId = userId, Kind = CaptureKind.Image });
            Images[capture.Id] = new CaptureImage { CaptureId = capture.Id, Capture = capture, Bytes = bytes, MediaType = mediaType, Fingerprint = fingerprint };
            return Task.FromResult(capture);
        }
    }

    public Task<Capture?> GetUserUnfinishedCaptureForImageAsync(string userId, byte[] fingerprint, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(Images.Values
                .Where(i => i.Fingerprint.SequenceEqual(fingerprint) && i.Capture!.UserId == userId
                    && i.Capture.Status is CaptureStatus.Waiting or CaptureStatus.Processing)
                .Select(i => i.Capture)
                .LastOrDefault());
        }
    }

    public Task<CaptureImage?> GetProcessingCaptureImageAsync(long captureId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(Images.TryGetValue(captureId, out var image) && image.Capture!.Status == CaptureStatus.Processing ? image : null);
        }
    }

    public Task<Capture?> GetCaptureAsync(long captureId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(Saved.SingleOrDefault(c => c.Id == captureId));
        }
    }

    public Task<Capture?> GetUserCaptureAsync(long captureId, string userId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(Saved.SingleOrDefault(c => c.Id == captureId && c.UserId == userId));
        }
    }

    public Task<IReadOnlyList<Capture>> GetUserOpenCapturesAsync(string userId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<Capture>>(Saved.Where(c => c.UserId == userId && c.Status != CaptureStatus.Done).Reverse().ToList());
        }
    }

    public Task<Capture?> GetUserUnfinishedCaptureForLinkAsync(string userId, Uri link, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(Saved.LastOrDefault(c => c.UserId == userId && c.SourceUrl == link
                && c.Status is CaptureStatus.Waiting or CaptureStatus.Processing));
        }
    }

    public Task DeleteUserUnfinishedCaptureAsync(long captureId, string userId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            Saved.RemoveAll(c => c.Id == captureId && c.UserId == userId && c.Status != CaptureStatus.Done);
            return Task.CompletedTask;
        }
    }

    public Task<Capture?> ClaimNextCaptureAsync(string workerId, TimeSpan lease, int maxAttempts, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            ClaimCalls.Add((workerId, lease, maxAttempts));
            return Task.FromResult(NextClaims.Count > 0 ? NextClaims.Dequeue() : null);
        }
    }

    public Task<bool> MarkCaptureDoneAsync(long captureId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            Completed.Add(captureId);
            return Task.FromResult(true);
        }
    }

    public Task<bool> MarkCaptureFailedAsync(long captureId, string userMessage, string errorReference, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            FailedCalls.Add((captureId, userMessage, errorReference));
            return Task.FromResult(true);
        }
    }

    public Task<IReadOnlyList<Capture>> GetUnannouncedCapturesAsync(int max, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<Capture>>(Saved
                .Where(c => c.Status is CaptureStatus.Done or CaptureStatus.Failed && c.AnnouncedAt is null && !Announced.Contains(c.Id))
                .Take(max)
                .ToList());
        }
    }

    public Task MarkCaptureAnnouncedAsync(long captureId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            Announced.Add(captureId);
            return Task.CompletedTask;
        }
    }
}

public sealed class FakeCardRepository : ICardRepository
{
    public List<(long CaptureId, string UserId, CardDraft Draft)> Added { get; } = [];

    public Task<long> AddCardFromDraftAsync(long captureId, string userId, CardDraft draft, CancellationToken cancellationToken = default)
    {
        Added.Add((captureId, userId, draft));
        return Task.FromResult(100L + Added.Count);
    }

    // The wishlist isn't part of the hand-offs; its tests use the real repository on MySQL.
    public Task<IReadOnlyList<ActivityCard>> GetUserCardsAsync(string userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The hand-off tests don't read the wishlist.");

    public Task<ActivityCard?> GetUserCardAsync(long cardId, string userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The hand-off tests don't read the wishlist.");

    public Task<ActivityCard?> UpdateUserCardAsync(long cardId, string userId, CardEdit edit, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The hand-off tests don't change the wishlist.");

    public Task<bool> DeleteUserCardAsync(long cardId, string userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The hand-off tests don't change the wishlist.");
}

/// <summary>Records who was told; fails for the capture ids the test lists. Locked, like the repository.</summary>
public sealed class FakeNotificationService : INotificationService
{
    private readonly Lock _lock = new();
    private readonly List<long> _told = [];

    public HashSet<long> FailFor { get; } = [];

    public long[] Told
    {
        get
        {
            lock (_lock)
            {
                return [.. _told];
            }
        }
    }

    // The plan and group messages (R5) aren't part of the hand-offs: nothing to record.
    public Task PlanCreatedAsync(IReadOnlyList<string> userIds, PlanCreatedMessage message, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task PlanAnsweredAsync(string organiserId, PlanAnsweredMessage message, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task PlanGoingChangedAsync(IReadOnlyList<string> userIds, PlanGoingChangedMessage message, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task PlanStatusChangedAsync(IReadOnlyList<string> userIds, PlanStatusChangedMessage message, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task GroupMembersChangedAsync(IReadOnlyList<string> userIds, GroupMembersChangedMessage message, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task CaptureFinishedAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (FailFor.Contains(capture.Id))
            {
                throw new InvalidOperationException($"Push service down for capture {capture.Id}.");
            }

            _told.Add(capture.Id);
            return Task.CompletedTask;
        }
    }
}

public sealed class FakeWorkerNudger : IWorkerNudger
{
    public int Nudges { get; private set; }

    public void Nudge() => Nudges++;
}

/// <summary>The worker's wake endpoint, answering however the test says.</summary>
public sealed class FakeWorkerWakeApi(Func<CancellationToken, Task> answer) : IWorkerWakeApi
{
    public int Calls { get; private set; }

    public Task WakeAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        return answer(cancellationToken);
    }
}

/// <summary>The API's /internal endpoints, as the worker sees them.</summary>
public sealed class FakePlannrInternalApi : IPlannrInternalApi
{
    private readonly Lock _lock = new();

    public Queue<ClaimedCapture?> Jobs { get; } = new();

    /// <summary>Queues a job for the next claim, under the lock the worker's loop claims with.</summary>
    public void AddJob(ClaimedCapture job)
    {
        lock (_lock)
        {
            Jobs.Enqueue(job);
        }
    }

    /// <summary>Thrown by each ClaimAsync call in turn, until it runs out (the API restarting, say).</summary>
    public Queue<Exception> ClaimFailures { get; } = new();

    /// <summary>Thrown by each ReportResultAsync call in turn, until it runs out; then calls succeed.</summary>
    public Queue<Exception> ReportFailures { get; } = new();

    public List<(long CaptureId, CaptureResult Result)> Reported { get; } = [];

    /// <summary>Screenshot pictures the worker can fetch, by capture id; anything else answers 404.</summary>
    public Dictionary<long, (byte[] Bytes, string MediaType)> Pictures { get; } = [];

    public List<long> PicturesFetched { get; } = [];

    public int Claims { get; private set; }

    public Task<ClaimedCapture?> ClaimAsync(ClaimRequest request, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            Claims++;
            if (ClaimFailures.Count > 0)
            {
                throw ClaimFailures.Dequeue();
            }

            return Task.FromResult(Jobs.Count > 0 ? Jobs.Dequeue() : null);
        }
    }

    public async Task<HttpContent> GetCaptureImageAsync(long captureId, CancellationToken cancellationToken = default)
    {
        (byte[] Bytes, string MediaType) picture;
        lock (_lock)
        {
            PicturesFetched.Add(captureId);
            if (!Pictures.TryGetValue(captureId, out picture))
            {
                picture = default;
            }
        }

        if (picture.Bytes is null)
        {
            throw await ApiException.Create(
                new HttpRequestMessage(HttpMethod.Get, $"http://api.test/internal/captures/{captureId}/image"),
                HttpMethod.Get, new HttpResponseMessage(HttpStatusCode.NotFound), new RefitSettings());
        }

        var content = new ByteArrayContent(picture.Bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(picture.MediaType!);
        return content;
    }

    public Task ReportResultAsync(long captureId, CaptureResult result, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            Reported.Add((captureId, result));
            if (ReportFailures.Count > 0)
            {
                throw ReportFailures.Dequeue();
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>A pipeline that returns a card or throws, as the test says; screenshots get their own answer.</summary>
public sealed class FakePipeline(Func<Uri, CardDraft> answer, Func<byte[], string, CardDraft>? screenshotAnswer = null) : IExtractionPipeline
{
    public List<(byte[] Image, string DeclaredMediaType)> Screenshots { get; } = [];

    public Task<CardDraft> ExtractFromLinkAsync(Uri url, CancellationToken cancellationToken = default) =>
        Task.FromResult(answer(url));

    public Task<CardDraft> ExtractFromImageAsync(byte[] image, string declaredMediaType, CancellationToken cancellationToken = default)
    {
        Screenshots.Add((image, declaredMediaType));
        return Task.FromResult((screenshotAnswer ?? throw new NotSupportedException("This test shares no screenshots."))(image, declaredMediaType));
    }
}

public static class HandOffTestData
{
    /// <summary>
    /// True if a nudge is waiting on <paramref name="signal"/>: waits on it
    /// briefly with a sweep interval that can't pass. Doesn't depend on how
    /// WaitAsync is written inside, only on what it does.
    /// </summary>
    public static async Task<bool> WasNudgedAsync(this WakeSignal signal)
    {
        using var giveUp = new CancellationTokenSource();
        var waiting = signal.WaitAsync(TimeSpan.FromDays(1), giveUp.Token);
        var first = await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromMilliseconds(300)));
        await giveUp.CancelAsync();
        return first == waiting && await waiting;
    }

    public const string Secret = "a-test-secret-that-is-long-enough-1234";

    public static readonly Uri Link = new("https://venue.example.com/events/thrift-market");

    public static CardDraft Card(string title = "Thrift Market") => new()
    {
        SourceUrl = Link,
        SourceType = SourceType.WebPage,
        Title = title
    };
}
