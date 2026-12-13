using Avalonia;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>A pixel-bounded Scroll trace. Explicit visible event boundaries preserve step discontinuities;
/// dense events coalesce only at display resolution, while exact edit data stays in the rail.</summary>
internal sealed class TimelineScrollPlot
{
    internal readonly record struct Sample(double Bar, double Value);
    internal readonly record struct Segment(Point A, Point B, int Sign);
    private readonly TimelineFrame _frame;
    private readonly TimelineRow _row;
    private readonly Sample[] _samples;
    private double Range => Math.Max(double.Epsilon, Maximum - Minimum);
    internal double Minimum { get; }
    internal double Maximum { get; }

    internal TimelineScrollPlot(TimelineFrame frame, TimelineRow row, TimelineEventLane lane,
        IReadOnlyList<TimelineEventPoint> visibleEvents, Func<string, CustomCurve> compile)
    {
        _frame = frame; _row = row;
        _samples = Build(frame, lane, visibleEvents, compile);
        Minimum = Math.Min(0, _samples.Min(sample => sample.Value));
        Maximum = Math.Max(0, _samples.Max(sample => sample.Value));
    }

    private double Y(double value) => _row.Bounds.Bottom - 6 - (_row.Bounds.Height - 12) * ((value - Minimum) / Range);
    internal double ZeroY => Y(0);
    internal Point PointAt(double bar, double value) => new(_frame.X(bar), Y(value));

    internal IEnumerable<Segment> Segments()
    {
        for (var i = 1; i < _samples.Length; i++)
        {
            var a = _samples[i - 1]; var b = _samples[i];
            var p = PointAt(a.Bar, a.Value); var q = PointAt(b.Bar, b.Value);
            if (Math.Sign(a.Value) * Math.Sign(b.Value) < 0)
            {
                var zero = new Point(p.X + (q.X - p.X) * Math.Abs(a.Value) / (Math.Abs(a.Value) + Math.Abs(b.Value)), ZeroY);
                yield return new(p, zero, Math.Sign(a.Value));
                yield return new(zero, q, Math.Sign(b.Value));
            }
            else yield return new(p, q, Math.Sign(a.Value) + Math.Sign(b.Value));
        }
    }

    private static Sample[] Build(TimelineFrame frame, TimelineEventLane lane, IReadOnlyList<TimelineEventPoint> visibleEvents,
        Func<string, CustomCurve> compile)
    {
        var window = frame.Window;
        var count = (int)Math.Clamp(Math.Ceiling(frame.TimeArea.Width / 4), 24, 768);
        var times = Enumerable.Range(0, count + 1).Select(i => window.AtFraction(i / (double)count))
            .Concat(visibleEvents.Select(point => point.Bar)).Distinct().Order();
        var output = new List<Sample>(count + 1);
        foreach (var bar in times)
        {
            var index = TimelineTrackLayout.LowerBound(lane.Bars, bar);
            var left = index > 0 ? lane.Points[index - 1] : null;
            var right = index < lane.Points.Length ? lane.Points[index] : null;
            var exact = right?.Bar == bar;
            if (exact && left is { Parameters.Curve: V2ScrollCurve.Hold }) output.Add(new(bar, left.Parameters.Value));
            double value;
            if (exact || left is null || right is null)
                value = (right ?? left)?.Parameters.Value ?? lane.Fallback;
            else
            {
                var u = Math.Clamp((bar - left.Bar) / (right.Bar - left.Bar), 0, 1);
                var curve = left.Parameters.Curve ?? V2ScrollCurve.Linear;
                var progress = curve == V2ScrollCurve.Custom ? compile(left.Parameters.Expression!).Evaluate(u) : V2Curves.Progress(curve, u);
                value = left.Parameters.Value + (right.Parameters.Value - left.Parameters.Value) * progress;
            }
            output.Add(new(bar, double.IsFinite(value) ? value : lane.Fallback));
        }
        return output.ToArray();
    }
}
