using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor;

/// <summary>Index of real authored heads, nodes and paths. A frame's clipped geometry is shared
/// by the canvas painter and picker; a tessellated curve vertex can never become an edit handle.</summary>
internal sealed class EditorAuthoredScene
{
    internal sealed class Parent(EditorTrack track, V2Note note, IReadOnlyDictionary<string, int> runtimeIds)
    {
        internal EditorTrack Track { get; } = track;
        internal V2Note Note { get; } = note;
        internal Point[] Points { get; } = CreatePoints(note, runtimeIds);
        internal V2PathEvaluator? Evaluator { get; } = note is V2PathNote path ? new(path) : null;
        internal Parent WithPath(V2PathNote next) => new(Track, next,
            Points.ToDictionary(point => point.NodeId ?? Note.Id, point => point.RuntimeId, StringComparer.Ordinal));

        private static Point[] CreatePoints(V2Note note, IReadOnlyDictionary<string, int> ids)
        {
            var result = new List<Point> { new(ids[note.Id], null, note.Time, note.Center, note.Width) };
            if (note is V2PathNote path)
                result.AddRange(path.Nodes.Select(node => new Point(ids[node.Id], node.Id, node.Time, node.Center, node.Width)));
            return result.ToArray();
        }
    }

    internal readonly record struct Point(int RuntimeId, string? NodeId, ExactBarTime Time, double Center, double Width)
    {
        internal double Bar { get; } = Time.ToDouble();
    }
    internal readonly record struct Body(Parent Parent, int Index, Rect2 Bounds, Rect2 Clip)
    {
        internal Point Point => Parent.Points[Index];
        internal Rect2 Visible => Bounds.Intersection(Clip);
    }
    internal readonly record struct Ribbon(Parent Parent, int Index, Vector2 A, Vector2 B, float HalfA, float HalfB, Rect2 Clip)
    {
        internal bool Hits(Vector2 pointer)
        {
            if (!Clip.HasPoint(pointer) || A.Y == B.Y) return false;
            var progress = (pointer.Y - A.Y) / (B.Y - A.Y);
            if (progress is < 0 or > 1) return false;
            return Math.Abs(pointer.X - Mathf.Lerp(A.X, B.X, progress)) <= Mathf.Lerp(HalfA, HalfB, progress);
        }
    }

    private readonly EditorAuthoredRail[] _rails;
    private readonly V2Chart _header;
    private readonly List<Parent> _visible = [];
    private readonly Dictionary<string, int> _ids;
    private readonly Dictionary<int, (Parent Parent, string Source)> _sources;
    private int _nextId, _judgements;
    internal int RuntimeCount { get; private set; }
    internal bool Modified { get; private set; }
    internal IReadOnlyDictionary<string, int> Ids => _ids;
    internal string? Source(int id) => _sources.GetValueOrDefault(id).Source;
    internal Parent? Find(int id) => _sources.GetValueOrDefault(id).Parent;
    internal Parent? Find(string id) => Find(_ids.GetValueOrDefault(id));

    internal EditorAuthoredScene(V2RuntimeAdapterResult chart)
    {
        _header = chart.Metadata.SourceChart with { NotesLeft = [], NotesCenter = [], NotesRight = [] };
        _judgements = chart.RuntimeChart.TotalMainNote;
        RuntimeCount = chart.SourceIdsByRuntimeId.Count;
        _nextId = chart.RuntimeIdsBySourceId.Count;
        _ids = new(_nextId, StringComparer.Ordinal);
        _sources = new(_nextId);
        _rails = EditorAuthoredProjection.AllTracks.Select(track => new EditorAuthoredRail(
            chart.Metadata.SourceChart.NotesOf(EditorStagePlacement.ToRuntimeTrack(track))
                .Select(note => Register(new Parent(track, note, chart.RuntimeIdsBySourceId)))
                .OrderBy(note => note.Points[0].Bar).ToArray())).ToArray();
    }

    private Parent Register(Parent parent)
    {
        foreach (var point in parent.Points)
        {
            var source = point.NodeId ?? parent.Note.Id;
            _ids.Add(source, point.RuntimeId);
            _sources.Add(point.RuntimeId, (parent, source));
        }
        return parent;
    }

    internal bool TryPatch(StageNotePatch patch)
    {
        var changes = patch.Changes;
        if (!StageNotePatch.SameHeader(_header, changes) || _rails.Any(r => !r.Canonical) ||
            patch.Removed.Length > 1 || changes.NotesLeft.Count + changes.NotesCenter.Count + changes.NotesRight.Count > 1)
            return false;
        var old = patch.Removed.Length == 1 ? Find(patch.Removed[0]) : null;
        if (patch.Removed.Length == 1 && (old is null || old.Note.Id != patch.Removed[0] || !StageNotePatch.Independent(old.Note))) return false;
        var (track, note) = changes.AllNotes.FirstOrDefault();
        if (note is null && old is null || note is not null && (!StageNotePatch.Independent(note) || old is not null && old.Note.Id != note.Id))
            return false;

        // Validate and flatten just the replacement before touching the live index. This
        // accounts for Mixer ticks and synthetic shape samples in the same way as a full load.
        var added = V2RuntimeAdapter.Adapt(changes, requireMainJudgement: false);
        var removed = old is null ? null : V2RuntimeAdapter.Adapt(_header with
        {
            NotesLeft = old.Track == EditorTrack.Left ? [old.Note] : [],
            NotesCenter = old.Track == EditorTrack.Center ? [old.Note] : [],
            NotesRight = old.Track == EditorTrack.Right ? [old.Note] : [],
        }, requireMainJudgement: false);
        var judgements = checked(_judgements - (removed?.RuntimeChart.TotalMainNote ?? 0) + added.RuntimeChart.TotalMainNote);
        var count = checked(RuntimeCount - (removed?.SourceIdsByRuntimeId.Count ?? 0) + added.SourceIdsByRuntimeId.Count);
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var nextId = _nextId;
        foreach (var source in added.RuntimeIdsBySourceId.Keys)
        {
            if (_ids.TryGetValue(source, out var id))
            {
                if (Find(id) != old) return false;
            }
            else id = checked(++nextId);
            ids.Add(source, id);
        }
        var replacement = note is null ? null : new Parent(EditorStagePlacement.ToEditorTrack(track), note, ids);
        if (old is not null)
        {
            Rail(old.Track).Change(old, remove: true);
            foreach (var point in old.Points)
            {
                _ids.Remove(point.NodeId ?? old.Note.Id);
                _sources.Remove(point.RuntimeId);
            }
        }
        if (replacement is not null) Rail(replacement.Track).Change(Register(replacement), remove: false);
        (_judgements, RuntimeCount, _nextId) = (judgements, count, nextId);
        Modified = true;
        _last = null;
        return true;
    }

    internal V2Chart Snapshot() => _header with
    {
        NotesLeft = On(EditorTrack.Left).Select(p => p.Note).ToArray(),
        NotesCenter = On(EditorTrack.Center).Select(p => p.Note).ToArray(),
        NotesRight = On(EditorTrack.Right).Select(p => p.Note).ToArray(),
    };
    private readonly List<Body> _bodies = [];
    internal readonly record struct EdgeMarker(Vector2 Tip, bool Left, V2NoteType Type);
    private readonly List<EdgeMarker> _markers = [];
    internal IReadOnlyList<EdgeMarker> Markers => _markers;
    private readonly List<Ribbon> _ribbons = [];
    internal IReadOnlyList<Body> Bodies => _bodies;
    internal IReadOnlyList<Ribbon> Ribbons => _ribbons;
    private EditorAuthoredProjection? _last;
    internal List<Parent> Selected(IReadOnlySet<int> selected) => _rails.All(r => r.Canonical)
        ? selected.Select(Find).OfType<Parent>().Distinct().OrderBy(p => Array.IndexOf(EditorAuthoredProjection.AllTracks, p.Track))
            .ThenBy(p => p.Note.Time).ThenBy(p => p.Note.Id, StringComparer.Ordinal).ToList()
        : _rails.SelectMany(r => r.Parents).Where(p => p.Points.Any(point => selected.Contains(point.RuntimeId))).ToList();
    private EditorAuthoredRail Rail(EditorTrack track) => _rails[Array.IndexOf(EditorAuthoredProjection.AllTracks, track)];
    internal IEnumerable<Parent> On(EditorTrack track) => Rail(track).Parents;

    internal void Frame(EditorAuthoredProjection projection)
    {
        if (_last == projection) return;
        _last = projection;
        _bodies.Clear(); _ribbons.Clear(); _markers.Clear();
        var max = projection.Bar + projection.VisibleBars;
        foreach (var track in projection.Tracks)
        {
            var clip = projection.Surface(track);
            if (!clip.HasArea()) continue;
            _visible.Clear();
            Rail(track).Collect(projection.Bar - 1e-6, max + 1e-6, _visible);
            foreach (var parent in _visible)
            {
                var points = parent.Points;
                var firstPoint = LowerBound(points.Length, p => points[p].Bar >= projection.Bar - 1e-6);
                for (var j = firstPoint; j < points.Length && points[j].Bar <= max + 1e-6; j++)
                {
                    var point = points[j];
                    var bounds = projection.Bounds(track, parent.Note.Type, j != 0, point.Bar, point.Center, point.Width);
                    if (!bounds.IsFinite()) continue;
                    if (bounds.Intersects(clip)) _bodies.Add(new(parent, j, bounds, clip));
                    else if (projection.Combined && projection.ShowsBar(point.Bar))
                    {
                        var left = bounds.End.X <= clip.Position.X;
                        var x = left ? clip.Position.X + 3 : clip.End.X - 3;
                        _markers.Add(new(new(x, bounds.GetCenter().Y), left, parent.Note.Type));
                    }
                }
                if (parent.Evaluator is not null)
                    AddRibbons(parent, Math.Max(0, firstPoint - 1), projection, max, _ribbons);
            }
        }
    }

    internal static void AddGhostRibbons(Parent parent, EditorAuthoredProjection projection, List<Ribbon> output)
    {
        var first = LowerBound(parent.Points.Length, i => parent.Points[i].Bar >= projection.Bar);
        AddRibbons(parent, Math.Max(0, first - 1), projection, projection.Bar + projection.VisibleBars, output);
    }

    private static void AddRibbons(Parent parent, int firstSegment, EditorAuthoredProjection projection, double max, List<Ribbon> output)
    {
        var points = parent.Points;
        for (var i = firstSegment; i + 1 < points.Length && points[i].Bar < max; i++)
        {
            var a = points[i]; var b = points[i + 1];
            var start = Math.Max(projection.Bar, a.Bar); var end = Math.Min(max, b.Bar);
            if (start >= end) continue;
            var path = (V2PathNote)parent.Note;
            var curve = (i == 0 ? path.CurveToNext : path.Nodes[i - 1].CurveToNext) ?? V2PathCurve.Linear;
            var clip = projection.Travel(parent.Track);
            if (!clip.HasArea()) continue;
            V2PathSample Sample(double bar) => curve == V2PathCurve.Hold ? new(a.Center, a.Width) : parent.Evaluator!.EvaluateRuntime(bar);
            var from = start; var previous = Sample(start);
            void AddTo(double time)
            {
                var next = Sample(time);
                var p = new Vector2(projection.X(parent.Track, previous.Center), projection.Y(from));
                var q = new Vector2(projection.X(parent.Track, next.Center), projection.Y(time));
                var half = projection.RibbonHalf(parent.Track, path.Type, previous.Width);
                var nextHalf = projection.RibbonHalf(parent.Track, path.Type, next.Width);
                if (p.IsFinite() && q.IsFinite() && float.IsFinite(half) && float.IsFinite(nextHalf) && p.Y != q.Y &&
                    Math.Min(p.X - half, q.X - nextHalf) < clip.End.X && Math.Max(p.X + half, q.X + nextHalf) > clip.Position.X)
                    output.Add(new(parent, i, p, q, half, nextHalf, clip));
                from = time; previous = next;
            }
            if (parent.Evaluator!.CustomFor(i) is { } custom)
            {
                var span = b.Bar - a.Bar;
                var first = LowerBound(custom.Knots.Count, k => a.Bar + custom.Knots[k] * span > start);
                for (var k = first; k < custom.Knots.Count; k++)
                {
                    var time = a.Bar + custom.Knots[k] * span;
                    if (time >= end) break;
                    AddTo(time);
                }
            }
            else if (curve is not (V2PathCurve.Linear or V2PathCurve.Hold))
            {
                var count = Math.Max(4, (int)Math.Ceiling((end - start) * projection.PixelsPerBar / 8));
                for (var k = 1; k < count; k++) AddTo(start + (end - start) * k / count);
            }
            AddTo(end);
        }
    }

    internal Body? Hit(EditorTrack track, Vector2 pointer)
    {
        Body? result = null; var best = float.PositiveInfinity; var directBest = false;
        foreach (var body in _bodies)
        {
            if (body.Parent.Track != track || !body.Clip.HasPoint(pointer) || !body.Bounds.Grow(10).HasPoint(pointer)) continue;
            var direct = body.Bounds.HasPoint(pointer);
            var distance = body.Bounds.GetCenter().DistanceSquaredTo(pointer);
            if (!direct && directBest || direct == directBest && distance >= best) continue;
            directBest = direct; best = distance; result = body;
        }
        return result;
    }

    internal Ribbon? HitPath(EditorTrack track, Vector2 pointer)
    {
        for (var i = _ribbons.Count - 1; i >= 0; i--)
            if (_ribbons[i].Parent.Track == track && _ribbons[i].Hits(pointer)) return _ribbons[i];
        return null;
    }

    private static int LowerBound(int count, Func<int, bool> predicate)
    {
        var first = 0;
        while (first < count)
        {
            var next = first + (count - first) / 2;
            if (predicate(next)) count = next;
            else first = next + 1;
        }
        return first;
    }
}
