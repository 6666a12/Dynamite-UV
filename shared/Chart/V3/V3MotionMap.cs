using System.Runtime.CompilerServices;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Chart.V3;

/// <summary>Chart-relative motion shared by authoring, rendering, and judgement. Seconds on this
/// API refer to the chart's audio clock (the host applies player calibration exactly once).</summary>
public sealed class V3MotionMap
{
    internal const int MaximumCompiledPieces = 262_144;
    private static readonly ConditionalWeakTable<V2RuntimeChartMetadata, V3MotionMap> Cache = new();
    private readonly V2RuntimeChartMetadata _metadata;
    private readonly V3SpeedIntegral _global;
    private readonly Dictionary<int, Motion> _notes;
    private readonly Dictionary<int, (double Head, double Tail)> _holds = [];

    private sealed record Motion(V3SpeedIntegral Speed, V3LinearTrack Position, V3SustainMotion? Sustain);

    public static V3MotionMap? For(V2RuntimeChartMetadata? metadata) =>
        metadata?.SourceChart.FormatVersion == V2Format.MotionVersion
            ? Cache.GetValue(metadata, static item => new(item)) : null;

    private V3MotionMap(V2RuntimeChartMetadata metadata)
    {
        _metadata = metadata;
        var plan = new CompilePlan(metadata.SourceChart, metadata.BpmTimeline, CustomCurve.Compile);
        _global = plan.Global;
        _notes = new();
        foreach (var (_, note) in metadata.SourceChart.AllNotes)
        {
            if (note is V2PathNote { Type: V2NoteType.Hold } hold)
                _holds.Add(metadata.RuntimeIdsBySourceId[note.Id],
                    (metadata.BpmTimeline.ToSeconds(hold.Time), metadata.BpmTimeline.ToSeconds(hold.EndTime)));
            if (note.SpeedKeys.Count == 0 && note.PositionKeys.Count == 0 &&
                note is not V2PathNote { HeadPositionKeys.Count: > 0 } &&
                (note is not V2PathNote pathWithoutHead || !pathWithoutHead.Nodes.Any(n => n.PositionKeys.Count > 0)))
                continue;
            var id = metadata.RuntimeIdsBySourceId[note.Id];
            var tracks = plan.Compile(note);
            var sustain = note is V2PathNote path && tracks.Nodes is not null
                ? new V3SustainMotion(path, metadata.PathsByRuntimeHeadId[id], metadata.BpmTimeline,
                    tracks.Position, tracks.Nodes) : null;
            _notes.Add(id, new(tracks.Speed, tracks.Position, sustain));
        }
    }

    /// <summary>The raw signed integral before screen/side/player scaling. Null resolves global Scroll alone.</summary>
    public double Travel(Note? note, double from, double to) => (ForNote(note)?.Speed ?? _global).Travel(from, to);

    public double SpeedAt(Note? note, double second) => (ForNote(note)?.Speed ?? _global).SpeedAt(second);

    public V3HoldProjection? HoldProjection(Note note, double now)
    {
        if (note.V2Metadata is not { SourceType: V2NoteType.Hold } source ||
            !_metadata.RuntimeIdsBySourceId.TryGetValue(source.ParentSourceId, out var head) ||
            !_holds.TryGetValue(head, out var times)) return null;
        return HoldProjection(note, now, times.Head, times.Tail);
    }

    public V3HoldProjection HoldProjection(Note? note, double now, double headSecond, double tailSecond)
    {
        var start = Math.Clamp(now, headSecond, tailSecond);
        return new(start, tailSecond, now < headSecond ? Travel(note, now, headSecond) : 0,
            Math.Max(0, Travel(note, start, tailSecond)));
    }

    /// <summary>Append strictly interior knots and zero crossings in audio seconds. Caller sorts/deduplicates.
    /// The extrema-only overload avoids emitting ordinary approximation knots for body visibility.</summary>
    public void AddTravelCuts(Note? note, double from, double to, List<double> output) =>
        AddTravelCuts(note, from, to, output, false);

    public void AddTravelCuts(Note? note, double from, double to, List<double> output, bool extremaOnly) =>
        (ForNote(note)?.Speed ?? _global).AddTravelCuts(from, to, output, extremaOnly);

    public double PositionOffset(Note note, double second) =>
        PositionOffsetAtBar(note, second, note.V2Metadata?.ExactTime.ToDouble() ?? note.BarTime);

    public double PositionOffset(Note note, double second, double sourceSecond) =>
        PositionOffsetAtBar(note, second, _metadata.BpmTimeline.RuntimeBarAt(sourceSecond));

    private double PositionOffsetAtBar(Note note, double second, double sourceBar)
    {
        if (ForNote(note) is not { } motion) return 0;
        var bar = _metadata.BpmTimeline.RuntimeBarAt(second);
        return motion.Sustain?.OffsetAt(bar, sourceBar) ?? motion.Position.At(bar);
    }

    public V3SustainMotion? SustainFor(int headRuntimeId) => _notes.GetValueOrDefault(headRuntimeId)?.Sustain;

    private Motion? ForNote(Note? note)
    {
        if (note is null) return null;
        if (_notes.TryGetValue(note.Id, out var own)) return own;
        if (note.V2Metadata is { IsPathNode: true } source &&
            _metadata.RuntimeIdsBySourceId.TryGetValue(source.ParentSourceId, out var parent))
            return _notes.GetValueOrDefault(parent);
        return null;
    }

    internal static void ValidateBudget(V2Chart chart, Func<string, CustomCurve> compile)
    {
        var plan = new CompilePlan(chart, new V2BpmTimeline(chart.Bpms, chart.AudioOffsetSec), compile);
        foreach (var (_, note) in chart.AllNotes)
        {
            if (note.SpeedKeys.Count > 0 || note.PositionKeys.Count > 0 ||
                note is V2PathNote path && (path.HeadPositionKeys.Count > 0 || path.Nodes.Any(n => n.PositionKeys.Count > 0)))
                plan.Compile(note);
        }
    }

    private sealed class CompilePlan
    {
        private readonly V2BpmTimeline _bpm;
        private readonly Func<string, CustomCurve> _compile;
        private readonly double[] _tempos;
        private readonly V3LinearTrack _global;
        private readonly V3LinearTrack _unit;
        private readonly V3LinearTrack _zero;
        private int _remaining = MaximumCompiledPieces;
        internal V3SpeedIntegral Global { get; }

        internal CompilePlan(V2Chart chart, V2BpmTimeline bpm, Func<string, CustomCurve> compile)
        {
            _bpm = bpm; _compile = compile;
            _tempos = chart.Bpms.Select(e => e.Time.ToDouble()).ToArray();
            if (_tempos.Where((value, i) => i > 0 && value <= _tempos[i - 1]).Any())
                throw new FormatException("V3 BPM events must stay distinct at runtime precision.");
            _unit = V3LinearTrack.Anchored([], ExactBarTime.Zero, 1, compile);
            _zero = V3LinearTrack.Anchored([], ExactBarTime.Zero, 0, compile);
            _global = V3LinearTrack.Global(chart.ScrollSpeeds, compile);
            Charge(_global.Bars.Length - 1);
            Global = new(_global, _unit, bpm, _tempos, allowance: _remaining);
            Charge(Global.PieceCount);
        }

        internal (V3SpeedIntegral Speed, V3LinearTrack Position, V3LinearTrack[]? Nodes) Compile(V2Note note)
        {
            var speed = Global;
            if (note.SpeedKeys.Count > 0)
            {
                var local = Track(note.SpeedKeys, note.Time, 1);
                if (!local.IsConstant || local.First != 1)
                {
                    speed = new(_global, local, _bpm, _tempos, Global, _remaining);
                    Charge(speed.PieceCount);
                }
            }
            var position = Track(note.PositionKeys, note.Time);
            V3LinearTrack[]? nodes = null;
            if (note is V2PathNote path && (path.PositionKeys.Count > 0 || path.HeadPositionKeys.Count > 0 ||
                path.Nodes.Any(node => node.PositionKeys.Count > 0)))
            {
                nodes = new V3LinearTrack[path.Nodes.Count + 1];
                nodes[0] = Track(path.HeadPositionKeys, note.Time);
                for (var i = 0; i < path.Nodes.Count; i++)
                    nodes[i + 1] = Track(path.Nodes[i].PositionKeys, path.Nodes[i].Time);
            }
            return (speed, position, nodes);
        }

        private V3LinearTrack Track(IReadOnlyList<V3MotionKey> keys, ExactBarTime anchor, double fallback = 0)
        {
            if (keys.Count == 0) return fallback == 0 ? _zero : _unit;
            var track = V3LinearTrack.Anchored(keys, anchor, fallback, _compile);
            Charge(track.Bars.Length);
            return track;
        }

        private void Charge(int pieces)
        {
            _remaining -= pieces;
            if (_remaining < 0) throw new FormatException("V3 motion exceeds the compiled piece budget.");
        }
    }
}
