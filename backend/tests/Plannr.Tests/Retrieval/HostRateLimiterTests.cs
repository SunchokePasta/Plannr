using Plannr.Scraping.Options;
using Plannr.Scraping.Retrieval;

namespace Plannr.Tests.Retrieval;

/// <summary>C4.1: a polite pace per website, on short real timings.</summary>
public sealed class HostRateLimiterTests : IDisposable
{
    // Three at once, then one a second: slow enough to see, quick enough for a test.
    private readonly HostRateLimiter _limiter = new(new RetrievalOptions { PerSiteBurst = 3, PerSiteFetchesPerMinute = 60 });

    public void Dispose() => _limiter.Dispose();

    private Task TurnAsync(string url, CancellationToken cancellationToken = default) =>
        _limiter.WaitForTurnAsync(new Uri(url), cancellationToken);

    [Fact]
    public async Task ASitesFourthFetch_WaitsItsTurn()
    {
        for (var fetch = 0; fetch < 3; fetch++)
        {
            await TurnAsync("https://events.test/a").WaitAsync(TimeSpan.FromSeconds(1));
        }

        var fourth = TurnAsync("https://events.test/b");

        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.False(fourth.IsCompleted);
        await fourth.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task AnotherSite_NeverWaits()
    {
        for (var fetch = 0; fetch < 3; fetch++)
        {
            await TurnAsync("https://events.test/a");
        }

        await TurnAsync("https://other.test/a").WaitAsync(TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task AWaitingFetch_StopsWhenItsJobIsCancelled()
    {
        for (var fetch = 0; fetch < 3; fetch++)
        {
            await TurnAsync("https://events.test/a");
        }

        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TurnAsync("https://events.test/a", cancel.Token));
    }

    [Theory]
    [InlineData("https://www.eventbrite.co.uk/e/1", "eventbrite.co.uk")]
    [InlineData("https://eventbrite.co.uk/e/2", "eventbrite.co.uk")]
    [InlineData("https://WWW.Eventbrite.CO.UK/e/3", "eventbrite.co.uk")]
    [InlineData("https://tickets.eventbrite.co.uk/e/4", "tickets.eventbrite.co.uk")]
    public void WwwAndBareNames_ShareABucket(string url, string site) =>
        Assert.Equal(site, HostRateLimiter.SiteOf(new Uri(url)));
}
