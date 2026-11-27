using Plannr.Services.APIs;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.HandOffs;
using Plannr.Worker.Options;

namespace Plannr.Worker.HandOffs;

/// <summary>
/// The worker's main loop, its side of the job hand-off (D37): claim jobs
/// from the API while a slot is free, run each one in the background, and
/// otherwise wait for a nudge (the API's wake call, or one of its own jobs
/// finishing) or the sweep interval, whichever comes first.
///
/// A slot is a place for one job to run. There are WorkerOptions.Slots of
/// them, so that many captures run at once and no more.
///
/// A BackgroundService: the host calls ExecuteAsync once at startup, and
/// cancels its token at shutdown.
/// </summary>
public sealed class JobLoop(
    IServiceScopeFactory scopes,
    WakeSignal signal,
    WorkerOptions options,
    ILogger<JobLoop> logger) : BackgroundService
{
    /// <summary>
    /// Makes short-lived services (the API client, a job's processor) for
    /// this long-lived one: `using var scope = _scopes.CreateScope();` then
    /// `scope.ServiceProvider.GetRequiredService&lt;T&gt;()`.
    /// </summary>
    private readonly IServiceScopeFactory _scopes = scopes;

    private readonly WakeSignal _signal = signal;
    private readonly WorkerOptions _options = options;
    private readonly ILogger<JobLoop> _logger = logger;

    // At most Slots captures (and Chromium pages) run at once.
    private readonly SemaphoreSlim _slots = new(options.Slots, options.Slots);

    /// <summary>For the tests: slots not running a job right now.</summary>
    public int FreeSlots => _slots.CurrentCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    await ClaimWhileSlotsFreeAsync(stoppingToken);
                }
                // Not "is not OperationCanceledException": an HTTP timeout is one too, and must not end the loop.
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogWarning("Couldn't claim jobs ({Message}); trying again at the next nudge or sweep.",
                        exception.Message);
                }

                // Throws at shutdown, which ends the loop.
                await _signal.WaitAsync(_options.Sweep, stoppingToken);
            }
        }
        finally
        {
            // Taking every slot back means no job is still running.
            for (var i = 0; i < _options.Slots; i++)
            {
                await _slots.WaitAsync(CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// One round: claims and starts jobs until every slot is busy or the API
    /// has nothing waiting. Public so the tests can run a round without the loop.
    /// </summary>
    public async Task ClaimWhileSlotsFreeAsync(CancellationToken cancellationToken)
    {
        // WaitAsync(0) takes a slot only if one is free right now.
        while (await _slots.WaitAsync(0, cancellationToken))
        {
            ClaimedCapture? job;
            try
            {
                using var scope = _scopes.CreateScope();
                job = await scope.ServiceProvider.GetRequiredService<IPlannrInternalApi>()
                    .ClaimAsync(new ClaimRequest(_options.WorkerId), cancellationToken);
            }
            catch
            {
                _slots.Release();
                throw;
            }

            if (job is null)
            {
                _slots.Release();
                return;
            }

            _logger.LogInformation("Claimed capture {CaptureId} (attempt {Attempt}).", job.CaptureId, job.Attempt);

            // Runs beside the loop and keeps its slot until it ends. CancellationToken.None so it always
            // starts: a job that never started would never give its slot back.
            _ = Task.Run(() => RunJobAsync(job, cancellationToken), CancellationToken.None);
        }
    }

    private async Task RunJobAsync(ClaimedCapture job, CancellationToken cancellationToken)
    {
        try
        {
            // A scope per job: its own processor and API client, disposed when the job ends.
            using var scope = _scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ICaptureJobProcessor>()
                .ProcessAsync(job, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down: the lease runs out and the job is claimed again later.
        }
        catch (Exception exception)
        {
            // The processor handles its own failures, so this is a bug; it mustn't cost a slot.
            _logger.LogError(exception, "[{Reference}] Capture {CaptureId} crashed the job runner.",
                ErrorReference.New(), job.CaptureId);
        }
        finally
        {
            _slots.Release();
            // A slot just came free: look for more work now, not at the next sweep.
            _signal.Nudge();
        }
    }
}
