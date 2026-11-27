using Plannr.Services.APIs;

namespace Plannr.Api.HandOffs;

/// <summary>
/// Sends the worker its wake call in the background. A failed nudge is a
/// warning, not an error: the capture is safe in the database, and the
/// worker's sweep picks it up within a minute.
/// </summary>
public sealed class WorkerNudger(IWorkerWakeApi worker, ILogger<WorkerNudger> logger) : IWorkerNudger
{
    private readonly IWorkerWakeApi _worker = worker;
    private readonly ILogger<WorkerNudger> _logger = logger;

    // Fire and forget: Task.Run moves the whole call off the caller's thread, and nothing awaits it.
    public void Nudge() => _ = Task.Run(SendAsync);

    private async Task SendAsync()
    {
        try
        {
            // The client's own timeout (HandOffs:NudgeTimeoutSeconds) stops this hanging.
            await _worker.WakeAsync();
        }
        catch (Exception exception)
        {
            // Nothing awaits this task, so nothing may escape it.
            _logger.LogWarning("Couldn't nudge the worker ({Message}); its sweep will pick the capture up.",
                exception.Message);
        }
    }
}
