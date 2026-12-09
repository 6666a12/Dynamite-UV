using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Chart.V3;

/// <summary>Signed antiderivative in audio seconds of a product of two bar-linear tracks.
/// Only a local track's varying interval is materialized; its constant tails reuse the global integral.</summary>
internal sealed class V3SpeedIntegral
{
    private readonly V3LinearTrack _global, _local;
    private readonly V2BpmTimeline _bpm;
    private readonly V3SpeedIntegral? _outside;
    private readonly double[] _cuts;
    private readonly Piece[] _pieces;
    private readonly double[] _prefix;

    internal int PieceCount => _pieces.Length;
    private readonly record struct Piece(double Start, double Span, double Seconds, double G0, double G1, double N0, double N1)
    {
        internal double Area(double from, double to)
        {
            if (from == to) return 0;
            var ga = At(G0, G1, from); var gb = At(G0, G1, to);
            var na = At(N0, N1, from); var nb = At(N0, N1, to);
            // Simpson on a quadratic is exact in real arithmetic; endpoint form also handles cancellation at zero crossings.
            return (to - from) * Seconds * (2 * ga * na + gb * na + ga * nb + 2 * gb * nb) / 6;
        }
        private static double At(double a, double b, double u) => a + (b - a) * u;
    }

    internal V3SpeedIntegral(V3LinearTrack global, V3LinearTrack unitOrLocal, V2BpmTimeline bpm,
        double[] tempoBars, V3SpeedIntegral? outside = null, int allowance = V3MotionMap.MaximumCompiledPieces)
    {
        _global = global; _local = unitOrLocal; _bpm = bpm; _outside = outside;
        var candidates = new List<double>();
        if (outside is null)
        {
            if (!global.IsConstant) candidates.AddRange(global.Bars);
            // A constant global rate is integrated directly in seconds (including BPM transitions).
            if (!global.IsConstant) candidates.AddRange(tempoBars);
        }
        else if (!_local.IsConstant)
        {
            var from = _local.Bars[0]; var to = _local.Bars[^1];
            candidates.AddRange(_local.Bars);
            if (!global.IsConstant) global.AddInside(from, to, candidates);
            for (var i = V3LinearTrack.FirstAfter(tempoBars, from); i < tempoBars.Length && tempoBars[i] < to; i++)
                candidates.Add(tempoBars[i]);
        }
        _cuts = candidates.Distinct().Order().ToArray();
        var size = Math.Max(0, _cuts.Length - 1);
        if (size > allowance) throw new FormatException("V3 motion exceeds the combined speed integral budget.");
        _pieces = new Piece[size]; _prefix = new double[size + 1];
        for (var i = 0; i < _pieces.Length; i++)
        {
            var a = _cuts[i]; var b = _cuts[i + 1];
            var span = b - a;
            var sa = bpm.RuntimeSecondsAt(a);
            var sb = bpm.RuntimeSecondsAt(b);
            if (!(span > 0 && sb > sa && double.IsFinite(sa) && double.IsFinite(sb)))
                throw new FormatException("V3 speed cuts must remain distinct in audio time.");
            var seconds = span * (240 / bpm.RuntimeBpmAt(sa + (sb - sa) * .5));
            var piece = new Piece(a, span, seconds, global.At(a), global.At(b, true), _local.At(a), _local.At(b, true));
            _pieces[i] = piece;
            _prefix[i + 1] = _prefix[i] + piece.Area(0, 1);
            if (!double.IsFinite(_prefix[i + 1])) throw new FormatException("V3 integrated distance is not finite.");
        }
    }

    internal double SpeedAt(double audioSecond)
    {
        var bar = _bpm.RuntimeBarAt(audioSecond);
        return _global.At(bar) * _local.At(bar);
    }

    internal double Travel(double from, double to)
    {
        if (from == to) return 0;
        if (from > to) return -Travel(to, from);
        if (_pieces.Length == 0)
            return _outside is null ? (to - from) * _global.First : _outside.Travel(from, to) * _local.First;
        var lo = _bpm.RuntimeBarAt(from); var hi = _bpm.RuntimeBarAt(to);
        var first = _cuts[0]; var last = _cuts[^1];
        if (hi <= first) return Extend(from, to, _global.First, _local.First);
        if (lo >= last) return Extend(from, to, _global.Last, _local.Last);
        var value = 0d;
        if (lo < first)
        {
            value += Extend(from, _bpm.RuntimeSecondsAt(first), _global.First, _local.First);
            lo = first;
        }
        if (hi > last)
        {
            value += Extend(_bpm.RuntimeSecondsAt(last), to, _global.Last, _local.Last);
            hi = last;
        }
        var l = Math.Clamp(V3LinearTrack.FirstAfter(_cuts, lo) - 1, 0, _pieces.Length - 1);
        var r = Math.Clamp(V3LinearTrack.FirstAfter(_cuts, hi) - 1, l, _pieces.Length - 1);
        var a = _pieces[l]; var b = _pieces[r];
        var u = (lo - a.Start) / a.Span;
        var v = (hi - b.Start) / b.Span;
        if (l == r) return value + a.Area(u, v);
        return value + a.Area(u, 1) + (_prefix[r] - _prefix[l + 1]) + b.Area(0, v);
    }

    private double Extend(double a, double b, double global, double local) =>
        (_outside?.Travel(a, b) ?? ((b - a) * global)) * local;

    internal void AddTravelCuts(double from, double to, List<double> output, bool extremaOnly)
    {
        if (!(from < to)) return;
        if (_cuts.Length == 0)
        {
            if (_local.First != 0) _outside?.AddTravelCuts(from, to, output, extremaOnly);
            return;
        }
        var first = _bpm.RuntimeSecondsAt(_cuts[0]);
        var last = _bpm.RuntimeSecondsAt(_cuts[^1]);
        if (_local.First != 0) _outside?.AddTravelCuts(from, Math.Min(to, first), output, extremaOnly);
        if (_local.Last != 0) _outside?.AddTravelCuts(Math.Max(from, last), to, output, extremaOnly);
        var lo = _bpm.RuntimeBarAt(from); var hi = _bpm.RuntimeBarAt(to);
        var begin = Math.Max(0, V3LinearTrack.FirstAfter(_cuts, lo) - 1);
        for (var i = begin; i < _pieces.Length && _cuts[i] <= hi; i++)
        {
            var piece = _pieces[i];
            if (!extremaOnly || i == 0 || IsTurn(_pieces[i - 1], piece)) AddAt(_cuts[i]);
            AddRoot(piece.G0, piece.G1, piece);
            AddRoot(piece.N0, piece.N1, piece);
        }
        if (hi >= _cuts[^1]) AddAt(_cuts[^1]);

        void AddAt(double bar)
        {
            var second = _bpm.RuntimeSecondsAt(bar);
            if (second > from && second < to) output.Add(second);
        }
        void AddRoot(double a, double b, Piece piece)
        {
            if (a != 0 && b != 0 && Math.Sign(a) != Math.Sign(b))
                AddAt(piece.Start + piece.Span * (a / (a - b)));
        }
        static bool IsTurn(Piece a, Piece b) =>
            Math.Sign(a.G1 * a.N1) != Math.Sign(b.G0 * b.N0) || a.G1 == 0 || a.N1 == 0;
    }
}
