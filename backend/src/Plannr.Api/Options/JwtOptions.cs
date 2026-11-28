using Plannr.Services.Options;

namespace Plannr.Api.Options;

/// <summary>
/// The access and refresh tokens (S4.2). The signing key is a secret: it
/// comes from user-secrets locally and SSM on AWS, never a committed file
/// (D13), and nothing here ever puts it in a message.
/// </summary>
public sealed class JwtOptions : AppOptionsBase
{
    public const string SectionName = "Jwt";

    /// <summary>HS256 needs a key of at least 256 bits.</summary>
    public const int MinimumKeyBytes = 32;

    public string Issuer { get; set; } = "plannr-api";

    public string Audience { get; set; } = "plannr-app";

    /// <summary>Base64 of at least 32 random bytes.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 30;

    public byte[] SigningKeyBytes => Convert.FromBase64String(SigningKey);

    public override void Validate()
    {
        if (string.IsNullOrWhiteSpace(SigningKey))
        {
            throw new InvalidOperationException(
                $"{SectionName}:{nameof(SigningKey)} must be set (dotnet user-secrets locally; see docs/guides/server.md).");
        }

        byte[] key;
        try
        {
            key = SigningKeyBytes;
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(SigningKey)} must be base64.");
        }

        if (key.Length < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"{SectionName}:{nameof(SigningKey)} must be at least {MinimumKeyBytes} bytes; it's {key.Length}.");
        }

        if (string.IsNullOrWhiteSpace(Issuer) || string.IsNullOrWhiteSpace(Audience))
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(Issuer)} and {SectionName}:{nameof(Audience)} must be set.");
        }

        CheckRange(nameof(AccessTokenMinutes), AccessTokenMinutes, 1, 60);
        CheckRange(nameof(RefreshTokenDays), RefreshTokenDays, 1, 365);
    }

    private static void CheckRange(string name, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            throw new InvalidOperationException($"{SectionName}:{name} must be between {min} and {max}, not {value}.");
        }
    }
}
