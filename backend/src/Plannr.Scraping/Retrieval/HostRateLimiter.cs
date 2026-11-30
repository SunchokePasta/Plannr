using System.Threading.RateLimiting;
using Plannr.Scraping.Options;

namespace Plannr.Scraping.Retrieval;

/// <summary>
/// A polite pace per website (D10): a token bucket per site, so a few fetches
/// can go at once and then one every few seconds. A fetch that finds its
/// site's bucket empty waits its turn rather than failing; different sites
/// never slow each other down. One for the whole program.
/// </summary>
public sealed class HostRateLimiter(RetrievalOptions options) : IDisposable
{
    // One bucket per site, made the first time that site is fetched.
    private readonly PartitionedRateLimiter<string> _sites = PartitionedRateLimiter.Create<string, string>(
        site => RateLimitPartition.GetTokenBucketLimiter(site, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = options.PerSiteBurst,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromMinutes(1) / options.PerSiteFetchesPerMinute,
            AutoReplenishment = true,

            // Wait, never refuse: the capture just takes a few seconds longer.
            QueueLimit = int.MaxValue,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        }));

    /// <summary>Waits until this link's site may be fetched again.</summary>
    public async Task WaitForTurnAsync(Uri url, CancellationToken cancellationToken)
    {
        using var lease = await _sites.AcquireAsync(SiteOf(url), permitCount: 1, cancellationToken);
    }

    /// <summary>The site a link belongs to: its host, with "www." dropped so both spellings share a bucket.</summary>
    internal static string SiteOf(Uri url) =>
        url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..].ToLowerInvariant() : url.Host.ToLowerInvariant();

    public void Dispose() => _sites.Dispose();
}
