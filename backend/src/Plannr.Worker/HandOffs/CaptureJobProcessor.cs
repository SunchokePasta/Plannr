using System.Net;
using Plannr.Services.APIs;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;
using Plannr.Services.Interfaces;
using Plannr.Worker.Options;
using Refit;

namespace Plannr.Worker.HandOffs;

/// <summary>
/// One job, start to finish: run the extraction pipeline, then hand the
/// card (or the failure) back to the API (D37). The worker's error
/// boundary: every failure becomes a result the user sees, with an error
/// reference that finds this worker's log line.
/// </summary>
public sealed class CaptureJobProcessor(
    IExtractionPipeline pipeline,
    IPlannrInternalApi api,
    WorkerOptions options,
    TimeProvider time,
    ILogger<CaptureJobProcessor> logger) : ICaptureJobProcessor
{
    /// <summary>What the user sees for a failure that isn't a CaptureException (a bug, not a bad link).</summary>
    public const string UnexpectedFailureMessage = "Something went wrong reading this. Try sharing it again.";

    private readonly IExtractionPipeline _pipeline = pipeline;
    private readonly IPlannrInternalApi _api = api;
    private readonly WorkerOptions _options = options;

    /// <summary>The clock retry waits are measured on (a fake one in tests).</summary>
    private readonly TimeProvider _time = time;

    private readonly ILogger<CaptureJobProcessor> _logger = logger;

    public async Task ProcessAsync(ClaimedCapture job, CancellationToken cancellationToken)
    {
        var result = await ExtractAsync(job, cancellationToken);
        await HandBackAsync(job.CaptureId, result, cancellationToken);
    }

    // TODO(R2.3): a picture is fetched from the server and read with ExtractFromImageAsync (D36) (docs/guides/rest-of-server.md).
    private async Task<CaptureResult> ExtractAsync(ClaimedCapture job, CancellationToken cancellationToken)
    {
        // The first catch that fits wins, so the specific ones come first.
        try
        {
            return CaptureResult.Succeeded(await _pipeline.ExtractFromLinkAsync(job.SourceUrl, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CaptureException exception)
        {
            // Expected for some links (a 404, a page with nothing to read): the user sees its UserMessage.
            var reference = ErrorReference.New();
            _logger.LogWarning(exception, "[{Reference}] Capture {CaptureId} failed: {Message}",
                reference, job.CaptureId, exception.Message);
            return CaptureResult.Failed(exception.UserMessage, reference);
        }
        catch (Exception exception)
        {
            // A bug: the user gets a plain message, never the exception's own (it may name internals).
            var reference = ErrorReference.New();
            _logger.LogError(exception, "[{Reference}] Capture {CaptureId} failed unexpectedly.",
                reference, job.CaptureId);
            return CaptureResult.Failed(UnexpectedFailureMessage, reference);
        }
    }

    /// <summary>
    /// Sends the result, retrying while the API is unreachable or erroring.
    /// Repeating is safe (the API ignores a second copy). If it never gets
    /// through, the lease runs out and the capture is run again: wasted
    /// work, but nothing lost.
    /// </summary>
    private async Task HandBackAsync(long captureId, CaptureResult result, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _api.ReportResultAsync(captureId, result, cancellationToken);
                return;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                if (!IsWorthRetrying(exception) || attempt == _options.ReportAttempts)
                {
                    _logger.LogError(exception,
                        "[{Reference}] Couldn't hand back capture {CaptureId} after {Attempts} attempt(s); it runs again when its lease ends.",
                        ErrorReference.New(), captureId, attempt);
                    return;
                }

                _logger.LogWarning("Handing back capture {CaptureId} failed (attempt {Attempt} of {Max}: {Message}); retrying.",
                    captureId, attempt, _options.ReportAttempts, exception.Message);

                // Longer each time: 2 s, 4 s, 6 s with the defaults.
                await Task.Delay(TimeSpan.FromSeconds(_options.ReportRetryBaseSeconds * attempt), _time, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Network failures, our own timeout and 5xx answers are usually
    /// momentary. A 4xx (wrong secret, unknown capture, bad shape) would
    /// fail the same way again.
    /// </summary>
    private static bool IsWorthRetrying(Exception exception) => exception switch
    {
        HttpRequestException => true,                                               // couldn't connect
        OperationCanceledException => true,                                         // the client's own timeout
        ApiException { StatusCode: >= HttpStatusCode.InternalServerError } => true, // 5xx: often brief
        _ => false,                                                                 // a 4xx fails the same way again
    };
}
