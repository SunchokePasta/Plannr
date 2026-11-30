using System.Text.Json;
using Microsoft.Extensions.Logging.Testing;
using Plannr.Scraping.Options;
using Plannr.Scraping.Retrieval;
using Plannr.Scraping.Retrieval.TikTok;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;
using Plannr.Tests.Fixtures;

namespace Plannr.Tests.Retrieval.TikTok;

/// <summary>The real page reader over a stand-in for TikTok's pages.</summary>
public sealed class TikTokRetrieverTests
{
    private static readonly string VenueTag = FixturePages.Read(FixturePages.TikTokVenueTag);
    private static readonly string AreaTag = FixturePages.Read(FixturePages.TikTokAreaTag);

    private const string Shell = """<html><head><title>TikTok - Make Your Day</title></head><body><div id="app"></div></body></html>""";

    private const string Unreadable = "We couldn't read that TikTok. Share a screenshot of it instead.";

    private static TikTokRetriever Retriever(TikTokFakes.Fetcher page)
    {
        var options = new RetrievalOptions();
        return new TikTokRetriever(
            new TikTokPageScraper(page, new HostRateLimiter(options), new FakeLogger<TikTokPageScraper>()),
            new PageFetchCache(options, TimeProvider.System),
            options,
            new FakeLogger<TikTokRetriever>());
    }

    [Fact]
    public async Task ARealTikTokPage_GivesTheCaptionTheTagWhenItWasPostedAndTheCover()
    {
        var page = TikTokFakes.Fetcher.Returning(VenueTag, finalUrl: new Uri(TikTokFakes.VideoUrl + "?_r=1&_t=tracking"));

        var content = await Retriever(page).RetrieveAsync(TikTokFakes.ShortLink);

        Assert.Equal(SourceType.TikTok, content.SourceType);
        Assert.Equal(TikTokFakes.VideoUrl, content.SourceUrl);
        Assert.StartsWith("Is this the best ramen by the river?", content.Description);
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 18, 0, 0, TimeSpan.Zero), content.PostedAt);
        Assert.Equal("Sakura Noodle House, 12 Example Street, London SE1 0XX, UK (Japanese Restaurant)", content.LocationTag);
        Assert.Equal("p16-sign.tiktokcdn.example", content.ThumbnailUrl!.Host);
        Assert.Equal(FetchMethod.Http, content.FetchedWith);
    }

    /// <summary>
    /// The tag is a suggestion, never event data: event data always beats the
    /// AI, and on a real page the tag was only the area while the caption
    /// named the venue (D63).
    /// </summary>
    [Fact]
    public async Task TheTag_GoesToTheAiAsASuggestion_NeverAsEventData()
    {
        var content = await Retriever(TikTokFakes.Fetcher.Returning(AreaTag, finalUrl: TikTokFakes.VideoUrl)).RetrieveAsync(TikTokFakes.ShortLink);

        Assert.Null(content.StructuredData);
        Assert.False(content.HasEventData);
        Assert.Equal("London Riverside, London, United Kingdom (Residential)", content.LocationTag);
        Assert.Contains("Harbour Ramen Bar", content.Description);
    }

    [Fact]
    public async Task ARefusedPage_PointsTheUserAtAScreenshot()
    {
        var page = new TikTokFakes.Fetcher(_ => throw new ContentUnavailableException("GET returned 403 Forbidden."));

        var exception = await Assert.ThrowsAsync<TikTokUnreadableException>(() => Retriever(page).RetrieveAsync(TikTokFakes.VideoUrl));

        Assert.Equal(Unreadable, exception.UserMessage);
    }

    [Fact]
    public async Task APageWithoutItsData_PointsTheUserAtAScreenshot()
    {
        var page = TikTokFakes.Fetcher.Returning(Shell, finalUrl: TikTokFakes.VideoUrl);

        var exception = await Assert.ThrowsAsync<TikTokUnreadableException>(() => Retriever(page).RetrieveAsync(TikTokFakes.ShortLink));

        Assert.Equal(Unreadable, exception.UserMessage);
    }

    [Fact]
    public async Task AShortLinkThatCouldntBeFollowed_IsUnreadable_NotAWrongKindOfLink()
    {
        var page = new TikTokFakes.Fetcher(_ => throw new ContentUnavailableException("Timed out."));

        await Assert.ThrowsAsync<TikTokUnreadableException>(() => Retriever(page).RetrieveAsync(TikTokFakes.ShortLink));
    }

    [Fact]
    public async Task APostWithNoCaptionAndNoTag_IsUnreadable()
    {
        const string empty = """
            <html><body><script id="__UNIVERSAL_DATA_FOR_REHYDRATION__" type="application/json">
            {"__DEFAULT_SCOPE__":{"webapp.video-detail":{"itemInfo":{"itemStruct":{"desc":"","createTime":"1793988000"}}}}}
            </script></body></html>
            """;

        await Assert.ThrowsAsync<TikTokUnreadableException>(() =>
            Retriever(TikTokFakes.Fetcher.Returning(empty, finalUrl: TikTokFakes.VideoUrl)).RetrieveAsync(TikTokFakes.ShortLink));
    }

    [Fact]
    public async Task ATagWithNoCaption_IsStillWorthReading()
    {
        const string tagOnly = """
            <html><body><script id="__UNIVERSAL_DATA_FOR_REHYDRATION__" type="application/json">
            {"__DEFAULT_SCOPE__":{"webapp.video-detail":{"itemInfo":{"itemStruct":{"desc":"","poi":{"name":"Hall","ttTypeNameTiny":"Concert Hall"}}}}}}
            </script></body></html>
            """;

        var content = await Retriever(TikTokFakes.Fetcher.Returning(tagOnly, finalUrl: TikTokFakes.VideoUrl)).RetrieveAsync(TikTokFakes.ShortLink);

        Assert.Null(content.Description);
        Assert.Equal("Hall (Concert Hall)", content.LocationTag);
    }

    [Theory]
    [InlineData("https://www.tiktok.com/@someone")]
    [InlineData("https://www.tiktok.com/tag/london")]
    public async Task AProfileOrHashtagPage_IsRefused_WithItsOwnMessage(string landedOn)
    {
        var page = TikTokFakes.Fetcher.Returning(Shell, finalUrl: new Uri(landedOn));

        var exception = await Assert.ThrowsAsync<TikTokPageNotSupportedException>(() => Retriever(page).RetrieveAsync(TikTokFakes.ShortLink));

        Assert.Equal("Plannr can read TikTok videos, not profiles or other TikTok pages.", exception.UserMessage);
    }

    [Fact]
    public async Task TheSameTikTokSharedAgainSoon_VisitsNothing()
    {
        var page = TikTokFakes.Fetcher.Returning(VenueTag, finalUrl: TikTokFakes.VideoUrl);
        var retriever = Retriever(page);

        var first = await retriever.RetrieveAsync(TikTokFakes.ShortLink);
        var again = await retriever.RetrieveAsync(TikTokFakes.ShortLink);

        Assert.Same(first, again);
        Assert.Single(page.Visits);
    }

    /// <summary>
    /// The spec's legal section: no creator details. The made-up pages name
    /// their creator, with a bio and an email; none of it may reach the AI.
    /// The handle is part of the video's own address, as it is of the link
    /// that was shared, so the address is the one place it appears.
    /// </summary>
    [Theory]
    [InlineData(FixturePages.TikTokVenueTag)]
    [InlineData(FixturePages.TikTokAreaTag)]
    public async Task NoCreatorDetails_ReachTheAi(string fixture)
    {
        var page = TikTokFakes.Fetcher.Returning(FixturePages.Read(fixture), finalUrl: TikTokFakes.VideoUrl);

        var content = await Retriever(page).RetrieveAsync(TikTokFakes.ShortLink);
        var everything = JsonSerializer.Serialize(content with { SourceUrl = null });

        Assert.DoesNotContain("Made Up Creator", everything);
        Assert.DoesNotContain("made_up_creator", everything);
        Assert.DoesNotContain("must never be read", everything);
        Assert.DoesNotContain("example.com", everything);
    }
}
