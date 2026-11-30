using Plannr.Scraping.Retrieval.TikTok;
using Plannr.Tests.Fixtures;

namespace Plannr.Tests.Retrieval.TikTok;

/// <summary>The made-up pages copy the shape of three real TikTok pages, checked on 30 Nov (R1.2).</summary>
public sealed class TikTokPageDataTests
{
    private static string PageWith(string data) =>
        $"""<html><body><script id="__UNIVERSAL_DATA_FOR_REHYDRATION__" type="application/json">{data}</script></body></html>""";

    [Fact]
    public void AVideoWithAVenueTag_GivesTheCaptionThePostingTimeThePlaceAndTheCover()
    {
        var data = TikTokPageData.Read(FixturePages.Read(FixturePages.TikTokVenueTag));

        Assert.NotNull(data);
        Assert.StartsWith("Is this the best ramen by the river?", data.Caption);
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 18, 0, 0, TimeSpan.Zero), data.PostedAt);
        Assert.Equal(new TikTokPlace("Sakura Noodle House", "12 Example Street, London SE1 0XX, UK", "Lambeth", "Japanese Restaurant"), data.Place);
        Assert.Equal("p16-sign.tiktokcdn.example", data.Cover!.Host);
    }

    [Fact]
    public void AVideoWithAnAreaTag_KeepsWhatTheTagIs()
    {
        var data = TikTokPageData.Read(FixturePages.Read(FixturePages.TikTokAreaTag));

        Assert.Equal("London Riverside", data!.Place!.Name);
        Assert.Equal("Residential", data.Place.Kind);
        Assert.Contains("Harbour Ramen Bar", data.Caption);
    }

    [Fact]
    public void AVideoWithoutATag_HasNoPlace()
    {
        var data = TikTokPageData.Read(PageWith("""
            {"__DEFAULT_SCOPE__":{"webapp.video-detail":{"itemInfo":{"itemStruct":{"desc":"Sunday roast","createTime":1793988000}}}}}
            """));

        Assert.NotNull(data);
        Assert.Equal("Sunday roast", data.Caption);
        Assert.NotNull(data.PostedAt);
        Assert.Null(data.Place);
        Assert.Null(data.Cover);
    }

    [Fact]
    public void ATagWithoutAKind_UsesItsCategory_AndOneWithoutANameIsNoPlace()
    {
        var withCategory = TikTokPageData.Read(PageWith("""
            {"__DEFAULT_SCOPE__":{"webapp.video-detail":{"itemInfo":{"itemStruct":{"desc":"x","poi":{"name":"Hall","category":"Entertainment"}}}}}}
            """));
        var withoutName = TikTokPageData.Read(PageWith("""
            {"__DEFAULT_SCOPE__":{"webapp.video-detail":{"itemInfo":{"itemStruct":{"desc":"x","poi":{"city":"London"}}}}}}
            """));

        Assert.Equal("Entertainment", withCategory!.Place!.Kind);
        Assert.Null(withoutName!.Place);
    }

    [Theory]
    [InlineData("<html><head><title>TikTok - Make Your Day</title></head><body><div id=\"app\"></div></body></html>")]
    [InlineData("<html><body><script id=\"__UNIVERSAL_DATA_FOR_REHYDRATION__\">{ not json</script></body></html>")]
    public void APageWithoutReadableData_GivesNothing(string html) => Assert.Null(TikTokPageData.Read(html));

    [Theory]
    [InlineData("""[1, 2, 3]""")]
    [InlineData("""{"__DEFAULT_SCOPE__":"moved"}""")]
    [InlineData("""{"__DEFAULT_SCOPE__":{"webapp.video-detail":{"itemInfo":{"itemStruct":["changed"]}}}}""")]
    public void DataInAShapeTikTokChangedTo_GivesNothing_NeverAnError(string data) =>
        Assert.Null(TikTokPageData.Read(PageWith(data)));

    [Fact]
    public void ACoverThatIsntAnHttpsLink_IsLeftOut()
    {
        var data = TikTokPageData.Read(PageWith("""
            {"__DEFAULT_SCOPE__":{"webapp.video-detail":{"itemInfo":{"itemStruct":{"desc":"x","video":{"cover":"javascript:alert(1)"}}}}}}
            """));

        Assert.Null(data!.Cover);
    }

    [Theory]
    [InlineData("OKAN", "County Hall, Belvedere Rd, London SE1 7PB, UK", "Lambeth", "Japanese Restaurant",
        "OKAN, County Hall, Belvedere Rd, London SE1 7PB, UK (Japanese Restaurant)")]
    [InlineData("London Riverside", null, "London Borough of Elsewhere", "Residential",
        "London Riverside, London Borough of Elsewhere (Residential)")]
    [InlineData("Hall", null, null, null, "Hall")]
    public void TheTag_IsOneLineForTheAi_WithWhatItIs(string name, string? address, string? city, string? kind, string expected) =>
        Assert.Equal(expected, new TikTokPlace(name, address, city, kind).ToHint());
}
