using System.Numerics;

namespace DynamiteUniverse.Shared.Chart.V2;

/// <summary>An exact-time BPM map with exact rational segment accumulation.</summary>
public sealed class V2BpmTimeline
{
    private readonly Segment[] _segments;
    private readonly double[] _runtimeBars;
    private readonly double[] _runtimeSeconds;
    private readonly double[] _runtimeSecondsPerBar;

    private sealed record Segment(
        ExactBarTime Time, double Bpm, ExactBarTime ExactBpm, ExactBarTime StartSecond);

    public V2BpmTimeline(IReadOnlyList<V2BpmEvent> events, double audioOffsetSec)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count == 0)
            throw new ArgumentException("A BPM timeline requires at least one event.", nameof(events));
        if (!double.IsFinite(audioOffsetSec))
            throw new ArgumentOutOfRangeException(nameof(audioOffsetSec));

        _segments = new Segment[events.Count];
        var startSecond = ExactBarTime.FromDouble(audioOffsetSec);
        for (var i = 0; i < events.Count; i++)
        {
            var current = events[i];
            if (!double.IsFinite(current.Bpm) || current.Bpm <= 0.0)
                throw new ArgumentException("BPM values must be finite and positive.", nameof(events));
            if (i > 0)
            {
                var previous = _segments[i - 1];
                if (current.Time <= previous.Time)
                    throw new ArgumentException("BPM event times must be strictly increasing.", nameof(events));
                startSecond += (current.Time - previous.Time) * new BigInteger(240) /
                    previous.ExactBpm;
            }
            _segments[i] = new Segment(current.Time, current.Bpm,
                ExactBarTime.FromDouble(current.Bpm), startSecond);
        }

        _runtimeBars = _segments.Select(segment => segment.Time.ToDouble()).ToArray();
        _runtimeSeconds = _segments.Select(segment => segment.StartSecond.ToDouble()).ToArray();
        _runtimeSecondsPerBar = _segments
            .Select(segment => 240.0 / segment.Bpm).ToArray();
    }

    /// <summary>Converts an exact BarTime to seconds using the load-time binary64 budget.</summary>
    public double RuntimeSecondsAt(ExactBarTime time) => RuntimeSecondsAt(time.ToDouble());

    /// <summary>Converts a binary64 BarTime to seconds without exact arithmetic.</summary>
    public double RuntimeSecondsAt(double bar)
    {
        var segment = FindRuntimeBarSegment(bar);
        return _runtimeSeconds[segment] +
            (bar - _runtimeBars[segment]) * _runtimeSecondsPerBar[segment];
    }

    /// <summary>Converts runtime seconds to binary64 BarTime without exact arithmetic.</summary>
    public double RuntimeBarAt(double second)
    {
        var segment = FindRuntimeSecondSegment(second);
        return _runtimeBars[segment] +
            (second - _runtimeSeconds[segment]) / _runtimeSecondsPerBar[segment];
    }

    public double RuntimeBpmAt(double second) =>
        _segments[FindRuntimeSecondSegment(second)].Bpm;
    public double ToSeconds(ExactBarTime time) => ToExactSeconds(time).ToDouble();

    /// <summary>Returns the exact rational audio-second value implied by binary64 BPM and offset data.</summary>
    public ExactBarTime ToExactSeconds(ExactBarTime time)
    {
        var segment = _segments[FindBarSegment(time)];
        return segment.StartSecond +
            (time - segment.Time) * new BigInteger(240) / segment.ExactBpm;
    }

    /// <summary>Converts a finite binary64 audio second to an exact rational BarTime.</summary>
    public ExactBarTime ToBarTime(double second)
    {
        if (!double.IsFinite(second))
            throw new ArgumentOutOfRangeException(nameof(second));
        var exactSecond = ExactBarTime.FromDouble(second);
        var segment = _segments[FindSecondSegment(exactSecond)];
        return segment.Time +
            (exactSecond - segment.StartSecond) * segment.ExactBpm / new BigInteger(240);
    }

    /// <summary>Tempo boundaries strictly inside a rendered piece, in exact bar order.</summary>
    internal IEnumerable<ExactBarTime> ChangesInside(ExactBarTime start, ExactBarTime end)
    {
        for (var i = FindBarSegment(start) + 1; i < _segments.Length && _segments[i].Time < end; i++)
            yield return _segments[i].Time;
    }

    public double BpmAt(ExactBarTime time) => _segments[FindBarSegment(time)].Bpm;

    public double BpmAtSeconds(double second)
    {
        if (!double.IsFinite(second))
            throw new ArgumentOutOfRangeException(nameof(second));
        return _segments[FindSecondSegment(ExactBarTime.FromDouble(second))].Bpm;
    }

    private int FindRuntimeBarSegment(double bar)
    {
        var lo = 0;
        var hi = _runtimeBars.Length;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_runtimeBars[mid] <= bar)
                lo = mid;
            else
                hi = mid;
        }
        return lo;
    }

    private int FindRuntimeSecondSegment(double second)
    {
        var lo = 0;
        var hi = _runtimeSeconds.Length;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_runtimeSeconds[mid] <= second)
                lo = mid;
            else
                hi = mid;
        }
        return lo;
    }

    private int FindBarSegment(ExactBarTime time)
    {
        var lo = 0;
        var hi = _segments.Length;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_segments[mid].Time <= time)
                lo = mid;
            else
                hi = mid;
        }
        return lo;
    }

    private int FindSecondSegment(ExactBarTime second)
    {
        var lo = 0;
        var hi = _segments.Length;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_segments[mid].StartSecond <= second)
                lo = mid;
            else
                hi = mid;
        }
        return lo;
    }
}

/// <summary>Frozen curve equations shared by scroll and path evaluation.</summary>
public static class V2Curves
{
    public static double Progress(V2PathCurve curve, double u) => curve switch
    {
        V2PathCurve.Linear => u,
        V2PathCurve.Hold => u >= 1.0 ? 1.0 : 0.0,
        V2PathCurve.EaseInQuad => u * u,
        V2PathCurve.EaseOutQuad => 1.0 - (1.0 - u) * (1.0 - u),
        V2PathCurve.EaseInOutQuad => u < 0.5
            ? 2.0 * u * u
            : 1.0 - (-2.0 * u + 2.0) * (-2.0 * u + 2.0) / 2.0,
        V2PathCurve.EaseInCubic => u * u * u,
        V2PathCurve.EaseOutCubic => 1.0 - Math.Pow(1.0 - u, 3.0),
        V2PathCurve.EaseInOutCubic => u < 0.5
            ? 4.0 * u * u * u
            : 1.0 - Math.Pow(-2.0 * u + 2.0, 3.0) / 2.0,
        V2PathCurve.EaseInSine => 1.0 - Math.Cos(u * Math.PI / 2.0),
        V2PathCurve.EaseOutSine => Math.Sin(u * Math.PI / 2.0),
        V2PathCurve.EaseInOutSine => -(Math.Cos(Math.PI * u) - 1.0) / 2.0,
        V2PathCurve.Smooth => throw new ArgumentException("Smooth paths require the PCHIP evaluator.", nameof(curve)),
        V2PathCurve.Custom => throw new ArgumentException("Custom paths require a compiled expression.", nameof(curve)),
        _ => throw new ArgumentOutOfRangeException(nameof(curve)),
    };

    public static double Progress(V2ScrollCurve curve, double u) => curve switch
    {
        V2ScrollCurve.Linear => u,
        V2ScrollCurve.Hold => u >= 1.0 ? 1.0 : 0.0,
        V2ScrollCurve.EaseInQuad => u * u,
        V2ScrollCurve.EaseOutQuad => 1.0 - (1.0 - u) * (1.0 - u),
        V2ScrollCurve.EaseInOutQuad => u < 0.5
            ? 2.0 * u * u
            : 1.0 - (-2.0 * u + 2.0) * (-2.0 * u + 2.0) / 2.0,
        V2ScrollCurve.EaseInCubic => u * u * u,
        V2ScrollCurve.EaseOutCubic => 1.0 - Math.Pow(1.0 - u, 3.0),
        V2ScrollCurve.EaseInOutCubic => u < 0.5
            ? 4.0 * u * u * u
            : 1.0 - Math.Pow(-2.0 * u + 2.0, 3.0) / 2.0,
        V2ScrollCurve.EaseInSine => 1.0 - Math.Cos(u * Math.PI / 2.0),
        V2ScrollCurve.EaseOutSine => Math.Sin(u * Math.PI / 2.0),
        V2ScrollCurve.EaseInOutSine => -(Math.Cos(Math.PI * u) - 1.0) / 2.0,
        _ => throw new ArgumentOutOfRangeException(nameof(curve)),
    };
}

/// <summary>Evaluates the v2 non-integrated visual scroll-speed model.</summary>
public sealed class V2ScrollMap
{
    private static readonly V2ScrollEvent Implicit = new()
    {
        Time = ExactBarTime.Zero,
        Value = 1.0,
    };

    private readonly IReadOnlyList<V2ScrollEvent> _events;
    private readonly double[] _runtimeTimes;

    private readonly CustomCurveInterval?[] _custom;
    private HashSet<double>? _roundedCustomEndpoints;

    public V2ScrollMap(IReadOnlyList<V2ScrollEvent>? events) : this(events, CustomCurve.Compile) { }

    internal V2ScrollMap(IReadOnlyList<V2ScrollEvent>? events, Func<string, CustomCurve> compile)
    {
        _events = events is null || events.Count == 0 ? [Implicit] : events;
        _runtimeTimes = _events.Select(item => item.Time.ToDouble()).ToArray();
        _custom = new CustomCurveInterval?[_events.Count];
        for (var i = 0; i + 1 < _events.Count; i++)
            if (_events[i].CurveToNext == V2ScrollCurve.Custom)
            {
                _custom[i] = new(_events[i].Time, _events[i + 1].Time, compile(_events[i].CustomExpr!));
                CustomCurveInterval.MarkRounded(_events[i].Time, ref _roundedCustomEndpoints);
                CustomCurveInterval.MarkRounded(_events[i + 1].Time, ref _roundedCustomEndpoints);
            }
    }

    /// <summary>True segment minimum, including Custom progress excursions beyond both endpoints.</summary>
    public double MinimumSpeedFor(int interval)
    {
        var left = _events[interval];
        if (interval + 1 == _events.Count || left.CurveToNext == V2ScrollCurve.Hold) return left.Value;
        var right = _events[interval + 1].Value;
        return _custom[interval] is { } custom ? CustomCurveGeometry.Range(left.Value, right, custom.Curve).Minimum
            : Math.Min(left.Value, right);
    }

    public double RuntimeSpeedAt(double time)
    {
        if (_roundedCustomEndpoints?.Contains(time) == true) return SpeedAt(ExactBarTime.FromDouble(time));
        if (time <= _runtimeTimes[0])
            return _events[0].Value;
        if (time >= _runtimeTimes[^1])
            return _events[^1].Value;

        var lo = 0;
        var hi = _events.Count - 1;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_runtimeTimes[mid] < time)
                lo = mid;
            else
                hi = mid;
        }
        if (time == _runtimeTimes[hi])
            return _events[hi].Value;

        var left = _events[lo];
        var right = _events[hi];
        if (_custom[lo] is { } custom)
            return CustomCurveGeometry.Interpolate(left.Value, right.Value, custom.Curve.Evaluate(custom.Normalized(time)));
        var u = (time - _runtimeTimes[lo]) /
            (_runtimeTimes[hi] - _runtimeTimes[lo]);
        var p = V2Curves.Progress(left.CurveToNext ?? V2ScrollCurve.Linear, u);
        return left.Value + (right.Value - left.Value) * p;
    }

    public double SpeedAt(ExactBarTime time)
    {
        if (time <= _events[0].Time)
            return _events[0].Value;
        if (time >= _events[^1].Time)
            return _events[^1].Value;

        var lo = 0;
        var hi = _events.Count - 1;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_events[mid].Time < time)
                lo = mid;
            else
                hi = mid;
        }
        if (time == _events[hi].Time)
            return _events[hi].Value;

        var left = _events[lo];
        var right = _events[hi];
        var u = ((time - left.Time) / (right.Time - left.Time)).ToDouble();
        if (_custom[lo] is { } custom)
            return CustomCurveGeometry.Interpolate(left.Value, right.Value, custom.Curve.Evaluate(u));
        var p = V2Curves.Progress(left.CurveToNext ?? V2ScrollCurve.Linear, u);
        return left.Value + (right.Value - left.Value) * p;
    }

    public double VisualDistanceSeconds(
        double noteSecond, double currentSecond, ExactBarTime currentTime, double playerSpeed,
        double noteSpeedMultiplier = 1.0) =>
        (noteSecond - currentSecond) * SpeedAt(currentTime) * playerSpeed * noteSpeedMultiplier;
}

/// <summary>A center/width path sample. Overscan is intentionally retained.</summary>
public readonly record struct V2PathSample(double Center, double Width)
{
    public double Left => Center - Width / 2.0;
    public double Right => Center + Width / 2.0;
}

/// <summary>
/// Evaluates linear, hold, easing, and the frozen pchip-v1 smooth path using exact BarTime interval
/// selection and binary64 curve arithmetic.
/// </summary>
public sealed partial class V2PathEvaluator
{
    private readonly Point[] _points;
    private readonly V2PathCurve[] _curves;
    private readonly CustomCurveInterval?[] _custom;
    private HashSet<double>? _roundedCustomEndpoints;
    private readonly double[] _runtimeTimes;
    private readonly SmoothRun?[] _smoothRuns;

    private readonly record struct Point(ExactBarTime Time, double Center, double Width);
    private sealed record SmoothRun(int Start, double[] CenterSlopes, double[] WidthSlopes);

    public V2PathEvaluator(V2PathNote note) : this(note, CustomCurve.Compile) { }

    internal V2PathEvaluator(V2PathNote note, Func<string, CustomCurve> compile)
    {
        ArgumentNullException.ThrowIfNull(note);
        _points = new Point[note.Nodes.Count + 1];
        _curves = new V2PathCurve[note.Nodes.Count];
        _points[0] = new Point(note.Time, note.Center, note.Width);
        _curves[0] = note.CurveToNext ?? V2PathCurve.Linear;
        for (var i = 0; i < note.Nodes.Count; i++)
        {
            var node = note.Nodes[i];
            _points[i + 1] = new Point(node.Time, node.Center, node.Width);
            if (i + 1 < _points.Length - 1)
                _curves[i + 1] = node.CurveToNext ?? V2PathCurve.Linear;
        }

        _runtimeTimes = _points.Select(point => point.Time.ToDouble()).ToArray();
        _custom = new CustomCurveInterval?[_curves.Length];
        for (var i = 0; i < _curves.Length; i++)
            if (_curves[i] == V2PathCurve.Custom)
            {
                HasCustomSegments = true;
                _custom[i] = new(_points[i].Time, _points[i + 1].Time,
                    compile((i == 0 ? note.CustomExpr : note.Nodes[i - 1].CustomExpr)!));
                CustomCurveInterval.MarkRounded(_points[i].Time, ref _roundedCustomEndpoints);
                CustomCurveInterval.MarkRounded(_points[i + 1].Time, ref _roundedCustomEndpoints);
            }

        _smoothRuns = new SmoothRun?[_curves.Length];
        // Find each maximal run once. All its intervals refer to the same two slope arrays.
        for (var start = 0; start < _curves.Length;)
        {
            if (_curves[start] != V2PathCurve.Smooth)
            {
                start++;
                continue;
            }

            var next = start + 1;
            while (next < _curves.Length && _curves[next] == V2PathCurve.Smooth)
                next++;
            var run = new SmoothRun(start,
                PchipSlopes(start, next - 1, static point => point.Center),
                PchipSlopes(start, next - 1, static point => point.Width));
            Array.Fill(_smoothRuns, run, start, next - start);
            start = next;
        }
    }

    public bool HasCustomSegments { get; }
    public CustomCurve? CustomFor(int interval) => _custom[interval]?.Curve;

    private V2PathSample CustomSample(int i, double progress) => new(
        CustomCurveGeometry.Interpolate(_points[i].Center, _points[i + 1].Center, progress),
        CustomCurveGeometry.Interpolate(_points[i].Width, _points[i + 1].Width, progress));

    public ExactBarTime StartTime => _points[0].Time;
    public ExactBarTime EndTime => _points[^1].Time;

    public V2PathSample Evaluate(ExactBarTime time)
    {
        if (time <= _points[0].Time)
            return Sample(_points[0]);
        if (time >= _points[^1].Time)
            return Sample(_points[^1]);

        var interval = FindInterval(time);
        if (time == _points[interval + 1].Time)
            return Sample(_points[interval + 1]);
        var u = ((time - _points[interval].Time) /
                 (_points[interval + 1].Time - _points[interval].Time)).ToDouble();
        if (_custom[interval] is { } custom) return CustomSample(interval, custom.Curve.Evaluate(u));
        if (_smoothRuns[interval] is not { } run)
        {
            var p = V2Curves.Progress(_curves[interval], u);
            return new V2PathSample(
                Lerp(_points[interval].Center, _points[interval + 1].Center, p),
                Lerp(_points[interval].Width, _points[interval + 1].Width, p));
        }

        var local = interval - run.Start;
        var h = (_points[interval + 1].Time - _points[interval].Time).ToDouble();
        return new V2PathSample(
            Hermite(_points[interval].Center, _points[interval + 1].Center,
                run.CenterSlopes[local], run.CenterSlopes[local + 1], h, u),
            Hermite(_points[interval].Width, _points[interval + 1].Width,
                run.WidthSlopes[local], run.WidthSlopes[local + 1], h, u));
    }

    public V2PathSample EvaluateRuntime(double time)
    {
        if (_roundedCustomEndpoints?.Contains(time) == true) return Evaluate(ExactBarTime.FromDouble(time));
        if (time <= _runtimeTimes[0])
            return Sample(_points[0]);
        if (time >= _runtimeTimes[^1])
            return Sample(_points[^1]);

        var interval = FindRuntimeInterval(time);
        if (_custom[interval] is { } custom)
            return CustomSample(interval, custom.Curve.Evaluate(custom.Normalized(time)));
        var u = (time - _runtimeTimes[interval]) /
            (_runtimeTimes[interval + 1] - _runtimeTimes[interval]);
        if (_smoothRuns[interval] is not { } run)
        {
            var p = V2Curves.Progress(_curves[interval], u);
            return new V2PathSample(
                Lerp(_points[interval].Center, _points[interval + 1].Center, p),
                Lerp(_points[interval].Width, _points[interval + 1].Width, p));
        }

        var local = interval - run.Start;
        var h = _runtimeTimes[interval + 1] - _runtimeTimes[interval];
        return new V2PathSample(
            Hermite(_points[interval].Center, _points[interval + 1].Center,
                run.CenterSlopes[local], run.CenterSlopes[local + 1], h, u),
            Hermite(_points[interval].Width, _points[interval + 1].Width,
                run.WidthSlopes[local], run.WidthSlopes[local + 1], h, u));
    }

    public IReadOnlyList<double> CenterSlopesFor(int smoothRunStart) =>
        SmoothRunStartingAt(smoothRunStart)?.CenterSlopes!;

    /// <summary>
    /// Exact partition for a stationary receiver against center ± width/2. Polynomial curves are
    /// solved by splitting at derivative roots before bisection; monotone transcendental easings
    /// use guarded bisection on the monotone progress piece. Hold jumps and ease-in-out midpoints
    /// are explicit, so even a brief exit/reentry inside one render frame is found. receiverHalfWidth
    /// expands every edge for Hold; contactTolerance retains the custom Mixer polyline's numeric rim.
    /// </summary>
    public void AddReceiverBoundaries(double from, double to, double receiver, List<double> output, double contactTolerance = 0, double receiverHalfWidth = 0)
    {
        for (var i = Math.Max(0, FindRuntimeInterval(from)); i < _curves.Length; i++)
        {
            var start = _runtimeTimes[i];
            var end = _runtimeTimes[i + 1];
            if (start >= to) break;
            if (end <= from) continue;
            AddTime(start);
            AddTime(end);
            if (_custom[i] is { } custom)
            {
                custom.AddCrossings(from, to, receiver, Sample(_points[i]), Sample(_points[i + 1]), output, contactTolerance + receiverHalfWidth);
                continue;
            }
            foreach (var sign in new[] { -0.5, 0.5 })
            {
                var expansion = sign < 0 ? -receiverHalfWidth : receiverHalfWidth;
                var y0 = (_points[i].Center + sign * _points[i].Width + expansion) - receiver;
                var y1 = (_points[i + 1].Center + sign * _points[i + 1].Width + expansion) - receiver;
                var d = y1 - y0;
                switch (_curves[i])
                {
                    case V2PathCurve.Hold: break;
                    case V2PathCurve.Linear: Roots(new(0, 0, d, y0), 0, 1); break;
                    case V2PathCurve.EaseInQuad: Roots(new(0, d, 0, y0), 0, 1); break;
                    case V2PathCurve.EaseOutQuad: Roots(new(0, -d, 2 * d, y0), 0, 1); break;
                    case V2PathCurve.EaseInOutQuad:
                        Roots(new(0, 2 * d, 0, y0), 0, .5);
                        Roots(new(0, -2 * d, 4 * d, y0 - d), .5, 1);
                        break;
                    case V2PathCurve.EaseInCubic: Roots(new(d, 0, 0, y0), 0, 1); break;
                    case V2PathCurve.EaseOutCubic: Roots(new(d, -3 * d, 3 * d, y0), 0, 1); break;
                    case V2PathCurve.EaseInOutCubic:
                        Roots(new(4 * d, 0, 0, y0), 0, .5);
                        Roots(new(4 * d, -12 * d, 12 * d, y0 - 3 * d), .5, 1);
                        break;
                    case V2PathCurve.EaseInSine:
                    case V2PathCurve.EaseOutSine:
                    case V2PathCurve.EaseInOutSine:
                        MonotoneRoot(_curves[i], sign);
                        break;
                    case V2PathCurve.Smooth:
                        var run = _smoothRuns[i]!;
                        var j = i - run.Start;
                        Roots(HermitePolynomial(y0, y1,
                            run.CenterSlopes[j] + sign * run.WidthSlopes[j],
                            run.CenterSlopes[j + 1] + sign * run.WidthSlopes[j + 1], end - start), 0, 1);
                        break;
                }
            }

            // Sine easings have no polynomial form, but progress is strictly increasing on [0,1],
            // so the edge offset is monotone as well and a sign change brackets one crossing.
            void MonotoneRoot(V2PathCurve curve, double edgeSign)
            {
                double Edge(double u)
                {
                    var p = V2Curves.Progress(curve, u);
                    return Lerp(_points[i].Center, _points[i + 1].Center, p) + edgeSign *
                        Lerp(_points[i].Width, _points[i + 1].Width, p) + (edgeSign < 0 ? -receiverHalfWidth : receiverHalfWidth) - receiver;
                }

                var a = 0.0;
                var b = 1.0;
                var va = Edge(a);
                var vb = Edge(b);
                if (!double.IsFinite(va) || !double.IsFinite(vb) ||
                    va == 0.0 || vb == 0.0 || Math.Sign(va) == Math.Sign(vb)) return;
                for (var n = 0; n < 52; n++)
                {
                    var mid = (a + b) * .5;
                    if (Math.Sign(Edge(mid)) == Math.Sign(va)) a = mid;
                    else b = mid;
                }
                AddTime(start + (end - start) * ((a + b) * .5));
            }

            void Roots(Cubic polynomial, double lo, double hi)
            {
                var cuts = new List<double> { lo, hi };
                cuts.AddRange(polynomial.DerivativeRoots().Where(u => u > lo && u < hi));
                cuts.Sort();
                foreach (var cut in cuts)
                    if (Math.Abs(polynomial.Evaluate(cut)) < 1e-12) AddTime(start + (end - start) * cut);
                for (var k = 1; k < cuts.Count; k++)
                {
                    var a = cuts[k - 1];
                    var b = cuts[k];
                    var va = polynomial.Evaluate(a);
                    if (va == 0 || polynomial.Evaluate(b) == 0 ||
                        Math.Sign(va) == Math.Sign(polynomial.Evaluate(b))) continue;
                    for (var n = 0; n < 52; n++)
                    {
                        var mid = (a + b) * .5;
                        if (Math.Sign(polynomial.Evaluate(mid)) == Math.Sign(va)) a = mid;
                        else b = mid;
                    }
                    AddTime(start + (end - start) * ((a + b) * .5));
                }
            }
        }

        void AddTime(double time)
        {
            if (time > from && time < to) output.Add(time);
        }
    }

    public IReadOnlyList<double> WidthSlopesFor(int smoothRunStart) =>
        SmoothRunStartingAt(smoothRunStart)?.WidthSlopes!;

    /// <summary>
    /// Checks finite center and strictly positive width over every complete interval. Smooth width
    /// cubics are evaluated at both endpoints and every derivative root inside the interval.
    /// </summary>
    public bool IsFiniteAndPositive(out int failingInterval, out string reason)
    {
        for (var i = 0; i < _points.Length; i++)
        {
            if (!double.IsFinite(_points[i].Center))
            {
                failingInterval = Math.Max(0, i - 1);
                reason = "path center is nonfinite";
                return false;
            }
            if (!double.IsFinite(_points[i].Width) || _points[i].Width <= 0.0)
            {
                failingInterval = Math.Max(0, i - 1);
                reason = "path width is nonfinite or not positive";
                return false;
            }
        }

        for (var interval = 0; interval < _curves.Length; interval++)
        {
            if (_custom[interval] is { } custom)
            {
                foreach (var progress in new[] { custom.Curve.Minimum, custom.Curve.Maximum })
                {
                    var p = CustomSample(interval, progress);
                    if (p.Width > 0 && double.IsFinite(p.Width) && double.IsFinite(p.Center) &&
                        double.IsFinite(p.Left) && double.IsFinite(p.Right)) continue;
                    failingInterval = interval;
                    reason = FormattableString.Invariant($"custom curve produces invalid geometry (center {p.Center:R}, width {p.Width:R}, progress {progress:R})");
                    return false;
                }
            }
            if (_smoothRuns[interval] is not { } run)
                continue;
            // Check slopes once per run, keeping the diagnostic on its first interval.
            if (interval == run.Start &&
                (run.CenterSlopes.Any(slope => !double.IsFinite(slope)) ||
                 run.WidthSlopes.Any(slope => !double.IsFinite(slope))))
            {
                failingInterval = interval;
                reason = "pchip-v1 slope is nonfinite";
                return false;
            }

            var local = interval - run.Start;
            var h = (_points[interval + 1].Time - _points[interval].Time).ToDouble();
            var centerPolynomial = HermitePolynomial(_points[interval].Center,
                _points[interval + 1].Center, run.CenterSlopes[local], run.CenterSlopes[local + 1], h);
            var widthPolynomial = HermitePolynomial(_points[interval].Width,
                _points[interval + 1].Width, run.WidthSlopes[local], run.WidthSlopes[local + 1], h);
            if (!centerPolynomial.IsFinite || !widthPolynomial.IsFinite)
            {
                failingInterval = interval;
                reason = "pchip-v1 polynomial is nonfinite";
                return false;
            }
            foreach (var u in widthPolynomial.DerivativeRoots())
            {
                if (u > 0.0 && u < 1.0 && widthPolynomial.Evaluate(u) <= 0.0)
                {
                    failingInterval = interval;
                    reason = "pchip-v1 width is not positive inside the interval";
                    return false;
                }
            }
        }

        failingInterval = -1;
        reason = string.Empty;
        return true;
    }

    private int FindRuntimeInterval(double time)
    {
        var lo = 0;
        var hi = _runtimeTimes.Length - 1;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_runtimeTimes[mid] < time)
                lo = mid;
            else
                hi = mid;
        }
        return lo;
    }

    private int FindInterval(ExactBarTime time)
    {
        var lo = 0;
        var hi = _points.Length - 1;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_points[mid].Time < time)
                lo = mid;
            else
                hi = mid;
        }
        return lo;
    }

    private SmoothRun? SmoothRunStartingAt(int interval)
    {
        var run = _smoothRuns[interval];
        return run?.Start == interval ? run : null;
    }

    private double[] PchipSlopes(int runStart, int runEnd, Func<Point, double> selector)
    {
        var pointCount = runEnd - runStart + 2;
        var h = new double[pointCount - 1];
        var d = new double[pointCount - 1];
        for (var i = 0; i < h.Length; i++)
        {
            var point = runStart + i;
            h[i] = (_points[point + 1].Time - _points[point].Time).ToDouble();
            d[i] = (selector(_points[point + 1]) - selector(_points[point])) / h[i];
        }
        if (pointCount == 2)
            return [d[0], d[0]];

        var m = new double[pointCount];
        m[0] = EndpointSlope(h[0], h[1], d[0], d[1]);
        for (var i = 1; i < pointCount - 1; i++)
        {
            if (d[i - 1] == 0.0 || d[i] == 0.0 || Math.Sign(d[i - 1]) != Math.Sign(d[i]))
            {
                m[i] = 0.0;
                continue;
            }
            var w1 = 2.0 * h[i] + h[i - 1];
            var w2 = h[i] + 2.0 * h[i - 1];
            m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i]);
        }
        m[^1] = EndpointSlope(h[^1], h[^2], d[^1], d[^2]);
        return m;
    }

    private static double EndpointSlope(double h0, double h1, double d0, double d1)
    {
        var slope = ((2.0 * h0 + h1) * d0 - h0 * d1) / (h0 + h1);
        if (Math.Sign(slope) != Math.Sign(d0))
            return 0.0;
        if (Math.Sign(d0) != Math.Sign(d1) && Math.Abs(slope) > Math.Abs(3.0 * d0))
            return 3.0 * d0;
        return slope;
    }

    private static double Hermite(double y0, double y1, double m0, double m1,
        double h, double u)
    {
        var u2 = u * u;
        var u3 = u2 * u;
        return (2.0 * u3 - 3.0 * u2 + 1.0) * y0 +
               (u3 - 2.0 * u2 + u) * h * m0 +
               (-2.0 * u3 + 3.0 * u2) * y1 +
               (u3 - u2) * h * m1;
    }

    private static Cubic HermitePolynomial(double y0, double y1, double m0, double m1,
        double h) => new(
        2.0 * y0 - 2.0 * y1 + h * (m0 + m1),
        -3.0 * y0 + 3.0 * y1 - h * (2.0 * m0 + m1),
        h * m0,
        y0);

    private static double Lerp(double left, double right, double progress) =>
        left + (right - left) * progress;

    private static V2PathSample Sample(Point point) => new(point.Center, point.Width);

    private readonly record struct Cubic(double A, double B, double C, double D)
    {
        public bool IsFinite =>
            double.IsFinite(A) && double.IsFinite(B) && double.IsFinite(C) && double.IsFinite(D);

        public double Evaluate(double u) => ((A * u + B) * u + C) * u + D;

        public IEnumerable<double> DerivativeRoots()
        {
            const double epsilon = 1e-15;
            if (Math.Abs(A) <= epsilon)
            {
                if (Math.Abs(B) > epsilon)
                    yield return -C / (2.0 * B);
                yield break;
            }
            var discriminant = 4.0 * B * B - 12.0 * A * C;
            if (discriminant < 0.0)
                yield break;
            var root = Math.Sqrt(discriminant);
            yield return (-2.0 * B - root) / (6.0 * A);
            if (root > 0.0)
                yield return (-2.0 * B + root) / (6.0 * A);
        }
    }
}

/// <summary>Exact Mixer head-relative eighth-bar judgement grid.</summary>
public static class V2MixerTicks
{
    public static BigInteger TickCount(V2PathNote mixer)
    {
        if (mixer.Type != V2NoteType.Mixer)
            throw new ArgumentException("A Mixer path is required.", nameof(mixer));
        var duration = mixer.EndTime - mixer.Time;
        if (duration < ExactBarTime.Zero)
            throw new ArgumentException("Mixer tail precedes its head.", nameof(mixer));
        return BigInteger.Divide(duration.ImproperNumerator * 8, duration.Denominator);
    }

    /// <summary>Returns the last actual eighth-bar tick, or null when the Mixer has only its head.
    /// A non-grid tail does not add a judgement.</summary>
    public static ExactBarTime? LastTick(V2PathNote mixer)
    {
        var count = TickCount(mixer);
        return count.IsZero ? null : mixer.Time + ExactBarTime.FromFraction(count, 8);
    }

    /// <summary>Enumerates k=1..floor(8*(E-H)); the head at k=0 is not returned.</summary>
    public static IEnumerable<ExactBarTime> Enumerate(V2PathNote mixer)
    {
        var count = TickCount(mixer);
        for (var k = BigInteger.One; k <= count; k++)
            yield return mixer.Time + ExactBarTime.FromFraction(k, 8);
    }
}
