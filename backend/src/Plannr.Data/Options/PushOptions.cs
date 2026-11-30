using Plannr.Services.Options;

namespace Plannr.Data.Options;

/// <summary>
/// Push notifications (R6): how many phones one account keeps a push address
/// for. Registering one more drops the one registered longest ago, so a stream
/// of reinstalls can't pile them up. A setting, like the others.
/// </summary>
public sealed class PushOptions : AppOptionsBase
{
    public const string SectionName = "Push";

    public int MaxDevicesPerUser { get; set; } = 10;

    public override void Validate()
    {
        if (MaxDevicesPerUser is < 1 or > 50)
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(MaxDevicesPerUser)} must be between 1 and 50, not {MaxDevicesPerUser}.");
        }
    }
}
