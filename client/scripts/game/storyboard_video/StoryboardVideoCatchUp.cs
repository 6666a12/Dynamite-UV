using System.Diagnostics;

namespace DynamiteUniverse.Game;

/// <summary>Detects sustained decode lag separately from a transport jump. It never selects a displayed frame.</summary>
internal sealed class StoryboardVideoCatchUp
{
    private const double GraceSeconds = .20, MinimumSeekGap = .65;
    private double _lagFromMedia = double.NaN;
    private long _lastSeekAt;
    private int _newest = -1, _attempts;

    internal void Start(int target, long now, bool recovery)
    {
        _newest = target - 1;
        _lastSeekAt = now;
        ResetLag();
        _attempts = recovery ? Math.Min(3, _attempts + 1) : 0;
    }

    internal void ResetLag() => _lagFromMedia = double.NaN;
    internal void Observe(int index) => _newest = Math.Max(_newest, index);

    internal double RecoveryLead(double media, int due, double framesPerSecond, long now)
    {
        if (due - _newest <= 1)
        {
            ResetLag();
            if (_newest >= due) _attempts = 0;
            return 0;
        }
        if (double.IsNaN(_lagFromMedia)) _lagFromMedia = media;
        if (due - _newest < Math.Max(2, framesPerSecond * GraceSeconds) ||
            media - _lagFromMedia < GraceSeconds || Stopwatch.GetElapsedTime(_lastSeekAt, now).TotalSeconds < MinimumSeekGap)
            return 0;
        // Decode slightly ahead to account for process/seek startup. The consumer still rejects every future frame.
        return .34 + .12 * _attempts;
    }
}
