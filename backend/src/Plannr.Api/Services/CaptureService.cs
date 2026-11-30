using System.Security.Cryptography;
using Plannr.Api.HandOffs;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;
using Plannr.Services.Extraction;
using Plannr.Services.Interfaces;

namespace Plannr.Api.Services;

/// <summary>
/// The start of the job hand-off (D37): what POST /captures does with a
/// shared link or screenshot. It only ever takes milliseconds: the slow part (the website,
/// Groq) is the worker's.
/// </summary>
public sealed class CaptureService(ILinkClassifier classifier, ICaptureRepository captures, IWorkerNudger worker)
{
    // What dependency injection handed the constructor, kept for the methods below.
    private readonly ILinkClassifier _classifier = classifier;
    private readonly ICaptureRepository _captures = captures;
    private readonly IWorkerNudger _worker = worker;

    /// <summary>
    /// Refuses a link Plannr can't read at once, saves the rest as Waiting,
    /// and nudges the worker. The same link shared again while the first is
    /// still waiting or processing (a lost answer the app resends, a double
    /// tap) gets that capture back rather than a second one.
    /// </summary>
    /// <exception cref="Plannr.Services.Exceptions.UnsupportedLinkException">
    /// Not a link Plannr can read; the middleware answers 400 with its UserMessage. Nothing is saved.
    /// </exception>
    public async Task<Capture> AcceptLinkAsync(string userId, Uri link, CancellationToken cancellationToken = default)
    {
        // Throws for a link Plannr can't read, before anything is saved. The worker classifies again.
        _ = _classifier.Classify(link);
        if (link.ToString().Length > Capture.SourceUrlMaxLength)
        {
            throw new LinkTooLongException($"A {link.ToString().Length}-character link.");
        }

        var already = await _captures.GetUserUnfinishedCaptureForLinkAsync(userId, link, cancellationToken);
        if (already is not null)
        {
            return already;
        }

        var capture = await _captures.AddCaptureAsync(userId, link, cancellationToken);

        // Only after the save, so a woken worker finds the row.
        _worker.Nudge();
        return capture;
    }

    /// <summary>
    /// A screenshot (R2.1): checked, saved with its picture as Waiting, and
    /// the worker nudged. The same picture sent again while the first is
    /// still waiting or processing (a double tap, a resend) gets that capture
    /// back, found by the picture's fingerprint.
    /// </summary>
    /// <exception cref="UnsupportedImageException">
    /// Empty, over 10 MB, or not a PNG, JPEG or WebP by its actual bytes; the
    /// middleware answers 400 with its UserMessage. Nothing is saved.
    /// </exception>
    public async Task<Capture> AcceptImageAsync(string userId, IFormFile upload, CancellationToken cancellationToken = default)
    {
        if (upload.Length > CaptureImage.MaxBytes)
        {
            throw UnsupportedImageException.TooLarge((int)Math.Min(upload.Length, int.MaxValue), CaptureImage.MaxBytes);
        }

        using var memory = new MemoryStream((int)upload.Length);
        await upload.CopyToAsync(memory, cancellationToken);
        var bytes = memory.ToArray();

        // Trust the bytes, not the label the phone gave them.
        var mediaType = ImageSignature.Detect(bytes)
            ?? throw UnsupportedImageException.NotAnImage(upload.ContentType ?? "(none)", bytes.Length);

        var fingerprint = SHA256.HashData(bytes);
        var already = await _captures.GetUserUnfinishedCaptureForImageAsync(userId, fingerprint, cancellationToken);
        if (already is not null)
        {
            return already;
        }

        var capture = await _captures.AddImageCaptureAsync(userId, bytes, mediaType, fingerprint, cancellationToken);

        // Only after the save, so a woken worker finds the row.
        _worker.Nudge();
        return capture;
    }
}
