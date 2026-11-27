using System.Threading.Channels;

namespace Plannr.Services.HandOffs;

/// <summary>
/// The "nudge" half of nudge and sweep (D37): wakes a loop that's waiting for
/// work. The worker's job loop waits on one (nudged by the API's wake call and
/// by its own jobs as they finish); the API's result announcer waits on another
/// (nudged by the result endpoint).
///
/// Nudges that arrive before the loop wakes count as one, since the loop
/// handles everything waiting each time it wakes. Without a nudge, a wait
/// still ends after the sweep interval, so a lost nudge only delays work.
/// </summary>
public sealed class WakeSignal(TimeProvider time)
{
    /// <summary>The clock the sweep interval is measured on (a fake one in tests).</summary>
    private readonly TimeProvider _time = time;

    // Holds at most one pending nudge; nudging while one is pending is a no-op.
    private readonly Channel<bool> _pendingNudge = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Wakes the loop if it's waiting, or makes its next wait return at once. Never blocks.</summary>
    public void Nudge() => _pendingNudge.Writer.TryWrite(true);

    /// <summary>
    /// Waits until a nudge or until <paramref name="sweepInterval"/> passes, whichever comes first.
    /// </summary>
    /// <returns>True if a nudge woke it, false if it was the sweep interval.</returns>
    public async Task<bool> WaitAsync(TimeSpan sweepInterval, CancellationToken cancellationToken)
    {
        if (_pendingNudge.Reader.TryRead(out _))
        {
            return true;
        }

        // Cancels both waits on shutdown, or once one of them has finished.
        using var cancelWaits = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var sweepTimer = Task.Delay(sweepInterval, _time, cancelWaits.Token);
        var waitForNudge = _pendingNudge.Reader.WaitToReadAsync(cancelWaits.Token).AsTask();

        var firstToFinish = await Task.WhenAny(waitForNudge, sweepTimer);
        await cancelWaits.CancelAsync();

        // Rethrows if the caller cancelled (shutdown).
        await firstToFinish;

        // A nudge that lands as the sweep fires stays pending for the next wait.
        return firstToFinish == waitForNudge && _pendingNudge.Reader.TryRead(out _);
    }
}
