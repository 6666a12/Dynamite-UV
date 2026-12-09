using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;
using G = DynamiteUniverse.Shared.Chart.GameplayStageGeometry;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>V3-only signed sustain mesh preparation. Temporal consumption and spatial clipping are independent.</summary>
internal sealed class V3EditorStaticSustain
{
    private readonly List<double> _cuts = [];

    public void Add(Note from, Note to, V3MotionMap map, V2RuntimeChartMetadata metadata,
        EditorStaticViewport viewport, double now, double player, List<EditorStaticSegment> output)
    {
        var hold = map.HoldProjection(from, now);
        if (hold is { Length: <= 0 }) return;
        if (to.Second < now) return;
        if (from.Second == to.Second)
        {
            var point = Project(from);
            if (point.Remaining >= 0) output.Add(new(point, Project(to)));
            return;
        }
        if (to.Second < from.Second) return;
        var start = Math.Max(now, from.Second);
        if (start >= to.Second) return;
        var end = to.Second;
        _cuts.Clear(); _cuts.Add(start); _cuts.Add(end);
        if (hold is null) map.AddTravelCuts(from, start, end, _cuts);
        _cuts.Sort();
        var source = from.V2Metadata!;
        var head = metadata.RuntimeIdsBySourceId.GetValueOrDefault(source.ParentSourceId);
        var evaluator = metadata.PathsByRuntimeHeadId.GetValueOrDefault(head);
        for (var i = 1; i < _cuts.Count; i++)
        {
            var a = _cuts[i - 1]; var b = _cuts[i];
            if (b <= a) continue;
            var x = Sample(a); var y = Sample(b);
            // Each piece is monotone in signed travel; clip either endpoint without the v2 assumption that the tail always leads.
            if (x.Remaining < 0 && y.Remaining < 0) continue;
            if (x.Remaining < 0 || y.Remaining < 0)
            {
                var leftOutside = x.Remaining < 0;
                var lo = a; var hi = b;
                for (var step = 0; step < 45; step++)
                {
                    var m = lo + (hi - lo) * .5;
                    if (m == lo || m == hi) break;
                    if ((Distance(m) < 0) == leftOutside) lo = m; else hi = m;
                }
                var cut = Sample(lo + (hi - lo) * .5) with { Remaining = 0 };
                if (leftOutside) x = cut; else y = cut;
            }
            if (x.Remaining == y.Remaining || !viewport.MightDraw(from.Track, x.Remaining, y.Remaining, 4, true)) continue;
            Subdivide(x, y, 0);
        }

        float Distance(double time) => (float)V3EditorStageProjection.Distance(map, from, time, now, player);
        EditorStaticPoint Project(Note note) => new(V3EditorStageProjection.DisplayAt(note, map, now), Distance(note.Second));
        EditorStaticPoint Sample(double time)
        {
            if (time == from.Second) return Project(from);
            if (time == to.Second) return Project(to);
            var bar = metadata.BpmTimeline.RuntimeBarAt(time);
            var exact = ExactBarTime.FromDouble(bar);
            var ratio = (time - from.Second) / (to.Second - from.Second);
            // RuntimeAdapter makes zero-time joins for steps; within a 'hold' edge keep the left limit.
            var sample = from.V2Metadata?.CurveToNext != V2PathCurve.Hold && evaluator is not null
                ? evaluator.EvaluateRuntime(bar)
                : new V2PathSample(from.Position + from.Width * .5 +
                    (to.Position + to.Width * .5 - from.Position - from.Width * .5) * ratio,
                    from.Width + (to.Width - from.Width) * ratio);
            var point = V3EditorStageProjection.Point(from, bar, time, sample.Left, sample.Width,
                source with { ExactTime = exact, IsShapeSample = true, IsPathNode = true }, to.Id);
            return Project(point);
        }

        void Subdivide(EditorStaticPoint a, EditorStaticPoint b, int depth)
        {
            double midpoint = a.Note.Second + (b.Note.Second - a.Note.Second) * .5;
            if (depth < 5 && midpoint > a.Note.Second && midpoint < b.Note.Second)
            {
                var m = Sample(midpoint);
                var progress = ((double)m.Remaining - a.Remaining) / ((double)b.Remaining - a.Remaining);
                if (progress is > 0 and < 1)
                {
                    var expected = a.Note.Position + (b.Note.Position - a.Note.Position) * progress;
                    var expectedRight = a.Note.Position + a.Note.Width +
                        (b.Note.Position + b.Note.Width - a.Note.Position - a.Note.Width) * progress;
                    if (G.CenterUnitPx * Math.Max(Math.Abs(expected - m.Note.Position),
                        Math.Abs(expectedRight - m.Note.Position - m.Note.Width)) > 0.75)
                    {
                        Subdivide(a, m, depth + 1);
                        Subdivide(m, b, depth + 1);
                        return;
                    }
                }
            }
            // Static selection uses these same clipped vertices and their endpoint identities.
            if (a.Note.SubNoteId != b.Note.Id)
                a = a with { Note = V3EditorStageProjection.Point(a.Note, a.Note.BarTime, a.Note.Second,
                    a.Note.Position, a.Note.Width, next: b.Note.Id) };
            output.Add(new(a, b));
        }
    }
}
