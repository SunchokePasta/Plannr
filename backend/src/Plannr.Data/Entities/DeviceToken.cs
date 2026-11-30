namespace Plannr.Data.Entities;

/// <summary>
/// One phone's Expo push address (R6.1), registered by the app after login
/// and removed on logout. A token belongs to whoever registered it last:
/// it's unique, so when someone else logs in on that phone it moves to them.
/// </summary>
public sealed class DeviceToken
{
    /// <summary>The longest token accepted: the column's limit, and registering's check.</summary>
    public const int TokenMaxLength = 200;

    public long Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    /// <summary>As Expo gives it to the app, e.g. "ExponentPushToken[xxxxxxxxxxxxxxxxxxxxxx]".</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>The last time the app registered it; the oldest goes when a user has too many phones.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
