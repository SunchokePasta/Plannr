namespace Plannr.Data.Repositories;

/// <summary>Phones' push addresses (R6.1).</summary>
public interface IDeviceTokenRepository
{
    /// <summary>
    /// Registers a phone's token for the user: new, refreshed, or moved from
    /// whoever registered it before. Then, if the user has more phones than
    /// allowed, the ones registered longest ago are dropped.
    /// </summary>
    Task SaveDeviceTokenAsync(string userId, string token, CancellationToken cancellationToken = default);

    /// <summary>Removes one of the user's tokens (logging out on that phone). Safe to repeat.</summary>
    Task DeleteUserDeviceTokenAsync(string userId, string token, CancellationToken cancellationToken = default);

    /// <summary>Every token of every user listed, as (user, token).</summary>
    Task<IReadOnlyList<(string UserId, string Token)>> GetUsersDeviceTokensAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default);

    /// <summary>Removes tokens Expo says no longer reach a phone (DeviceNotRegistered).</summary>
    Task DeleteDeviceTokensAsync(IReadOnlyCollection<string> tokens, CancellationToken cancellationToken = default);
}
