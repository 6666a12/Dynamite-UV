using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Read-only drawing data: projection can round to DIP, but never loses the source entity or exact bar.</summary>
internal sealed record TimelineRhythmNode(TimelineTarget Target, bool Judge, bool Tail)
{
    internal double Bar { get; } = Target.Time.ToDouble();
}

internal sealed record TimelineRhythmNote(TimelineTarget Target, ExactBarTime EndTime, EditorTrack Track,
    V2NoteType Type, TimelineRhythmNode[] Nodes, ExactBarTime? PositionLastOffset)
{
    internal ExactBarTime Time => Target.Time;
    internal double Start { get; } = Target.Time.ToDouble();
    internal double End { get; } = EndTime.ToDouble();
    internal IReadOnlyList<double> Judgements { get; } = Nodes.Where(n => n.Judge && !n.Tail).Select(n => n.Bar).ToArray();
}

internal sealed class TimelineRhythmData
{
    private readonly record struct Row(EditableNote Source, long Revision, TimelineRhythmNote Rhythm);
    private readonly Row[]? _order;
    private readonly long _mutationVersion;
    private readonly EditableChart _source;
    private readonly TimelineRhythmNote[][] _tracks;
    private readonly Dictionary<EditorEntityKey, TimelineRhythmNote> _notes = [];
    private readonly Dictionary<(EditorEntityKey Note, V3EditorMotionTrack Track, EditorEntityKey? Node), TimelineEventLane> _motion = [];
    private readonly Dictionary<(EditorEntityKey Note, V3EditorMotionTrack Track, EditorEntityKey? Node), TimelineEventLane> _emptyMotion = [];
    internal EditorEntityKey ChartKey { get; }
    internal int Format { get; }
    internal TimelineEventLane Scroll { get; }
    internal IReadOnlyList<double> AllHits { get; }
    internal double LastBar { get; }
    internal IReadOnlyList<TimelineRhythmNote> ForTrack(EditorTrack track) => _tracks[(int)track];
    internal TimelineRhythmNote? FindNote(EditorEntityKey? key) => key is { } id ? _notes.GetValueOrDefault(id) : null;
    internal TimelineEventLane? Motion(EditorEntityKey? note, V3EditorMotionTrack track, EditorEntityKey? node = null)
    {
        if (Format != V2Format.MotionVersion || note is not { } id || FindNote(id) is not { } source) return null;
        var identity = (id, track, node);
        if (_motion.TryGetValue(identity, out var saved) || _emptyMotion.TryGetValue(identity, out saved)) return saved;
        var anchor = source.Time;
        ExactBarTime? last = ExactBarTime.Zero;
        string? nodeId = null;
        switch (track)
        {
            case V3EditorMotionTrack.Speed: last = null; break;
            case V3EditorMotionTrack.Position: last = source.EndTime - source.Time; break;
            case V3EditorMotionTrack.HeadPosition when IsPath(source.Type): break;
            case V3EditorMotionTrack.NodePosition when source.Nodes.FirstOrDefault(item => item.Target.NodeKey == node) is { } pathNode:
                anchor = pathNode.Target.Time; nodeId = pathNode.Target.NodeId; break;
            default: return null;
        }
        if (_emptyMotion.Count >= 16) _emptyMotion.Clear();
        var scope = new TimelineTarget(TimelineTargetKind.Motion, ChartKey, anchor, id, node, MotionTrack: track,
            NoteId: source.Target.NoteId, NodeId: nodeId);
        return _emptyMotion[identity] = new(scope, anchor, last, track == V3EditorMotionTrack.Speed ? 1 : 0, [], []);
    }

    private static bool Matches(TimelineRhythmNote saved, EditableNote note)
    {
        if (saved.Track != note.Track || saved.Type != note.Type || saved.Target.NoteId != note.Id ||
            saved.Time != note.Time || saved.Nodes.Length != note.Nodes.Count ||
            saved.PositionLastOffset != note.PositionKeys.LastOrDefault()?.Offset) return false;
        for (var i = 0; i < saved.Nodes.Length; i++)
        {
            var node = note.Nodes[i];
            var old = saved.Nodes[i];
            if (old.Target.NodeKey != node.Key || old.Target.NodeId != node.Id || old.Target.Time != node.Time ||
                old.Judge != (note.Type == V2NoteType.Hold && node.Judge == true)) return false;
        }
        return true;
    }

    private TimelineRhythmNote MakeNote(EditableNote note, ExactBarTime end)
    {
        var head = new TimelineTarget(TimelineTargetKind.Note, ChartKey, note.Time, note.Key, NoteId: note.Id);
        var nodes = note.Nodes.Select((node, i) => new TimelineRhythmNode(new(TimelineTargetKind.PathNode,
            ChartKey, node.Time, note.Key, node.Key, NoteId: note.Id, NodeId: node.Id),
            note.Type == V2NoteType.Hold && node.Judge == true, i + 1 == note.Nodes.Count)).ToArray();
        return new(head, end, note.Track, note.Type, nodes, note.PositionKeys.LastOrDefault()?.Offset);
    }

    // Recognize one changed row in the same editable order. A new wrapper still goes through
    // TimelineView.Rhythm so capture cancellation and draft conflict detection always run.
    private static bool SingleChange(EditableChart chart, Row[] rows, out int changed)
    {
        changed = -1;
        if (rows.Length != chart.Notes.Count) return false;
        for (var i = 0; i < rows.Length; ++i)
        {
            ref readonly var row = ref rows[i];
            var note = chart.Notes[i];
            if (row.Source != note || note.Key != row.Rhythm.Target.NoteKey ||
                note.Track != row.Rhythm.Track || note.Type == V2NoteType.BarLine) return false;
            if (note.Revision == row.Revision && note.Nodes.Count == 0 && row.Rhythm.Nodes.Length == 0 &&
                note.PositionKeys is V3MotionKey[] { Length: 0 }) continue;
            if (Matches(row.Rhythm, note)) continue;
            if (changed >= 0) return false;
            changed = i;
        }
        return true;
    }

    private static TimelineRhythmNote[] Replace(TimelineRhythmNote[] old, TimelineRhythmNote before,
        TimelineRhythmNote after, Row[] order, int index)
    {
        var track = (TimelineRhythmNote[])old.Clone();
        var from = Array.FindIndex(track, item => ReferenceEquals(item, before));
        var to = from;
        if (before.Time != after.Time)
        {
            // Match stable OrderBy(time) even when the changed note joins an existing chord.
            var end = track.Length;
            to = 0;
            while (to < end)
            {
                var mid = to + (end - to) / 2;
                if (track[mid].Time < after.Time) to = mid + 1;
                else end = mid;
            }
            var chord = to < track.Length && track[to].Time == after.Time;
            if (to > from) --to;
            if (chord)
                for (var i = 0; i < index; ++i)
                    if (order[i].Rhythm.Track == after.Track && order[i].Rhythm.Time == after.Time) ++to;
        }
        Move(track, from, to, after);
        return track;
    }

    private static void Move<T>(T[] values, int from, int to, T next)
    {
        if (from < to) Array.Copy(values, from + 1, values, from, to - from);
        if (from > to) Array.Copy(values, to, values, to + 1, from - to);
        values[to] = next;
    }

    internal TimelineRhythmData(EditableChart chart, TimelineRhythmData? previous = null)
    {
        ChartKey = chart.Key;
        Format = chart.FormatVersion;
        _source = chart;
        _mutationVersion = chart.MutationVersion;
        if (previous?.ChartKey != ChartKey || previous.Format != Format) previous = null;
        var scroll = chart.ScrollSpeeds.OrderBy(item => item.Time).Select(item => new TimelineEventPoint(
            new(TimelineTargetKind.Scroll, ChartKey, item.Time, ScrollKey: item.Key),
            new(item.Value, item.CurveToNext, item.CustomExpr))).ToArray();
        Scroll = new(new(TimelineTargetKind.Scroll, ChartKey, ExactBarTime.Zero), ExactBarTime.Zero, null, 1, scroll);
        LastBar = Math.Max(0, scroll.LastOrDefault()?.Bar ?? 0);
        bool SameScroll() => previous is not null && previous.Scroll.Points.SequenceEqual(scroll);
        if (previous is not null && previous._order is { } unchanged && chart.MutationTrackingAttached &&
            chart.MutationVersion == previous._mutationVersion &&
            !chart.StructuralMutation && !previous._source.Notes.Exists(n => n.Type == V2NoteType.BarLine) &&
            !chart.Notes.Exists(n => n.Type == V2NoteType.BarLine) && SameScroll())
        {
            _order = unchanged;
            _notes = previous._notes;
            _tracks = previous._tracks;
            AllHits = previous.AllHits;
            LastBar = previous.LastBar;
            return;
        }
        if (previous is not null && previous._order is { } directOrder && !chart.StructuralMutation &&
            chart.LastMutatedNote is { } changedNote && chart.FindNoteIndex(changedNote) is var changedIndex && changedIndex >= 0 &&
            previous._source.Notes.Count == chart.Notes.Count && !chart.Notes.Exists(n => n.Type == V2NoteType.BarLine) &&
            SameScroll() && previous.FindNote(changedNote.Key) is { } oldNote &&
            ReferenceEquals(directOrder[changedIndex].Source, changedNote))
        {
            var end = IsPath(changedNote.Type) && changedNote.Nodes.Count != 0 ? changedNote.Nodes[^1].Time : changedNote.Time;
            var next = MakeNote(changedNote, end);
            var changedRows = (Row[])directOrder.Clone();
            changedRows[changedIndex] = new(changedNote, changedNote.Revision, next);
            _order = changedRows;
            _notes = new(previous._notes) { [changedNote.Key] = next };
            _tracks = (TimelineRhythmNote[][])previous._tracks.Clone();
            var oldTrack = (int)oldNote.Track;
            var track = (int)changedNote.Track;
            if (oldTrack == track)
                _tracks[track] = Replace(_tracks[track], oldNote, next, directOrder, changedIndex);
            else
            {
                var source = _tracks[oldTrack];
                var from = Array.FindIndex(source, item => ReferenceEquals(item, oldNote));
                if (from < 0) throw new InvalidOperationException("Timeline source row was lost.");
                var shortened = new TimelineRhythmNote[source.Length - 1];
                Array.Copy(source, 0, shortened, 0, from);
                Array.Copy(source, from + 1, shortened, from, source.Length - from - 1);
                _tracks[oldTrack] = shortened;
                var destination = _tracks[track];
                var to = 0;
                while (to < destination.Length && destination[to].Time < next.Time) ++to;
                for (var i = 0; i < changedIndex; ++i)
                    if (directOrder[i].Rhythm.Track == changedNote.Track && directOrder[i].Rhythm.Time == next.Time) ++to;
                var expanded = new TimelineRhythmNote[destination.Length + 1];
                Array.Copy(destination, 0, expanded, 0, to);
                expanded[to] = next;
                Array.Copy(destination, to, expanded, to + 1, destination.Length - to);
                _tracks[track] = expanded;
            }
            if (oldNote.Start != next.Start)
            {
                var hits = previous.AllHits.ToArray();
                var from = Array.BinarySearch(hits, oldNote.Start);
                var to = Array.BinarySearch(hits, next.Start);
                if (to < 0) to = ~to;
                Move(hits, from, to > from ? to - 1 : to, next.Start);
                AllHits = hits;
            }
            else AllHits = previous.AllHits;
            foreach (var row in _order) LastBar = Math.Max(LastBar, row.Rhythm.End);
            return;
        }
        if (previous is not null && previous._order is { } scannedOrder && SingleChange(chart, scannedOrder, out var changed))
        {
            _order = scannedOrder;
            _notes = previous._notes;
            _tracks = previous._tracks;
            AllHits = previous.AllHits;
            if (changed >= 0)
            {
                var note = chart.Notes[changed];
                var old = scannedOrder[changed].Rhythm;
                var end = IsPath(note.Type) && note.Nodes.Count != 0 ? note.Nodes[^1].Time : note.Time;
                var next = MakeNote(note, end);
                _order = (Row[])scannedOrder.Clone();
                _order[changed] = new(note, note.Revision, next);
                _notes = new(previous._notes) { [note.Key] = next };
                _tracks = (TimelineRhythmNote[][])previous._tracks.Clone();
                var oldTrack = (int)old.Track;
                var track = (int)note.Track;
                if (oldTrack == track)
                    _tracks[track] = Replace(_tracks[track], old, next, scannedOrder, changed);
                else
                {
                    var source = _tracks[oldTrack];
                    var from = Array.FindIndex(source, item => ReferenceEquals(item, old));
                    if (from < 0) throw new InvalidOperationException("Timeline source row was lost.");
                    var shortened = new TimelineRhythmNote[source.Length - 1];
                    Array.Copy(source, 0, shortened, 0, from);
                    Array.Copy(source, from + 1, shortened, from, source.Length - from - 1);
                    _tracks[oldTrack] = shortened;
                    var destination = _tracks[track];
                    var to = 0;
                    while (to < destination.Length && destination[to].Time < next.Time) ++to;
                    for (var i = 0; i < changed; ++i)
                        if (scannedOrder[i].Rhythm.Track == note.Track && scannedOrder[i].Rhythm.Time == next.Time) ++to;
                    var expanded = new TimelineRhythmNote[destination.Length + 1];
                    Array.Copy(destination, 0, expanded, 0, to);
                    expanded[to] = next;
                    Array.Copy(destination, to, expanded, to + 1, destination.Length - to);
                    _tracks[track] = expanded;
                }
                if (old.Start != next.Start)
                {
                    var hits = previous.AllHits.ToArray();
                    var from = Array.BinarySearch(hits, old.Start);
                    var to = Array.BinarySearch(hits, next.Start);
                    if (to < 0) to = ~to;
                    Move(hits, from, to > from ? to - 1 : to, next.Start);
                    AllHits = hits;
                }
            }
            foreach (var item in _order) LastBar = Math.Max(LastBar, item.Rhythm.End);
            return;
        }
        // Motion lanes and display-only BarLines have additional extent/anchor rules.
        if (Format == V2Format.FormatVersion && !chart.Notes.Exists(n => n.Type == V2NoteType.BarLine))
            _order = new Row[chart.Notes.Count];
        var tracks = new List<TimelineRhythmNote>[] { [], [], [] };
        foreach (var note in chart.Notes)
        {
            var sustain = IsPath(note.Type);
            var end = sustain && note.Nodes.Count != 0 ? note.Nodes[^1].Time : note.Time;
            LastBar = Math.Max(LastBar, end.ToDouble());
            if (note.Type == V2NoteType.BarLine) continue; // Display-only; never part of the played onset density.
            var rhythm = previous?.FindNote(note.Key);
            if (rhythm is null || !Matches(rhythm, note)) rhythm = MakeNote(note, end);
            if (_order is not null) _order[_notes.Count] = new(note, note.Revision, rhythm);
            tracks[(int)note.Track].Add(rhythm);
            _notes.Add(note.Key, rhythm);
            if (Format != V2Format.MotionVersion) continue;
            LastBar = Math.Max(LastBar, AddMotion(note, V3EditorMotionTrack.Speed)?.Points.LastOrDefault()?.Bar ?? 0);
            AddMotion(note, V3EditorMotionTrack.Position);
            if (!sustain) continue;
            AddMotion(note, V3EditorMotionTrack.HeadPosition);
            foreach (var node in note.Nodes) AddMotion(note, V3EditorMotionTrack.NodePosition, node);
        }
        _tracks = tracks.Select((t, i) =>
        {
            var old = previous?._tracks[i];
            if (old is not null && old.Length == t.Count && t.SequenceEqual(old, ReferenceEqualityComparer.Instance)) return old;
            var sorted = t.OrderBy(n => n.Time).ToArray();
            return old is not null && sorted.SequenceEqual(old, ReferenceEqualityComparer.Instance) ? old : sorted;
        }).ToArray();
        AllHits = previous is not null && _tracks.SequenceEqual(previous._tracks)
            ? previous.AllHits : _tracks.SelectMany(t => t).Select(n => n.Start).Order().ToArray();
        chart.ClearStructuralMutation();
    }

    private TimelineEventLane? AddMotion(EditableNote note, V3EditorMotionTrack track, EditablePathNode? node = null)
    {
        if (!MotionSource(note, track, node?.Key, out var anchor, out var last, out var keys, node) || keys.Count == 0) return null;
        var scope = new TimelineTarget(TimelineTargetKind.Motion, ChartKey, anchor, note.Key, node?.Key,
            MotionTrack: track, NoteId: note.Id, NodeId: node?.Id);
        var samples = keys.ToArray();
        var result = new TimelineEventLane(scope, anchor, last, track == V3EditorMotionTrack.Speed ? 1 : 0,
            samples.Select(key => new TimelineEventPoint(scope with { Offset = key.Offset, Time = anchor + key.Offset },
                new(key.Value, key.CurveToNext, key.CustomExpr))).ToArray(), samples);
        _motion.Add((note.Key, track, node?.Key), result);
        return result;
    }

    internal static bool MotionSource(EditableNote note, V3EditorMotionTrack track, EditorEntityKey? nodeKey,
        out ExactBarTime anchor, out ExactBarTime? last, out IReadOnlyList<V3MotionKey> keys, EditablePathNode? resolvedNode = null)
    {
        anchor = note.Time; last = ExactBarTime.Zero; keys = [];
        switch (track)
        {
            case V3EditorMotionTrack.Speed:
                last = null; keys = note.SpeedKeys; return true;
            case V3EditorMotionTrack.Position:
                last = note.Nodes.Count == 0 ? ExactBarTime.Zero : note.Nodes[^1].Time - note.Time;
                keys = note.PositionKeys; return true;
            case V3EditorMotionTrack.HeadPosition when IsPath(note.Type):
                keys = note.HeadPositionKeys; return true;
            case V3EditorMotionTrack.NodePosition when (resolvedNode ?? note.Nodes.Find(n => n.Key == nodeKey)) is { } node:
                anchor = node.Time; keys = node.PositionKeys; return true;
            default: return false;
        }
    }

    private static bool IsPath(V2NoteType type) => type is V2NoteType.Hold or V2NoteType.Mixer;
}

internal readonly record struct TimelineSeekTarget(double Bar, ExactBarTime? Anchor);

/// <summary>Maps the current recording's length to the current difficulty's bars. The stage supplies
/// its decoded duration; the shell never opens or decodes the media on the UI thread.</summary>
internal sealed class WorkbenchTimeline(TimelineView view)
{
    private V2BpmTimeline? _tempo;
    private double _duration;
    private EditableChart? _chart;
    private string? _audioPath;

    public void Refresh(EditableChart? chart)
    {
        if (!ReferenceEquals(_chart, chart)) _duration = 0;
        _chart = chart;
        view.Rhythm = chart is null ? null : new TimelineRhythmData(chart, view.Rhythm);
        RefreshTiming(chart);
    }
    public void RefreshTiming(EditableChart? chart)
    {
        _tempo = chart is null ? null : new V2BpmTimeline(chart.Bpms.Select(b => new V2BpmEvent(b.Time, b.Bpm)).OrderBy(b => b.Time).ToArray(), chart.AudioOffsetSec);
        UpdateExtent();
    }
    public void SetAudioSource(string? path)
    {
        if (_audioPath == path) return;
        _audioPath = path; _duration = 0; UpdateExtent();
    }
    public void SetAudioDuration(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || _duration == seconds) return;
        _duration = seconds; UpdateExtent();
    }
    private void UpdateExtent()
    {
        var last = view.Rhythm?.LastBar ?? 0;
        view.MaximumBar = _duration > 0 && _tempo is not null
            ? Math.Max(last, _tempo.RuntimeBarAt(_duration)) : Math.Max(32, Math.Ceiling(last + 4));
    }
    public TimelineSeekTarget ResolveSeek(double bar, int? grid, ExactBarTime? anchor)
    {
        if (anchor is null && grid is { } divisor)
            anchor = EditorGeometry.Snap(ExactBarTime.FromDouble(Math.Max(0, bar)), divisor);
        var projected = anchor?.ToDouble() ?? bar;
        var clamped = Math.Clamp(projected, 0, view.MaximumBar);
        return new(clamped, clamped == projected && anchor is { IsJsonSafeCanonical: true } ? anchor : null);
    }

    public double SecondsAt(double bar) => _tempo?.RuntimeSecondsAt(bar) ?? 0;
    public double Advance(double bar, double seconds) => _tempo?.RuntimeBarAt(SecondsAt(bar) + seconds) ?? bar;
}
