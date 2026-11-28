using Plannr.Api.Notifications;
using Plannr.Api.Options;
using Plannr.Data.Repositories;
using Plannr.Services.Diagnostics;
using Plannr.Services.HandOffs;

namespace Plannr.Api.HandOffs;

/// <summary>
/// The end of the result hand-off (D37): tells each user their capture has
/// finished. Woken at once by the result endpoint (a nudge on its
/// WakeSignal), and every AnnouncementSweepSeconds anyway (the sweep), so
/// an announcement that failed, or was due when the API restarted, still
/// goes out.
///
/// The same shape as the worker's JobLoop (H4.3), without the slots.
/// </summary>
public sealed class ResultAnnouncer(
    IServiceScopeFactory scopes,
    WakeSignal signal,
    HandOffOptions options,
    ILogger<ResultAnnouncer> logger) : BackgroundService
{
    private readonly IServiceScopeFactory _scopes = scopes;
    private readonly WakeSignal _signal = signal;
    private readonly HandOffOptions _options = options;
    private readonly ILogger<ResultAnnouncer> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // A round before the first wait: anything left from before a restart goes out at once.
        while (true)
        {
            try
            {
                await AnnouncePendingAsync(stoppingToken);
            }
            // Not "is not OperationCanceledException": a timed-out push is one too, and must not end the loop.
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "[{Reference}] Announcing finished captures failed.", ErrorReference.New());
            }

            await _signal.WaitAsync(_options.AnnouncementSweep, stoppingToken);
        }
    }

    /// <summary>One round: announces every finished, unannounced capture (up to the batch size).</summary>
    /// <returns>How many were announced.</returns>
    internal async Task<int> AnnouncePendingAsync(CancellationToken cancellationToken)
    {
        // A scope per round: the repository is short-lived, this service lives for the whole program.
        using var scope = _scopes.CreateScope();
        var captures = scope.ServiceProvider.GetRequiredService<ICaptureRepository>();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();

        var announced = 0;
        foreach (var capture in await captures.GetUnannouncedCapturesAsync(_options.AnnouncementBatchSize, cancellationToken))
        {
            try
            {
                await notifications.CaptureFinishedAsync(capture, cancellationToken);
                await captures.MarkCaptureAnnouncedAsync(capture.Id, cancellationToken);
                announced++;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // One user's failure mustn't hold up the rest; this one stays unannounced for the next round.
                _logger.LogWarning(exception, "[{Reference}] Couldn't announce capture {CaptureId}; trying again next round.",
                    ErrorReference.New(), capture.Id);
            }
        }

        return announced;
    }
}
