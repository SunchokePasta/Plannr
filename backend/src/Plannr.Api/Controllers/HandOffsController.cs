using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Plannr.Api.Options;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Services.HandOffs;

namespace Plannr.Api.Controllers;

/// <summary>
/// The worker's way in (D37, D41): it claims jobs and hands back results
/// here instead of touching the database. Only the worker knows the shared
/// secret, and these endpoints are left out of the public API document.
/// </summary>
[ApiController]
[Route("internal")]
[RequireSharedSecret]
// For the worker, not users: the shared secret is its login.
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class HandOffsController(
    ICaptureRepository captures,
    ICardRepository cards,
    WakeSignal announcements,
    HandOffOptions options) : ControllerBase
{
    private readonly ICaptureRepository _captures = captures;
    private readonly ICardRepository _cards = cards;

    /// <summary>The announcer's doorbell (the API has one WakeSignal; the announcer waits on it).</summary>
    private readonly WakeSignal _announcements = announcements;

    private readonly HandOffOptions _options = options;

    /// <summary>Job hand-off: gives the worker the next capture to run, if there is one.</summary>
    /// <response code="200">A job, now leased to this worker.</response>
    /// <response code="204">Nothing waiting.</response>
    [HttpPost("jobs/claim")]
    public async Task<ActionResult<ClaimedCapture>> ClaimAsync(ClaimRequest request, CancellationToken cancellationToken)
    {
        // The one-step claim is the repository's (H7.1); this passes the settings in and the answer out.
        var capture = await _captures.ClaimNextCaptureAsync(
            request.WorkerId, _options.Lease, _options.MaxAttempts, cancellationToken);

        if (capture is null)
        {
            return NoContent();
        }

        return new ClaimedCapture(capture.Id, capture.Kind, capture.SourceUrl, capture.Attempts);
    }

    /// <summary>A screenshot capture's picture, for the worker that claimed it (R2.3).</summary>
    /// <response code="200">The picture's bytes, with its type.</response>
    /// <response code="404">No picture for a capture that's being processed.</response>
    [HttpGet("captures/{captureId:long}/image")]
    public async Task<IActionResult> GetCaptureImageAsync(long captureId, CancellationToken cancellationToken)
    {
        var image = await _captures.GetProcessingCaptureImageAsync(captureId, cancellationToken);
        return image is null ? NotFound() : File(image.Bytes, image.MediaType);
    }

    /// <summary>
    /// Result hand-off: saves the worker's card (or failure) and wakes the
    /// announcer. Safe to repeat: if the capture already finished, nothing
    /// changes and the answer is still 200, so a worker that didn't hear
    /// the first reply can simply send again.
    /// </summary>
    /// <response code="200">Saved, or already saved.</response>
    /// <response code="400">Not exactly one of a card or a failure.</response>
    /// <response code="404">No such capture.</response>
    [HttpPost("captures/{captureId:long}/result")]
    public async Task<IActionResult> ReportResultAsync(long captureId, CaptureResult result, CancellationToken cancellationToken)
    {
        // Exactly one of a card or a failure.
        if ((result.Card is null) == (result.Failure is null))
        {
            return BadRequest();
        }

        var capture = await _captures.GetCaptureAsync(captureId, cancellationToken);
        if (capture is null)
        {
            return NotFound();
        }

        // Already finished: a repeat from a worker that didn't hear the first answer. Change nothing.
        if (capture.Status is CaptureStatus.Done or CaptureStatus.Failed)
        {
            return Ok();
        }

        if (result.Card is not null)
        {
            await _cards.AddCardFromDraftAsync(captureId, capture.UserId, result.Card, cancellationToken);
            await _captures.MarkCaptureDoneAsync(captureId, cancellationToken);
        }
        else
        {
            await _captures.MarkCaptureFailedAsync(captureId, result.Failure!.UserMessage, result.Failure.ErrorReference, cancellationToken);
        }

        // Tell the user now rather than at the next sweep.
        _announcements.Nudge();
        return Ok();
    }
}
