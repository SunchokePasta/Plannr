using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AngleSharp.Html.Parser;

namespace Plannr.Scraping.Retrieval.TikTok;

/// <summary>
/// What a TikTok video's page carries in its data block (a script of JSON the
/// page builds itself from): the caption, when it was posted, the place the
/// poster tagged, and the cover picture. Checked against three real pages
/// (30 Nov, R1.2). TikTok changes its pages without notice, so anything that
/// isn't where it's expected is simply missing, never an error.
///
/// The same block names the creator and carries details of the visit; none
/// of it is read (the spec's legal section).
/// </summary>
public sealed record TikTokPageData(string? Caption, DateTimeOffset? PostedAt, TikTokPlace? Place, Uri? Cover)
{
    private const string DataScriptId = "__UNIVERSAL_DATA_FOR_REHYDRATION__";

    /// <summary>The video's data, or null when the page has none (refused, changed, or not built yet).</summary>
    public static TikTokPageData? Read(string html)
    {
        var script = new HtmlParser().ParseDocument(html).GetElementById(DataScriptId)?.TextContent;
        if (string.IsNullOrWhiteSpace(script))
        {
            return null;
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(script);
        }
        catch (JsonException)
        {
            return null;
        }

        var video = Child(Child(Child(Child(root, "__DEFAULT_SCOPE__"), "webapp.video-detail"), "itemInfo"), "itemStruct");
        if (video is not JsonObject)
        {
            return null;
        }

        return new TikTokPageData(
            Text(Child(video, "desc")),
            ReadPostedAt(Child(video, "createTime")),
            ReadPlace(Child(video, "poi")),
            ReadCover(Child(video, "video")));
    }

    /// <summary>
    /// The tagged place: it needs a name. Its kind is TikTok's most specific
    /// word for it ("Japanese Restaurant"), else its category.
    /// </summary>
    private static TikTokPlace? ReadPlace(JsonNode? poi) =>
        Text(Child(poi, "name")) is { } name
            ? new TikTokPlace(
                name,
                Text(Child(poi, "address")),
                Text(Child(poi, "city")),
                Text(Child(poi, "ttTypeNameTiny")) ?? Text(Child(poi, "category")))
            : null;

    /// <summary>A Unix time in seconds, written as a number or as text (TikTok writes text).</summary>
    private static DateTimeOffset? ReadPostedAt(JsonNode? node)
    {
        var text = node is JsonValue value && value.TryGetValue<long>(out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : Text(node);

        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
    }

    /// <summary>The cover picture's link (it expires, usually within days). Only https links are kept.</summary>
    private static Uri? ReadCover(JsonNode? video) =>
        (Text(Child(video, "cover")) ?? Text(Child(video, "originCover"))) is { } link
        && Uri.TryCreate(link, UriKind.Absolute, out var cover)
        && cover.Scheme == Uri.UriSchemeHttps
            ? cover
            : null;

    /// <summary>A property of an object; null for anything else, where JsonNode's own indexer would throw.</summary>
    private static JsonNode? Child(JsonNode? node, string name) =>
        node is JsonObject obj && obj.TryGetPropertyValue(name, out var child) ? child : null;

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;
}
