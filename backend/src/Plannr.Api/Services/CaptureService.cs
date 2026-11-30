using Plannr.Api.HandOffs;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;
using Plannr.Services.Interfaces;

namespace Plannr.Api.Services;

/// <summary>
/// The start of the job hand-off (D37): what POST /captures does with a
/// shared link. It only ever takes milliseconds: the slow part (the website,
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
}
