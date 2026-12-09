using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;

namespace DynamiteUniverse.Shared.Chart.V3;

/// <summary>Composes the authored path with one whole-note and individual node offset tracks.
/// The first time parameter is the current song position; the second locates material on the path.</summary>
public sealed class V3SustainMotion
{
    private readonly V2PathEvaluator _base;
    private readonly V2BpmTimeline _bpm;
    private readonly double[] _anchors;
    private readonly V3LinearTrack _whole;
    private readonly V3LinearTrack[] _node;

    internal V3SustainMotion(V2PathNote note, V2PathEvaluator evaluator, V2BpmTimeline bpm,
        V3LinearTrack whole, V3LinearTrack[] node)
    {
        _base = evaluator; _bpm = bpm; _whole = whole; _node = node;
        _anchors = note.Nodes.Select(n => n.Time.ToDouble()).Prepend(note.Time.ToDouble()).ToArray();
    }

    internal double OffsetAt(double now, double path)
    {
        var (index, u) = Locate(path);
        return _whole.At(now) + CustomCurveGeometry.Interpolate(_node[index].At(now), _node[index + 1].At(now), u);
    }

    public NoteBounds BoundsAtRuntime(double second) => BoundsAtBar(_bpm.RuntimeBarAt(second));

    internal NoteBounds BoundsAtBar(double bar)
    {
        var source = _base.EvaluateRuntime(bar);
        var center = source.Center + OffsetAt(bar, bar);
        return new(center - source.Width * .5, center + source.Width * .5);
    }

    private (int Index, double Fraction) Locate(double bar)
    {
        var i = Math.Clamp(V3LinearTrack.FirstAfter(_anchors, bar) - 1, 0, _anchors.Length - 2);
        var u = Math.Clamp((bar - _anchors[i]) / (_anchors[i + 1] - _anchors[i]), 0, 1);
        return (i, u);
    }

    /// <summary>Finds every entry, exit, isolated tangent and step of the composed receiver path.
    /// Between cuts the extra offset is quadratic; the base edge is cubic or a single supported
    /// sine easing. In either case its second derivative is monotone on the open cell.</summary>
    internal void AddReceiverBoundaries(double from, double to, double position, double expansion,
        List<double> output, List<double> scratch)
    {
        if (!(from < to)) return;
        scratch.Clear();
        scratch.Add(from); scratch.Add(to);
        _base.AddV3BasisCuts(from, to, scratch);
        _whole.AddInside(from, to, scratch);
        var first = Locate(from).Index;
        for (var i = first; i + 1 < _anchors.Length; i++)
        {
            if (i > first && _anchors[i] >= to) break;
            var a = i == 0 ? from : Math.Max(from, _anchors[i]);
            var b = i + 2 == _anchors.Length ? to : Math.Min(to, _anchors[i + 1]);
            if (a >= b) continue;
            _node[i].AddInside(a, b, scratch);
            _node[i + 1].AddInside(a, b, scratch);
        }
        scratch.Sort();
        for (var i = 1; i < scratch.Count; i++)
        {
            var a = scratch[i - 1]; var b = scratch[i];
            if (a >= b) continue;
            if (a > from) output.Add(a);
            var midpoint = a + (b - a) * .5;
            if (midpoint <= a || midpoint >= b) continue;
            var (index, _) = Locate(midpoint);
            var span = _anchors[index + 1] - _anchors[index];
            var r0 = Math.Clamp((a - _anchors[index]) / span, 0, 1);
            var rd = Math.Clamp((b - _anchors[index]) / span, 0, 1) - r0;
            var w0 = _whole.At(a); var wd = _whole.At(b, before: true) - w0;
            var l0 = _node[index].At(a); var ld = _node[index].At(b, before: true) - l0;
            var h0 = _node[index + 1].At(a); var hd = _node[index + 1].At(b, before: true) - h0;
            var delta = h0 - l0; var slope = hd - ld;
            var c0 = w0 + l0 + r0 * delta - position;
            var c1 = wd + ld + rd * delta + r0 * slope;
            var c2 = rd * slope;
            AddEdgeRoots(_base.GetV3Edge(a, b, -.5), c0 - expansion, c1, c2, a, b, output);
            AddEdgeRoots(_base.GetV3Edge(a, b, +.5), c0 + expansion, c1, c2, a, b, output);
        }
    }

    private static void AddEdgeRoots(V2PathEvaluator.V3Edge basis, double c0, double c1, double c2,
        double from, double to, List<double> output)
    {
        double At(double x, int order) => basis.At(x, order) + (order switch
        {
            0 => (c2 * x + c1) * x + c0,
            1 => 2 * c2 * x + c1,
            _ => 2 * c2,
        });
        Span<double> critical = stackalloc double[3];
        var count = 0;
        if (Root(0, 1, 2) is { } inflection)
        {
            InsertStationary(0, inflection, critical, ref count);
            if (At(inflection, 1) == 0) critical[count++] = inflection;
            InsertStationary(inflection, 1, critical, ref count);
        }
        else if (Root(0, 1, 1) is { } point) critical[count++] = point;

        var left = 0d;
        for (var i = 0; i <= count; i++)
        {
            var right = i == count ? 1d : critical[i];
            if (Root(left, right, 0) is { } root) Add(root);
            // Preserve an isolated tangent in the schedule. The actual bounds sampler makes the
            // membership decision, including at the knot, so this does not widen the play area.
            if (i < count && Math.Abs(At(right, 0)) <= 1e-12) Add(right);
            left = right;
        }
        void Add(double u)
        {
            var t = from + (to - from) * u;
            if (t > from && t < to) output.Add(t);
        }
        double? Root(double a, double b, int derivative)
        {
            var fa = At(a, derivative); var fb = At(b, derivative);
            if (!double.IsFinite(fa) || !double.IsFinite(fb) || fa == 0 || fb == 0 || (fa < 0) == (fb < 0))
                return null;
            for (var n = 0; n < 54; n++)
            {
                var m = a + (b - a) * .5;
                if (m == a || m == b) break;
                var fm = At(m, derivative);
                if (fm == 0) return m;
                if ((fm < 0) == (fa < 0)) a = m; else b = m;
            }
            return a + (b - a) * .5;
        }
        // Keep a copy-free stack schedule; the only roots of the derivative are on either
        // side of the (at most one) second-derivative root.
        void InsertStationary(double a, double b, Span<double> points, ref int length)
        {
            if (Root(a, b, 1) is { } stationary) points[length++] = stationary;
        }
    }
}
