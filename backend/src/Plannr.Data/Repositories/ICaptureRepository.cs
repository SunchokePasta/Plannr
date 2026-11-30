using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>
/// The Captures table, and the rules for moving a capture between states
/// (D37). The API is its only user (D41): the worker reaches it through the
/// API's /internal endpoints. Every change that has to be "first one wins"
/// is a single conditional update, checked and made by MySQL in one step.
/// </summary>
public interface ICaptureRepository
{
    /// <summary>Saves a newly shared link as <see cref="CaptureStatus.Waiting"/>.</summary>
    Task<Capture> AddCaptureAsync(string userId, Uri sourceUrl, CancellationToken cancellationToken = default);

    /// <summary>One capture by id, or null.</summary>
    Task<Capture?> GetCaptureAsync(long captureId, CancellationToken cancellationToken = default);

    /// <summary>One of the user's captures with its card, or null if it doesn't exist or isn't theirs.</summary>
    Task<Capture?> GetUserCaptureAsync(long captureId, string userId, CancellationToken cancellationToken = default);

    /// <summary>The user's captures still waiting, processing or failed, newest first: the wishlist's placeholders.</summary>
    Task<IReadOnlyList<Capture>> GetUserOpenCapturesAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>The user's newest capture of exactly this link that's still waiting or processing, or null: a repeated share hands this back.</summary>
    Task<Capture?> GetUserUnfinishedCaptureForLinkAsync(string userId, Uri link, CancellationToken cancellationToken = default);

    /// <summary>A new Waiting screenshot capture and its picture, saved together (R2.2).</summary>
    Task<Capture> AddImageCaptureAsync(string userId, byte[] bytes, string mediaType, byte[] fingerprint, CancellationToken cancellationToken = default);

    /// <summary>
    /// The user's Waiting or Processing capture of the picture with this
    /// fingerprint, if any: the same picture shared twice is one capture.
    /// </summary>
    Task<Capture?> GetUserUnfinishedCaptureForImageAsync(string userId, byte[] fingerprint, CancellationToken cancellationToken = default);

    /// <summary>The picture of a capture a worker is processing; null for any other (finished, removed, waiting).</summary>
    Task<CaptureImage?> GetProcessingCaptureImageAsync(long captureId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes one of the user's captures that hasn't made a card (cancels a
    /// waiting one, dismisses a failed one). One that made a card is left
    /// alone: deleting it would delete its card too.
    /// </summary>
    Task DeleteUserUnfinishedCaptureAsync(long captureId, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the oldest capture a worker may start, all in one atomic step, so
    /// two workers asking at the same moment never get the same one:
    /// <list type="bullet">
    /// <item>a <see cref="CaptureStatus.Waiting"/> capture, or</item>
    /// <item>a <see cref="CaptureStatus.Processing"/> one whose lease (<see cref="Capture.ClaimedAt"/>)
    /// is older than <paramref name="lease"/>: its worker went quiet.</item>
    /// </list>
    /// The capture becomes Processing, leased to <paramref name="workerId"/>
    /// from now, with one more attempt. An expired one that has already had
    /// <paramref name="maxAttempts"/> is marked Failed instead of being handed out again.
    /// </summary>
    /// <returns>The claimed capture, or null when there's nothing to do.</returns>
    Task<Capture?> ClaimNextCaptureAsync(string workerId, TimeSpan lease, int maxAttempts, CancellationToken cancellationToken = default);

    /// <summary>Marks it Done (its card records the capture it came from). The first result wins: false (and no change) if it had already finished.</summary>
    Task<bool> MarkCaptureDoneAsync(long captureId, CancellationToken cancellationToken = default);

    /// <summary>Marks it Failed. The first result wins: false (and no change) if it had already finished.</summary>
    Task<bool> MarkCaptureFailedAsync(long captureId, string userMessage, string errorReference, CancellationToken cancellationToken = default);

    /// <summary>Done or Failed captures whose user hasn't been told yet (<see cref="Capture.AnnouncedAt"/> is null), oldest first, each with its card.</summary>
    Task<IReadOnlyList<Capture>> GetUnannouncedCapturesAsync(int max, CancellationToken cancellationToken = default);

    /// <summary>Records that the user was told it finished.</summary>
    Task MarkCaptureAnnouncedAsync(long captureId, CancellationToken cancellationToken = default);
}
