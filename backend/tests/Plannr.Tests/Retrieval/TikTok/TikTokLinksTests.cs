using Plannr.Scraping.Retrieval.TikTok;

namespace Plannr.Tests.Retrieval.TikTok;

public sealed class TikTokLinksTests
{
    [Theory]
    [InlineData("https://www.tiktok.com/@someone/video/7300000000000000001")]
    [InlineData("https://www.tiktok.com/@someone/video/7300000000000000001/")]
    [InlineData("https://tiktok.com/@some.one_2/photo/7300000000000000002")]
    [InlineData("https://m.tiktok.com/v/7300000000000000003.html")]
    public void VideosAndPhotoPosts_AreVideos(string url) => Assert.True(TikTokLinks.IsVideo(new Uri(url)));

    [Theory]
    [InlineData("https://www.tiktok.com/@someone")]
    [InlineData("https://www.tiktok.com/@someone/live")]
    [InlineData("https://www.tiktok.com/tag/london")]
    [InlineData("https://www.tiktok.com/@someone/video/not-a-number")]
    [InlineData("https://www.tiktok.com.example.net/@someone/video/7300000000000000001")]
    public void ProfilesHashtagsAndLookAlikes_AreNot(string url) => Assert.False(TikTokLinks.IsVideo(new Uri(url)));

    [Theory]
    [InlineData("https://vm.tiktok.com/ZMmadeup1/", true)]
    [InlineData("https://vt.tiktok.com/ZSmadeup2/", true)]
    [InlineData("https://www.tiktok.com/t/ZTmadeup3/", true)]
    [InlineData("https://www.tiktok.com/@someone/video/7300000000000000001", false)]
    [InlineData("https://example.com/t/ZTmadeup3/", false)]
    public void ShortLinks_AreRecognised(string url, bool isShort) => Assert.Equal(isShort, TikTokLinks.IsShortLink(new Uri(url)));

    [Fact]
    public void TrackingCodes_AreDropped()
    {
        var clean = TikTokLinks.WithoutTracking(new Uri("https://www.tiktok.com/@someone/video/7300000000000000001?_r=1&_t=ZN-abc#top"));

        Assert.Equal("https://www.tiktok.com/@someone/video/7300000000000000001", clean.ToString());
    }
}
