using Plannr.Services.Options;

namespace Plannr.Data.Options;

/// <summary>
/// Groups (R3): how many people a group holds, and the join allowance, a
/// bucket of <see cref="JoinAllowance"/> invite-code tries per user refilled
/// by one every <see cref="JoinRefillSeconds"/>. Someone mistyping a code a
/// few times never notices; trying codes by the thousand takes years.
/// Settings, so the trial can change them without a code change.
/// </summary>
public sealed class GroupOptions : AppOptionsBase
{
    public const string SectionName = "Groups";

    public int MaxMembers { get; set; } = 50;

    public int JoinAllowance { get; set; } = 10;

    public int JoinRefillSeconds { get; set; } = 60;

    public override void Validate()
    {
        CheckRange(nameof(MaxMembers), MaxMembers, 2, 500);
        CheckRange(nameof(JoinAllowance), JoinAllowance, 1, 1000);
        CheckRange(nameof(JoinRefillSeconds), JoinRefillSeconds, 1, 3600);
    }

    private static void CheckRange(string name, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            throw new InvalidOperationException($"{SectionName}:{name} must be between {min} and {max}, not {value}.");
        }
    }
}
