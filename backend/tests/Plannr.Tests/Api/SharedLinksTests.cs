using Plannr.Api.Services;

namespace Plannr.Tests.Api;

/// <summary>C3: finding the link in what a share sheet hands over.</summary>
public sealed class SharedLinksTests
{
    [Theory]
    [InlineData("https://www.eventbrite.co.uk/e/thrift-market-123", "https://www.eventbrite.co.uk/e/thrift-market-123")]
    [InlineData("Check out @venue's video! #london https://vm.tiktok.com/ZGabc123/", "https://vm.tiktok.com/ZGabc123/")]
    [InlineData("Thrift Market (see https://example.test/market)", "https://example.test/market")]
    [InlineData("Going? https://example.test/market. It's free!", "https://example.test/market")]
    [InlineData("First https://example.test/one then https://example.test/two", "https://example.test/one")]
    [InlineData("\"https://example.test/quoted\"", "https://example.test/quoted")]
    [InlineData("HTTPS://EXAMPLE.TEST/LOUD", "https://example.test/LOUD")]
    public void TheFirstLink_IsFound(string sharedText, string expected) =>
        Assert.Equal(new Uri(expected), SharedLinks.FindFirstLink(sharedText));

    [Theory]
    [InlineData("Thrift Market on Saturday")]
    [InlineData("ftp://example.test/file")]
    [InlineData("www.example.test/market")]
    [InlineData("")]
    public void NoHttpLink_FindsNothing(string sharedText) =>
        Assert.Null(SharedLinks.FindFirstLink(sharedText));
}
