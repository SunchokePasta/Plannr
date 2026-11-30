using Plannr.Services.Options;

namespace Plannr.Api.Options;

/// <summary>
/// The share allowance (C3): each user has a bucket of
/// <see cref="ShareAllowance"/> shares, refilled by one every
/// <see cref="ShareRefillSeconds"/>. A person sharing 30 favourites in one go
/// never notices; a script hammering the endpoint is held to a trickle.
/// Settings, so the trial can change them without a code change.
/// </summary>
public sealed class CaptureOptions : AppOptionsBase
{
    public const string SectionName = "Captures";

    public int ShareAllowance { get; set; } = 50;

    public int ShareRefillSeconds { get; set; } = 10;

    public override void Validate()
    {
        CheckRange(nameof(ShareAllowance), ShareAllowance, 1, 1000);
        CheckRange(nameof(ShareRefillSeconds), ShareRefillSeconds, 1, 3600);
    }

    private static void CheckRange(string name, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            throw new InvalidOperationException($"{SectionName}:{name} must be between {min} and {max}, not {value}.");
        }
    }
}
