namespace Plannr.Services.Options;

/// <summary>
/// Expo's push service (R6.2), bound from the "Expo" section. Expo needs no
/// login by default; <see cref="AccessToken"/> is for when its "enhanced
/// security" is turned on in Expo's dashboard (planned for the AWS deploy).
/// Like every secret it lives in user-secrets, never a committed file.
/// </summary>
public sealed class ExpoOptions : AppOptionsBase
{
    public const string SectionName = "Expo";

    public string BaseUrl { get; set; } = "https://exp.host";

    /// <summary>Empty: no Authorization header is sent.</summary>
    public string AccessToken { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>Tries for one batch when Expo is busy (429), failing (5xx) or unreachable; Expo's docs say to back off and retry these.</summary>
    public int MaxAttempts { get; set; } = 3;

    public override void Validate()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(BaseUrl)} must be an https address, not '{BaseUrl}'.");
        }

        if (TimeoutSeconds is < 1 or > 120)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(TimeoutSeconds)} must be between 1 and 120, not {TimeoutSeconds}.");
        }

        if (MaxAttempts is < 1 or > 10)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(MaxAttempts)} must be between 1 and 10, not {MaxAttempts}.");
        }
    }
}
