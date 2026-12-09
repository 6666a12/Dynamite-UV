namespace DynamiteUniverse.Shared.Chart.V2;

public sealed partial class V2PathEvaluator
{
    // Keep the old evaluator and contact solver intact. V3 adds authored offsets atop the same
    // base path, so it needs the open-cell basis (including step left limits and true sine curves).
    internal void AddV3BasisCuts(double from, double to, List<double> cuts)
    {
        for (var i = FindRuntimeInterval(from); i < _curves.Length && _runtimeTimes[i] < to; i++)
        {
            var start = _runtimeTimes[i]; var end = _runtimeTimes[i + 1];
            if (end <= from) continue;
            Add(start); Add(end);
            if (_custom[i] is { } custom)
            {
                var knots = custom.Curve.Knots;
                var lower = custom.Normalized(from); var upper = custom.Normalized(to);
                var lo = 0; var hi = knots.Count - 1;
                while (lo + 1 < hi)
                {
                    var mid = (lo + hi) / 2;
                    if (knots[mid] < lower) lo = mid; else hi = mid;
                }
                for (var k = Math.Max(1, lo); k + 1 < knots.Count && knots[k] <= upper; k++)
                    Add(custom.Bar(knots[k]));
            }
            else if (_curves[i] is V2PathCurve.EaseInOutQuad or V2PathCurve.EaseInOutCubic)
                Add(start + (end - start) * .5);
        }
        void Add(double bar)
        {
            if (bar > from && bar < to) cuts.Add(bar);
        }
    }

    internal readonly record struct V3Edge(double A, double B, double C, double D,
        double U0 = 0, double DU = 1, double Amplitude = 0, double Angle = 0, bool Cosine = false)
    {
        // Order n is the derivative with respect to x across this cell, not global time.
        internal double At(double x, int n)
        {
            var u = U0 + DU * x;
            var y = n switch
            {
                0 => ((A * u + B) * u + C) * u + D,
                1 => ((3 * A * u + 2 * B) * u + C) * DU,
                2 => (6 * A * u + 2 * B) * DU * DU,
                _ => throw new ArgumentOutOfRangeException(nameof(n)),
            };
            if (Amplitude == 0) return y;
            var phase = Angle * u;
            var w = Angle * DU;
            return y + Amplitude * (n switch
            {
                0 => Cosine ? Math.Cos(phase) : Math.Sin(phase),
                1 => w * (Cosine ? -Math.Sin(phase) : Math.Cos(phase)),
                _ => -w * w * (Cosine ? Math.Cos(phase) : Math.Sin(phase)),
            });
        }
    }

    internal V3Edge GetV3Edge(double a, double b, double side)
    {
        double Edge(Point p) => p.Center + side * p.Width;
        var middle = a + (b - a) * .5;
        if (middle <= _runtimeTimes[0]) return new(0, 0, 0, Edge(_points[0]));
        if (middle >= _runtimeTimes[^1]) return new(0, 0, 0, Edge(_points[^1]));
        var i = FindRuntimeInterval(middle);
        var start = _runtimeTimes[i];
        var length = _runtimeTimes[i + 1] - start;
        var u = (a - start) / length;
        var du = (b - a) / length;
        var y0 = Edge(_points[i]); var y1 = Edge(_points[i + 1]);
        var d = y1 - y0;
        if (_custom[i] is { } custom)
        {
            double At(double t)
            {
                var sample = CustomSample(i, custom.Curve.Evaluate(custom.Normalized(t)));
                return sample.Center + side * sample.Width;
            }
            var left = At(a); var right = At(b);
            return new(0, 0, right - left, left);
        }
        if (_smoothRuns[i] is { } run)
        {
            var j = i - run.Start;
            var cubic = HermitePolynomial(y0, y1,
                run.CenterSlopes[j] + side * run.WidthSlopes[j],
                run.CenterSlopes[j + 1] + side * run.WidthSlopes[j + 1],
                (_points[i + 1].Time - _points[i].Time).ToDouble());
            return new(cubic.A, cubic.B, cubic.C, cubic.D, u, du);
        }
        return _curves[i] switch
        {
            V2PathCurve.Hold => new(0, 0, 0, y0),
            V2PathCurve.Linear => new(0, 0, d, y0, u, du),
            V2PathCurve.EaseInQuad => new(0, d, 0, y0, u, du),
            V2PathCurve.EaseOutQuad => new(0, -d, 2 * d, y0, u, du),
            V2PathCurve.EaseInOutQuad when (middle - start) / length < .5 => new(0, 2 * d, 0, y0, u, du),
            V2PathCurve.EaseInOutQuad => new(0, -2 * d, 4 * d, y0 - d, u, du),
            V2PathCurve.EaseInCubic => new(d, 0, 0, y0, u, du),
            V2PathCurve.EaseOutCubic => new(d, -3 * d, 3 * d, y0, u, du),
            V2PathCurve.EaseInOutCubic when (middle - start) / length < .5 => new(4 * d, 0, 0, y0, u, du),
            V2PathCurve.EaseInOutCubic => new(4 * d, -12 * d, 12 * d, y0 - 3 * d, u, du),
            V2PathCurve.EaseInSine => new(0, 0, 0, y1, u, du, -d, Math.PI / 2, true),
            V2PathCurve.EaseOutSine => new(0, 0, 0, y0, u, du, d, Math.PI / 2),
            V2PathCurve.EaseInOutSine => new(0, 0, 0, y0 + d / 2, u, du, -d / 2, Math.PI, true),
            _ => throw new InvalidOperationException("Unexpected v3 base path curve."),
        };
    }
}
