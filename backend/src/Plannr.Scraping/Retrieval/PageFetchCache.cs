using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Plannr.Scraping.Options;
using Plannr.Services.DTOs;

namespace Plannr.Scraping.Retrieval;

/// <summary>
/// Pages read in the last few minutes (D10), so the same link shared again by
/// anyone is served from memory: no visit to the site, no wait for its turn.
/// Only successes are kept, so a page that failed is tried properly next time.
/// In the program's memory: one for the whole program, empty after a restart.
/// </summary>
public sealed class PageFetchCache(RetrievalOptions options, TimeProvider time)
{
    // Several jobs read and write it at the same moment, hence the concurrent dictionary.
    private readonly ConcurrentDictionary<string, (DateTimeOffset KeptAt, RetrievedContent Content)> _pages = new();

    /// <summary>The page read from this link within the last <see cref="RetrievalOptions.CacheMinutes"/>, if there is one.</summary>
    public bool TryGetPage(Uri url, [NotNullWhen(true)] out RetrievedContent? content)
    {
        content = null;
        if (!_pages.TryGetValue(url.AbsoluteUri, out var kept))
        {
            return false;
        }

        if (time.GetUtcNow() - kept.KeptAt >= TimeSpan.FromMinutes(options.CacheMinutes))
        {
            _pages.TryRemove(url.AbsoluteUri, out _);
            return false;
        }

        content = kept.Content;
        return true;
    }

    /// <summary>Keeps a page that was read successfully; over the limit, the oldest goes.</summary>
    public void KeepPage(Uri url, RetrievedContent content)
    {
        _pages[url.AbsoluteUri] = (time.GetUtcNow(), content);

        while (_pages.Count > options.CacheMaxPages)
        {
            var oldest = _pages.MinBy(page => page.Value.KeptAt).Key;
            _pages.TryRemove(oldest, out _);
        }
    }
}
