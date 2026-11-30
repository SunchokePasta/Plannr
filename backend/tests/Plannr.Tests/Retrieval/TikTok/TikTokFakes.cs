using Plannr.Scraping.Retrieval;
using Plannr.Services.DTOs;

namespace Plannr.Tests.Retrieval.TikTok;

/// <summary>A stand-in for TikTok's pages, so these tests decide exactly what each visit "saw".</summary>
internal static class TikTokFakes
{
    public static readonly Uri ShortLink = new("https://vm.tiktok.com/ZMmadeup1/");

    public static readonly Uri VideoUrl = new("https://www.tiktok.com/@made_up_creator/video/7300000000000000001");

    public sealed class Fetcher(Func<Uri, FetchedPage> fetch) : IBrowserPageFetcher
    {
        public List<Uri> Visits { get; } = [];

        public Task<FetchedPage> FetchAsync(Uri url, CancellationToken cancellationToken = default)
        {
            Visits.Add(url);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(fetch(url));
        }

        /// <summary>Follows any link to <paramref name="finalUrl"/> and answers with this HTML.</summary>
        public static Fetcher Returning(string html, Uri? finalUrl = null, FetchMethod method = FetchMethod.Http) =>
            new(url => new FetchedPage(finalUrl ?? url, 200, html, method));
    }
}
