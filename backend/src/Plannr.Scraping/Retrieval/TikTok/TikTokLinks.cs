using System.Text.RegularExpressions;

namespace Plannr.Scraping.Retrieval.TikTok;

/// <summary>Which TikTok addresses are videos, which are short links to one, and the address without tracking codes.</summary>
public static partial class TikTokLinks
{
    private static readonly string[] ShortLinkHosts = ["vm.tiktok.com", "vt.tiktok.com"];

    /// <summary>vm.tiktok.com/..., vt.tiktok.com/... and tiktok.com/t/...: each redirects to a video.</summary>
    public static bool IsShortLink(Uri url) =>
        ShortLinkHosts.Contains(Host(url), StringComparer.Ordinal)
        || (IsTikTok(url) && url.AbsolutePath.StartsWith("/t/", StringComparison.Ordinal));

    /// <summary>A video or photo post (tiktok.com/@name/video/123, /@name/photo/123, or the old m.tiktok.com/v/123.html).</summary>
    public static bool IsVideo(Uri url) => IsTikTok(url) && VideoPath().IsMatch(url.AbsolutePath);

    /// <summary>The address without its query or fragment: TikTok adds tracking codes such as ?_r=1&amp;_t=....</summary>
    public static Uri WithoutTracking(Uri url) => new UriBuilder(url) { Query = string.Empty, Fragment = string.Empty }.Uri;

    private static string Host(Uri url) => url.IdnHost.TrimEnd('.').ToLowerInvariant();

    private static bool IsTikTok(Uri url)
    {
        var host = Host(url);
        return host == "tiktok.com" || host.EndsWith(".tiktok.com", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^(/@[^/]+/(video|photo)/\d+|/v/\d+\.html)/?$")]
    private static partial Regex VideoPath();
}
