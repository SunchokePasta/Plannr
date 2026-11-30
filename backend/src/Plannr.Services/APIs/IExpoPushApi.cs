using Plannr.Services.DTOs;
using Refit;

namespace Plannr.Services.APIs;

/// <summary>
/// Expo's push service (R6.2), which passes notifications to Google's
/// Firebase, which delivers them to Android phones. The base address, any
/// access token and the timeout are set in AddPlannrExpoPush; tests use a
/// stand-in (D40), so no test ever reaches Expo.
/// </summary>
public interface IExpoPushApi
{
    /// <summary>Up to 100 messages; one ticket back for each, in the same order.</summary>
    [Post("/--/api/v2/push/send")]
    Task<ExpoPushResponse> SendPushNotificationsAsync(
        [Body] IReadOnlyList<ExpoPushMessage> messages,
        CancellationToken cancellationToken = default);
}
