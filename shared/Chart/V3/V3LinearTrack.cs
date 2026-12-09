using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Chart.V3;

/// <summary>The authoritative v3 keyframe track in chart bars. Its open pieces are affine;
/// steps have distinct left limits and exact-key values. This is independent of audio BPM.</summary>
internal sealed class V3LinearTrack
{
    // Fixed dyadic grid for v3 built-ins (linear and step are not subdivided).
    // The largest second derivative of the supported progress curves is <= 24, hence
    // max unit-progress chord error <= 24 / (8 * 256^2), below the custom tolerance.
    internal const int BuiltInPieces = 256;
    private readonly double[] _values;
    private readonly double[] _leftLimits;
    internal double[] Bars { get; }
    internal double First => _values[0];
    internal double Last => _values[^1];
    internal bool IsConstant { get; }

    private V3LinearTrack(double[] bars, double[] values, double[] leftLimits)
    {
        Bars = bars;
        _values = values;
        _leftLimits = leftLimits;
        IsConstant = values.All(value => value == values[0]) && leftLimits.All(value => value == values[0]);
    }

    internal static V3LinearTrack Global(IReadOnlyList<V2ScrollEvent> events, Func<string, CustomCurve> compile) =>
        Build(events.Select(e => new Key(e.Time, e.Value, e.CurveToNext, e.CustomExpr)).ToArray(), 1, compile);

    internal static V3LinearTrack Anchored(IReadOnlyList<V3MotionKey> keys, ExactBarTime anchor,
        double defaultValue, Func<string, CustomCurve> compile) =>
        Build(keys.Select(k => new Key(anchor + k.Offset, k.Value, k.CurveToNext, k.CustomExpr)).ToArray(),
            defaultValue, compile);

    private readonly record struct Key(ExactBarTime At, double Value, V2ScrollCurve? Curve, string? Expr);

    private static V3LinearTrack Build(Key[] keys, double fallback, Func<string, CustomCurve> compile)
    {
        if (keys.Length == 0) return new([0], [fallback], [fallback]);
        var bars = new List<double>();
        var values = new List<double>();
        var leftLimits = new List<double>();
        Add(keys[0].At.ToDouble(), keys[0].Value, keys[0].Value);
        for (var i = 1; i < keys.Length; i++)
        {
            var left = keys[i - 1];
            var right = keys[i];
            var curve = left.Curve ?? V2ScrollCurve.Linear;
            var start = left.At.ToDouble();
            var end = right.At.ToDouble();
            if (left.Value != right.Value && curve is not (V2ScrollCurve.Hold or V2ScrollCurve.Linear))
            {
                if (curve == V2ScrollCurve.Custom)
                {
                    var custom = compile(left.Expr!);
                    for (var j = 1; j < custom.Knots.Count - 1; j++)
                        AddPoint(custom.Knots[j], custom.Evaluate(custom.Knots[j]));
                }
                else
                {
                    for (var j = 1; j < BuiltInPieces; j++)
                    {
                        var u = (double)j / BuiltInPieces;
                        AddPoint(u, V2Curves.Progress(curve, u));
                    }
                }
            }
            Add(end, right.Value, curve == V2ScrollCurve.Hold ? left.Value : right.Value);

            void AddPoint(double u, double p)
            {
                // Resolve the dyadic fraction against the exact authored endpoints before rounding.
                var time = (left.At + (right.At - left.At) * ExactBarTime.FromDouble(u)).ToDouble();
                var value = CustomCurveGeometry.Interpolate(left.Value, right.Value, p);
                if (!(time > start && time < end)) throw new FormatException("V3 keyframe subinterval collapses at runtime precision.");
                Add(time, value, value);
            }
        }
        return new(bars.ToArray(), values.ToArray(), leftLimits.ToArray());

        void Add(double time, double value, double left)
        {
            if (!double.IsFinite(time) || !double.IsFinite(value) || !double.IsFinite(left) ||
                bars.Count > 0 && time <= bars[^1])
                throw new FormatException("V3 keyframes must remain finite and strictly ordered at runtime precision.");
            if (bars.Count > V3MotionMap.MaximumCompiledPieces)
                throw new FormatException("V3 motion exceeds the compiled piece budget.");
            bars.Add(time); values.Add(value); leftLimits.Add(left);
        }
    }

    internal double At(double bar, bool before = false)
    {
        var i = Array.BinarySearch(Bars, bar);
        if (i >= 0) return before ? _leftLimits[i] : _values[i];
        i = ~i;
        if (i == 0) return First;
        if (i == Bars.Length) return Last;
        var u = (bar - Bars[i - 1]) / (Bars[i] - Bars[i - 1]);
        return CustomCurveGeometry.Interpolate(_values[i - 1], _leftLimits[i], u);
    }

    internal void AddInside(double from, double to, List<double> buffer)
    {
        for (var i = FirstAfter(Bars, from); i < Bars.Length && Bars[i] < to; i++) buffer.Add(Bars[i]);
    }

    internal static int FirstAfter(double[] values, double value)
    {
        var i = Array.BinarySearch(values, value);
        return i >= 0 ? i + 1 : ~i;
    }
}
