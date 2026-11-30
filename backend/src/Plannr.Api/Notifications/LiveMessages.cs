using Plannr.Services.Diagnostics;

namespace Plannr.Api.Notifications;

/// <summary>
/// Sends a live message after a change has been saved (R5). A message that
/// can't be sent never fails the request: the change is saved, the person who
/// made it gets their answer, and the others see it next time they look. The
/// failure is logged with a reference instead.
/// </summary>
public static class LiveMessages
{
    public static async Task SendSafelyAsync(ILogger logger, string what, Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "[{Reference}] Couldn't send the live message: {What}. The change itself was saved.",
                ErrorReference.New(), what);
        }
    }
}
