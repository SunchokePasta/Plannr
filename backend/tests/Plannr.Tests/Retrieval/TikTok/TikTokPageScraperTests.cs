using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Plannr.Scraping.Options;
using Plannr.Scraping.Retrieval;
using Plannr.Scraping.Retrieval.TikTok;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;
using Plannr.Tests.Diagnostics;
using Plannr.Tests.Fixtures;

namespace Plannr.Tests.Retrieval.TikTok;

[Collection(ErrorReferenceCollection.Name)]
public sealed class TikTokPageScraperTests : IDisposable
{
    /// <summary>What a page built by JavaScript looks like before its scripts run.</summary>
    private const string Shell = """<html><body><div id="app"></div><script src="/app.js"></script></body></html>""";

    private static readonly string WithPlace = FixturePages.Read(FixturePages.TikTokVenueTag);

    private readonly FakeLogger<TikTokPageScraper> _logger = new();

    public TikTokPageScraperTests() => ErrorReference.Configure(ErrorReference.WorkerProgram, ErrorReference.MainLog);

    public void Dispose() => ErrorReference.Reset();

    private TikTokPageScraper Scraper(IPageFetcher http, IBrowserPageFetcher? browser = null) =>
        new(http, new HostRateLimiter(new RetrievalOptions()), _logger, browser);

    [Fact]
    public async Task AShortLink_IsFollowedToTheVideo_AndItsDataRead()
    {
        var http = TikTokFakes.Fetcher.Returning(WithPlace, finalUrl: TikTokFakes.VideoUrl);

        var page = await Scraper(http).ReadAsync(TikTokFakes.ShortLink);

        Assert.Equal(TikTokFakes.VideoUrl, page.VideoUrl);
        Assert.Equal(FetchMethod.Http, page.FetchedWith);
        Assert.Equal("Sakura Noodle House", page.Data!.Place!.Name);
        Assert.Equal([TikTokFakes.ShortLink], http.Visits);
    }

    [Fact]
    public async Task ARefusedPage_IsntAnError_AndKeepsTheSharedLink()
    {
        var http = new TikTokFakes.Fetcher(_ => throw new ContentUnavailableException("GET returned 403 Forbidden."));
        var browser = TikTokFakes.Fetcher.Returning(WithPlace, method: FetchMethod.Browser);

        var page = await Scraper(http, browser).ReadAsync(TikTokFakes.ShortLink);

        Assert.Equal(TikTokPage.Unread(TikTokFakes.ShortLink), page);
        Assert.Empty(browser.Visits);
    }

    [Fact]
    public async Task APageWithoutItsData_IsLoadedInTheBrowser()
    {
        var http = TikTokFakes.Fetcher.Returning(Shell, finalUrl: TikTokFakes.VideoUrl);
        var browser = TikTokFakes.Fetcher.Returning(WithPlace, method: FetchMethod.Browser);

        var page = await Scraper(http, browser).ReadAsync(TikTokFakes.ShortLink);

        Assert.Equal(FetchMethod.Browser, page.FetchedWith);
        Assert.NotNull(page.Data!.Place);
        Assert.Equal([TikTokFakes.VideoUrl], browser.Visits);
    }

    [Fact]
    public async Task NoDataEvenInTheBrowser_MeansTheCaptionOnly()
    {
        var http = TikTokFakes.Fetcher.Returning(Shell, finalUrl: TikTokFakes.VideoUrl);
        var browser = TikTokFakes.Fetcher.Returning(Shell, method: FetchMethod.Browser);

        var page = await Scraper(http, browser).ReadAsync(TikTokFakes.ShortLink);

        Assert.Equal(new TikTokPage(TikTokFakes.VideoUrl, null, null), page);
    }

    [Fact]
    public async Task TheBrowserFailing_IsLoggedWithAReference_AndTheCaptionUsed()
    {
        var http = TikTokFakes.Fetcher.Returning(Shell, finalUrl: TikTokFakes.VideoUrl);
        var browser = new TikTokFakes.Fetcher(_ => throw new InvalidOperationException("Chromium crashed."));

        var page = await Scraper(http, browser).ReadAsync(TikTokFakes.ShortLink);

        Assert.Null(page.Data);
        var warning = Assert.Single(_logger.Collector.GetSnapshot(), r => r.Level == LogLevel.Warning);
        Assert.Matches(@"^\[[0-9a-f]{8}:02:01\] The browser couldn't load", warning.Message);
    }

    [Fact]
    public async Task WithoutABrowser_APageWithoutData_IsTheCaptionOnly()
    {
        var http = TikTokFakes.Fetcher.Returning(Shell, finalUrl: TikTokFakes.VideoUrl);

        var page = await Scraper(http).ReadAsync(TikTokFakes.VideoUrl);

        Assert.Null(page.Data);
        Assert.Equal(TikTokFakes.VideoUrl, page.VideoUrl);
    }
}
