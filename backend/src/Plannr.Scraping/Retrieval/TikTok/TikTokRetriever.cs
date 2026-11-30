using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Plannr.Scraping.Options;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;
using Plannr.Services.Interfaces;

namespace Plannr.Scraping.Retrieval.TikTok;

/// <summary>
/// TikTok videos and photo posts (R1). Everything comes from the video's own
/// page, which follows a short link to the full address: the caption (what
/// the AI reads), when it was posted, the place the poster tagged, and the
/// cover picture. TikTok's embed service no longer gives the caption (D63).
///
/// The tag goes to the AI as a suggestion, not as event data: on real pages
/// it was the venue twice and only the area once, where the caption named the
/// venue (D63). A page with nothing to read points the user at a screenshot.
///
/// Kind to websites (D10): a TikTok read in the last few minutes comes from
/// <see cref="PageFetchCache"/>, and the page visit waits its turn.
/// </summary>
public sealed class TikTokRetriever(
    TikTokPageScraper pages,
    PageFetchCache cache,
    RetrievalOptions options,
    ILogger<TikTokRetriever> logger) : IContentRetriever
{
    public SourceType Handles => SourceType.TikTok;

    public async Task<RetrievedContent> RetrieveAsync(Uri url, CancellationToken cancellationToken = default)
    {
        if (cache.TryGetPage(url, out var kept))
        {
            logger.LogInformation("Used the copy of {Url} read in the last {Minutes} minutes; TikTok wasn't visited.", url, options.CacheMinutes);
            return kept;
        }

        var stopwatch = Stopwatch.StartNew();

        var page = await pages.ReadAsync(url, cancellationToken);
        var videoUrl = TikTokLinks.WithoutTracking(page.VideoUrl);

        // A short link that couldn't be followed can't be checked; it's unreadable below.
        if (!TikTokLinks.IsShortLink(videoUrl) && !TikTokLinks.IsVideo(videoUrl))
        {
            throw new TikTokPageNotSupportedException($"{videoUrl} isn't a TikTok video or photo post.");
        }

        var data = page.Data;
        if (data?.Caption is null && data?.Place is null)
        {
            throw new TikTokUnreadableException(
                data is null
                    ? $"TikTok's page for {videoUrl} had no video data."
                    : $"TikTok's page for {videoUrl} has no caption and no place.");
        }

        var content = new RetrievedContent
        {
            SourceUrl = videoUrl,
            SourceType = SourceType.TikTok,
            FetchedWith = page.FetchedWith,
            Description = data.Caption,
            PostedAt = data.PostedAt,
            LocationTag = data.Place?.ToHint(),
            ThumbnailUrl = data.Cover
        };

        logger.LogInformation(
            "Retrieved TikTok {Url} via {Method} in {ElapsedMs} ms: caption {HasCaption}, place tagged {HasPlace} ({Kind}), posting time known {HasPostedAt}.",
            videoUrl,
            page.FetchedWith,
            stopwatch.ElapsedMilliseconds,
            data.Caption is not null,
            data.Place is not null,
            data.Place?.Kind ?? "no kind",
            data.PostedAt is not null);

        cache.KeepPage(url, content);
        return content;
    }
}
