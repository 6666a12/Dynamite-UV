using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;
using G = DynamiteUniverse.Shared.Chart.GameplayStageGeometry;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>The entire clipping Control, expressed in renderer-local coordinates (including the
/// letterbox). The origin supplied by the host already includes its actual pan and stage offset.</summary>
public readonly record struct EditorStaticViewport(double Left, double Top, double Right, double Bottom)
{
    public static EditorStaticViewport Unbounded => new(double.NegativeInfinity, double.NegativeInfinity,
        double.PositiveInfinity, double.PositiveInfinity);

    public static EditorStaticViewport FromControl(float width, float height, float originX, float originY, float scale,
        float screenPixelsPerControlUnit = 1)
    {
        if (!(width > 0 && height > 0 && scale > 0 && screenPixelsPerControlUnit > 0) || !float.IsFinite(scale) ||
            !float.IsFinite(originX) || !float.IsFinite(originY) || !float.IsFinite(width) || !float.IsFinite(height) ||
            !float.IsFinite(screenPixelsPerControlUnit)) return Unbounded;
        // Leave at least four real pixels for raster edges/AA at a downscaled window, as well
        // as float transform roundoff after a large pan. Never narrow the logical 4-unit slack.
        var border = 4d / Math.Min(1, screenPixelsPerControlUnit) +
            1e-6 * (Math.Abs((double)originX) + Math.Abs((double)originY) + width + height);
        return new((-originX - border) / scale, (-originY - border) / scale,
            ((double)width - originX + border) / scale, ((double)height - originY + border) / scale);
    }

    internal bool MightDraw(Track track, float a, float b, double reach, bool segment)
    {
        // Use the renderer's *forward* float projection. No inverse-time solve, assumption that
        // rates are equal, or test that requires an endpoint/centre to be inside the rectangle.
        float Axis(float remaining)
        {
            var p = G.PositionAt(track, 0, remaining);
            return track == Track.Center ? p.Y : p.X;
        }
        float x = Axis(a), y = Axis(b);
        if (!float.IsFinite(x) || !float.IsFinite(y) || !double.IsFinite(reach)) return true;
        float lo = Math.Min(x, y), hi = Math.Max(x, y);
        // The renderer clips a segment to the judgement rail. Keep straddlers even on a huge
        // pan: its existing float interpolation, not the broad phase, decides the final polygon.
        if (segment && lo <= Axis(0) && Axis(0) <= hi) return true;
        return track == Track.Center ? !(hi + reach < Top || lo - reach > Bottom)
            : !(hi + reach < Left || lo - reach > Right);
    }
}

public readonly record struct EditorStaticPoint(Note Note, float Remaining);
public readonly record struct EditorStaticSegment(EditorStaticPoint From, EditorStaticPoint To);

/// <summary>Display-only working set. A new adapted snapshot invalidates the CPU index, but
/// does not build it while Auto owns the screen. Neither this set nor its index is an edit model.</summary>
public sealed class EditorStaticStagePlan
{
    private IReadOnlyList<Note> _notes = [];
    private V2RuntimeChartMetadata? _metadata;
    private Index? _index;
    private V3MotionMap? _motion;
    private readonly V3EditorStaticSustain _v3Sustain = new();
    private (EditorStaticViewport View, double Second, double Player) _last;
    private readonly List<EditorStaticPoint> _bodies = [];
    private readonly List<EditorStaticSegment> _links = [];
    public IReadOnlyList<EditorStaticPoint> Bodies => _bodies;
    public IReadOnlyList<EditorStaticSegment> Links => _links;
    public int IndexBuilds { get; private set; }
    public int EntriesTested { get; private set; }
    public int BlockCount => _index?.Blocks.Count ?? 0;

    public void SetSource(IReadOnlyList<Note> notes, V2RuntimeChartMetadata metadata)
    {
        _notes = notes;
        _metadata = metadata;
        _index = null;
        _motion = V3MotionMap.For(metadata);
    }

    /// <returns>True only when the host needs to reconcile its retained visuals.</returns>
    public bool Refresh(bool visible, EditorStaticViewport view, double second, double player)
    {
        if (!visible || _metadata is null) return false;
        if (_index is not null && _last == (view, second, player)) return false;
        if (_index is null) { _index = new(_notes, _metadata); IndexBuilds++; }
        _last = (view, second, player);
        _bodies.Clear();
        _links.Clear();
        EntriesTested = 0;
        foreach (var block in _index.Blocks)
        {
            if (_motion is null && !block.MightDraw(view, second, player)) continue;
            for (int i = block.Start; i < block.End; i++)
            {
                EntriesTested++;
                ref readonly var e = ref _index.Points[i];
                if (_motion is { } motion)
                {
                    if (e.Body && e.Note.Second >= second)
                    {
                        var remaining = (float)V3EditorStageProjection.Distance(motion, e.Note, e.Note.Second, second, player);
                        if (remaining >= -e.Reach && view.MightDraw(e.Note.Track, remaining, remaining, e.Reach, false))
                            _bodies.Add(new(V3EditorStageProjection.DisplayAt(e.Note, motion, second), remaining));
                    }
                    if (e.Next >= 0) _v3Sustain.Add(e.Note, _index.Points[e.Next].Note, motion, _metadata, view, second, player, _links);
                    continue;
                }
                var from = e.Project(second, player);
                if (e.Body && view.MightDraw(e.Note.Track, from.Remaining, from.Remaining, e.Reach, false))
                    _bodies.Add(from);
                if (e.Next < 0) continue;
                var to = _index.Points[e.Next].Project(second, player);
                if (e.Note.Track != to.Note.Track || view.MightDraw(e.Note.Track, from.Remaining, to.Remaining, LinkReach, true))
                    _links.Add(new(from, to));
            }
        }
        return true;
    }

    // Link width is entirely transverse (even for overscan Holds); only the anti-aliased
    // three-pixel outline extends in the travel direction. No transverse culling is performed.
    private const double LinkReach = 4;
    private readonly record struct Entry(Note Note, double Scroll, int Next, bool Body, double Reach)
    {
        public double Multiplier => Note.V2Metadata?.ScrollSpeedMultiplier ?? 1;
        public EditorStaticPoint Project(double second, double player) => new(Note, (float)VisualScrollMath.DistancePixels(
            Note.Second, second, G.BaseFallSpeedPx, Scroll, player, Multiplier));
    }

    private sealed class Index
    {
        public readonly Entry[] Points;
        public readonly List<Block> Blocks = [];
        public Index(IReadOnlyList<Note> notes, V2RuntimeChartMetadata metadata)
        {
            var byId = new Dictionary<int, int>(notes.Count);
            for (int i = 0; i < notes.Count; i++) byId.Add(notes[i].Id, i);
            Points = new Entry[notes.Count];
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                int next = n.Type is NoteType.HoldHead or NoteType.HoldNode or NoteType.MixerHead or NoteType.MixerNode
                    && n.SubNoteId >= 0 ? byId.GetValueOrDefault(n.SubNoteId, -1) : -1;
                bool body = n.V2Metadata is not { } source || metadata.RuntimeIdsBySourceId.ContainsKey(source.SourceId);
                // Sum of both half-sizes of the actual rotated quad is conservative even for
                // unbounded note width. NoteView's mesh pad is <=130 per side; BarLine has no pad.
                double reach = Math.Max(13, (float)n.Width * G.CenterUnitPx * .5d) + 13 + 2 * 130 + 4;
                Points[i] = new(n, metadata.ScrollMap.RuntimeSpeedAt(n.BarTime), next, body, reach);
            }
            // Adapted flat arrays are already ordered by track/time. Blocks keep that exact
            // painter order; including BOTH ends of every outgoing edge also handles long spans.
            for (int start = 0; start < Points.Length;)
            {
                var b = new Block(start, Points[start].Note.Track);
                do
                {
                    ref readonly var p = ref Points[b.End++];
                    b.Include(p, p.Body ? p.Reach : LinkReach);
                    if (p.Next >= 0) { b.Links = true; b.Include(Points[p.Next], LinkReach); }
                } while (b.End < Points.Length && b.End - start < 64 && Points[b.End].Note.Track == b.Track);
                Blocks.Add(b);
                start = b.End;
            }
        }
    }

    private struct Block(int start, Track track)
    {
        public readonly int Start = start;
        public int End = start;
        public readonly Track Track = track;
        public bool Links;
        private double _first = double.PositiveInfinity, _last = double.NegativeInfinity;
        private double _minScroll = double.PositiveInfinity, _maxScroll, _minMult = double.PositiveInfinity, _maxMult;
        private double _reach;
        private bool _unbounded;

        public void Include(Entry p, double reach)
        {
            _first = Math.Min(_first, p.Note.Second); _last = Math.Max(_last, p.Note.Second);
            _minScroll = Math.Min(_minScroll, p.Scroll); _maxScroll = Math.Max(_maxScroll, p.Scroll);
            _minMult = Math.Min(_minMult, p.Multiplier); _maxMult = Math.Max(_maxMult, p.Multiplier);
            _reach = Math.Max(_reach, reach);
            _unbounded |= p.Note.Track != Track || !(p.Scroll > 0 && p.Multiplier > 0);
        }

        public readonly bool MightDraw(EditorStaticViewport view, double now, double player)
        {
            if (_unbounded || !(player > 0)) return true;
            // Outward interval arithmetic on the exact forward equation, including the sign of
            // (note.Second - now). Factors stay separate to match the renderer's multiplication order.
            var lo = VisualScrollMath.DistancePixels(_first, now, G.BaseFallSpeedPx,
                _first < now ? _maxScroll : _minScroll, player, _first < now ? _maxMult : _minMult);
            var hi = VisualScrollMath.DistancePixels(_last, now, G.BaseFallSpeedPx,
                _last < now ? _minScroll : _maxScroll, player, _last < now ? _minMult : _maxMult);
            return view.MightDraw(Track, (float)lo, (float)hi, _reach, Links);
        }
    }
}
