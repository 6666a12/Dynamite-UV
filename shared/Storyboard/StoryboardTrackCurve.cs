using System.Numerics;

namespace DynamiteUniverse.Shared.Storyboard;

// Optional outgoing curve on a compiled track key. The next key still selects the
// new value at the boundary; it does not supply this segment's target value.
internal sealed record StoryboardTrackCurve(Vector3 From, Vector3 Until, double ProgressFrom, double ProgressUntil)
{
    internal Vector3 Sample(StoryboardEasing easing, double progress, bool unit, bool clip = false)
    {
        var position = progress <= 0 ? ProgressFrom : progress >= 1 ? ProgressUntil
            : ProgressFrom + (ProgressUntil - ProgressFrom) * progress;
        var t = easing.Evaluate(position);
        return clip ? new(StoryboardEasing.InterpolateClip(From.X, Until.X, t), 0, 0)
            : StoryboardEasing.Interpolate(From, Until, t, unit);
    }
}
