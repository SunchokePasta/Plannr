namespace Plannr.Data.Repositories;

/// <summary>Making text and links fit their columns, since MySQL refuses anything longer.</summary>
internal static class TextFit
{
    public const string Ellipsis = "…";

    /// <summary>
    /// The text as it is if it fits; otherwise cut at the last word that fits,
    /// with "…" on the end. Never splits an emoji, which is two C# characters.
    /// </summary>
    public static string? CutToFit(string? text, int maxLength)
    {
        if (text is null || text.Length <= maxLength)
        {
            return text;
        }

        // Room for the "…".
        var cut = maxLength - Ellipsis.Length;
        if (char.IsLowSurrogate(text[cut]))
        {
            cut--;
        }

        // Back up to a word break, unless that would lose more than half.
        var space = text.LastIndexOf(' ', cut);
        if (space > maxLength / 2)
        {
            cut = space;
        }

        return text[..cut].TrimEnd() + Ellipsis;
    }

    /// <summary>The link if it fits; otherwise none, since a cut link is a broken one.</summary>
    public static Uri? LinkIfItFits(Uri? link, int maxLength) =>
        link is not null && link.ToString().Length <= maxLength ? link : null;
}
