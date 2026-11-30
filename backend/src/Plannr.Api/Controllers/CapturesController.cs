using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Plannr.Api.Accounts;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Services;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;

namespace Plannr.Api.Controllers;

/// <summary>
/// The front door (§3 ①-③): what you share becomes a capture, which the
/// worker turns into a card. Your captures only; someone else's answers 404,
/// as a missing one does. Sharing a screenshot (POST /captures/image) joins in M6.
/// </summary>
[ApiController]
[Route("api/v1/captures")]
public sealed class CapturesController(CaptureService captureService, ICaptureRepository captures) : ControllerBase
{
    private readonly CaptureService _captureService = captureService;
    private readonly ICaptureRepository _captures = captures;

    /// <summary>
    /// Saves the first link in what was shared and answers at once (202): the
    /// card comes later, announced over the live connection. The same link
    /// shared again while it's still waiting or processing gets the same capture.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(Allowances.SharePolicyName)]
    [ProducesResponseType<CaptureResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<AcceptedResult> ShareAsync(ShareRequest request, CancellationToken cancellationToken)
    {
        var link = SharedLinks.FindFirstLink(request.SharedText)
            ?? throw new NoLinkSharedException("No http(s) link in the shared text.");
        var capture = await _captureService.AcceptLinkAsync(User.GetUserId(), link, cancellationToken);
        return Accepted($"/api/v1/captures/{capture.Id}", CaptureResponse.From(capture));
    }

    /// <summary>
    /// A screenshot instead of a link (R2.1), uploaded as the form field
    /// "image": a PNG, JPEG or WebP of 10 MB at most, judged by its bytes.
    /// Answers at once (202) like a shared link; the same picture sent again
    /// while it's still waiting or processing gets the same capture.
    /// </summary>
    [HttpPost("image")]
    [EnableRateLimiting(Allowances.SharePolicyName)]
    [Consumes("multipart/form-data")]
    // The picture plus room for the upload's own wrapping; anything bigger is refused before it's read.
    [RequestSizeLimit(CaptureImage.MaxBytes + 100_000)]
    [ProducesResponseType<CaptureResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<AcceptedResult> ShareImageAsync(IFormFile image, CancellationToken cancellationToken)
    {
        var capture = await _captureService.AcceptImageAsync(User.GetUserId(), image, cancellationToken);
        return Accepted($"/api/v1/captures/{capture.Id}", CaptureResponse.From(capture));
    }

    /// <summary>Your captures still waiting, processing or failed, newest first: the wishlist's placeholders.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CaptureResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<CaptureResponse>> GetCapturesAsync(CancellationToken cancellationToken) =>
        (await _captures.GetUserOpenCapturesAsync(User.GetUserId(), cancellationToken)).Select(CaptureResponse.From).ToList();

    [HttpGet("{captureId:long}")]
    [ProducesResponseType<CaptureResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<CaptureResponse> GetCaptureAsync(long captureId, CancellationToken cancellationToken) =>
        CaptureResponse.From(await _captures.GetUserCaptureAsync(captureId, User.GetUserId(), cancellationToken)
            ?? throw new EntityNotFoundException("capture", $"capture {captureId} for user {User.GetUserId()}"));

    /// <summary>
    /// Removes a placeholder: cancels a waiting capture, dismisses a failed one.
    /// Safe to repeat. One that made a card is left alone (delete the card instead).
    /// </summary>
    [HttpDelete("{captureId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveCaptureAsync(long captureId, CancellationToken cancellationToken)
    {
        await _captures.DeleteUserUnfinishedCaptureAsync(captureId, User.GetUserId(), cancellationToken);
        return NoContent();
    }
}
