namespace Plannr.Scraping.Retrieval.TikTok;

/// <summary>
/// The place a poster tagged on a TikTok, with TikTok's own word for what it
/// is ("Japanese Restaurant", "Residential"). A tag can be the venue or only
/// the area round it, so it's a suggestion for the AI, never event data that
/// overrides it (D63).
/// </summary>
public sealed record TikTokPlace(string Name, string? Address, string? City, string? Kind)
{
    /// <summary>
    /// The tag as one line for the AI: "OKAN, County Hall, Belvedere Rd, London
    /// SE1 7PB, UK (Japanese Restaurant)". The town only when there's no
    /// address, since TikTok's town can be the wrong borough.
    /// </summary>
    public string ToHint()
    {
        var where = Address ?? City;
        var line = where is null || where.Equals(Name, StringComparison.OrdinalIgnoreCase) ? Name : $"{Name}, {where}";
        return Kind is null ? line : $"{line} ({Kind})";
    }
}
