using Microsoft.Extensions.Logging;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;

namespace Plannr.Scraping.Retrieval.TikTok;

/// <summary>What was read from a TikTok's own page: its full address, and its data if TikTok served it.</summary>
/// <param name="VideoUrl">Where the link led, after a short link was followed; the shared link if the page couldn't be read.</param>
/// <param name="FetchedWith">How the page was read; null when it couldn't be.</param>
public sealed record TikTokPage(Uri VideoUrl, FetchMethod? FetchedWith, TikTokPageData? Data)
{
    public static TikTokPage Unread(Uri sharedUrl) => new(sharedUrl, null, null);
}

/// <summary>
/// The video's own page, for what TikTok's embed service doesn't give: the
/// place the creator tagged, and when the video was posted. A plain download
/// first, as PlannrBot, waiting its site's turn (C4); it also follows a short
/// link to the full address. The hidden browser only if the page came back
/// without its data, which is what a page built by JavaScript looks like.
///
/// A refusal (a 403, say) is never retried in the browser, as with web pages:
/// that would be getting round TikTok's decision. Neither it nor a changed
/// page is an error: the card is made from the caption.
/// </summary>
public sealed class TikTokPageScraper(
    IPageFetcher httpFetcher,
    HostRateLimiter limiter,
    ILogger<TikTokPageScraper> logger,
    IBrowserPageFetcher? browserFetcher = null)
{
    public async Task<TikTokPage> ReadAsync(Uri sharedUrl, CancellationToken cancellationToken = default)
    {
        FetchedPage page;
        try
        {
            await limiter.WaitForTurnAsync(sharedUrl, cancellationToken);
            page = await httpFetcher.FetchAsync(sharedUrl, cancellationToken);
        }
        catch (ContentUnavailableException exception)
        {
            logger.LogInformation("TikTok's page for {Url} couldn't be read ({Reason}); the caption only.", sharedUrl, exception.Message);
            return TikTokPage.Unread(sharedUrl);
        }

        var data = TikTokPageData.Read(page.Html);
        if (data is null && browserFetcher is not null)
        {
            logger.LogInformation("TikTok's page for {Url} came without its data; loading it in the browser.", page.FinalUrl);
            (page, data) = await TryBrowserAsync(page, cancellationToken);
        }

        if (data is null)
        {
            logger.LogInformation("No video data on TikTok's page for {Url}; the caption only.", page.FinalUrl);
            return new TikTokPage(page.FinalUrl, null, null);
        }

        return new TikTokPage(page.FinalUrl, page.Method, data);
    }

    private async Task<(FetchedPage Page, TikTokPageData? Data)> TryBrowserAsync(FetchedPage httpPage, CancellationToken cancellationToken)
    {
        try
        {
            // The browser's visit is a visit too.
            await limiter.WaitForTurnAsync(httpPage.FinalUrl, cancellationToken);
            var browserPage = await browserFetcher!.FetchAsync(httpPage.FinalUrl, cancellationToken);
            var data = TikTokPageData.Read(browserPage.Html);

            return data is null ? (httpPage, null) : (browserPage, data);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var reference = ErrorReference.New();
            logger.LogWarning(exception, "[{Reference}] The browser couldn't load {Url}; the caption only.", reference, httpPage.FinalUrl);
            return (httpPage, null);
        }
    }
}
