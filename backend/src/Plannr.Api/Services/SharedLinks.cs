using System.Text.RegularExpressions;

namespace Plannr.Api.Services;

/// <summary>Finding the link in what a share sheet hands over.</summary>
public static partial class SharedLinks
{
    /// <summary>
    /// The first http(s) link in the text, or null. A link ends at a space, a
    /// quote or a bracket, and loses full stops or commas that end a sentence
    /// ("see https://x.test/event." gives https://x.test/event).
    /// </summary>
    public static Uri? FindFirstLink(string text)
    {
        foreach (Match match in Link().Matches(text))
        {
            var candidate = match.Value.TrimEnd('.', ',', '!', '?', ';', ':');
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var link) && link.Scheme is "http" or "https")
            {
                return link;
            }
        }

        return null;
    }

    [GeneratedRegex(@"https?://[^\s""'<>()\[\]{}]+", RegexOptions.IgnoreCase)]
    private static partial Regex Link();
}
