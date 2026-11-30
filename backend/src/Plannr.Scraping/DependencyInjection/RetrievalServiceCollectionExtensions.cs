using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plannr.Scraping.Options;
using Plannr.Scraping.Retrieval;
using Plannr.Scraping.Retrieval.TikTok;
using Plannr.Services.Interfaces;

namespace Plannr.Scraping.DependencyInjection;

public static class RetrievalServiceCollectionExtensions
{
    /// <summary>
    /// Everything that turns a shared link into RetrievedContent. Called by
    /// each program that runs the pipeline (Eval now, the Worker later) with
    /// options it has already bound through GetValidated.
    /// </summary>
    public static IServiceCollection AddPlannrRetrieval(this IServiceCollection services, RetrievalOptions options)
    {
        services.AddSingleton(options);
        services.AddSingleton<HtmlContentParser>();

        // DNS behind an interface (D40), and the guard that uses it.
        services.AddSingleton<IHostResolver, DnsHostResolver>();
        services.AddSingleton<PublicAddressGuard>();

        // Kind to websites (D10): one pace per site and one cache, for the whole program.
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<HostRateLimiter>();
        services.AddSingleton<PageFetchCache>();

        services
            .AddHttpClient<IPageFetcher, HttpPageFetcher>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
            })
            .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
            {
                ConnectCallback = provider.GetRequiredService<PublicAddressGuard>().ConnectAsync,

                // A proxy would make the guard check the proxy's address
                // instead of the site's. Plannr never needs one.
                UseProxy = false,

                AllowAutoRedirect = true,
                MaxAutomaticRedirections = options.MaxRedirects,
                AutomaticDecompression = DecompressionMethods.All,

                // Re-resolve DNS now and then on long-lived pooled connections.
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            });

        // One shared browser for the whole process (it's the expensive part);
        // the container disposes it, closing Chromium, on shutdown.
        if (options.BrowserFallbackEnabled)
        {
            services.AddSingleton<IBrowserPageFetcher, PlaywrightPageFetcher>();
        }

        services.AddTransient<IContentRetriever, WebPageRetriever>();

        // TikTok (R1): everything comes from the video's own page, read
        // through the guarded fetcher above (TikTok's embed service no longer
        // gives the caption, D63).
        services.AddTransient<TikTokPageScraper>();
        services.AddTransient<IContentRetriever, TikTokRetriever>();

        return services;
    }
}
