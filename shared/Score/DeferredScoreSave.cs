namespace DynamiteUniverse.Shared.Score;

/// <summary>
/// Coalesces score commits on the store's owning thread. The scheduler must defer each callback
/// and invoke it on that same thread; the write always uses the latest in-memory scores.
/// </summary>
internal sealed class DeferredScoreSave(
    Action save, Action<double, Action> defer, Action<Exception, bool> warn)
{
    private static readonly double[] RetryDelays = [1, 3, 10];
    private bool _queued;

    internal bool IsDirty { get; private set; }

    internal bool AfterScoreAttempt(bool newBest)
    {
        IsDirty |= newBest;
        // A lower result can start a new burst if the last one exhausted its retries.
        Request();
        return newBest;
    }

    internal void Request()
    {
        if (IsDirty && !_queued)
            Queue(0);
    }

    private void Queue(int retriesUsed)
    {
        _queued = true;
        try
        {
            var seconds = retriesUsed == 0 ? 0 : RetryDelays[retriesUsed - 1];
            defer(seconds, () => Flush(retriesUsed));
        }
        catch (Exception error)
        {
            _queued = false;
            warn(error, false);
        }
    }

    private void Flush(int retriesUsed)
    {
        try
        {
            save();
            IsDirty = false;
            _queued = false;
        }
        catch (Exception error)
        {
            _queued = false;
            var retry = retriesUsed < RetryDelays.Length;
            warn(error, retry);
            if (retry)
                Queue(retriesUsed + 1);
        }
    }
}
