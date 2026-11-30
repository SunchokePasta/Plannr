using Microsoft.Extensions.Time.Testing;
using Plannr.Scraping.Options;
using Plannr.Scraping.Retrieval;
using Plannr.Services.DTOs;

namespace Plannr.Tests.Retrieval;

/// <summary>C4.2: pages read recently are kept for a while, on a clock the test moves.</summary>
public sealed class PageFetchCacheTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));

    private PageFetchCache Cache(int maxPages = 500) => new(new RetrievalOptions { CacheMinutes = 15, CacheMaxPages = maxPages }, _time);

    private static RetrievedContent Page(string url) => new() { SourceUrl = new Uri(url), SourceType = SourceType.WebPage };

    [Fact]
    public void APageKept_IsThereForFifteenMinutes()
    {
        var cache = Cache();
        var page = Page("https://events.test/market");
        cache.KeepPage(page.SourceUrl!, page);

        _time.Advance(TimeSpan.FromMinutes(14));
        Assert.True(cache.TryGetPage(new Uri("https://events.test/market"), out var kept));
        Assert.Same(page, kept);

        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.False(cache.TryGetPage(new Uri("https://events.test/market"), out _));
    }

    [Fact]
    public void AnotherLink_IsntFound() =>
        Assert.False(Cache().TryGetPage(new Uri("https://events.test/never-read"), out _));

    [Fact]
    public void OverTheLimit_TheOldestGoes()
    {
        var cache = Cache(maxPages: 2);
        foreach (var url in new[] { "https://events.test/1", "https://events.test/2", "https://events.test/3" })
        {
            cache.KeepPage(new Uri(url), Page(url));
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.False(cache.TryGetPage(new Uri("https://events.test/1"), out _));
        Assert.True(cache.TryGetPage(new Uri("https://events.test/2"), out _));
        Assert.True(cache.TryGetPage(new Uri("https://events.test/3"), out _));
    }
}
