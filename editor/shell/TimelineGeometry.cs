using Avalonia;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal sealed class TimelineGeometry
{
    internal TimelineFrame Frame { get; }
    internal List<TimelineMark> Marks { get; } = [];
    internal TimelineScrollPlot? Plot { get; }

    internal TimelineGeometry(TimelineFrame frame, IReadOnlyDictionary<EditorTrack, TimelineTrackLayout> tracks,
        TimelineEventLane? scroll, TimelineEventLane? speed, TimelineEventLane? position, TimelineTarget? selected,
        EditorEntityKey? activeNote, EditorEntityKey? activeNode, Func<string, CustomCurve> compile)
    {
        Frame = frame;
        if (frame.Right <= frame.Gutter || !double.IsFinite(frame.Scale)) return;
        var start = frame.Window.Start; var end = frame.Window.End;
        var step = Math.Max(3 / frame.Scale, (end - start) / 768);
        foreach (var row in frame.Rows)
        {
            if (row.Track is { } track && tracks.TryGetValue(track, out var layout))
            {
                var laneStep = Math.Max(step, (end - start) / Math.Clamp(4096 / Math.Max(1, layout.Lanes.Length), 8, 768));
                foreach (var lane in layout.Lanes)
                {
                    var y = row.Center + (lane.RelativeY - .5) * Math.Max(0, row.Bounds.Height - 6);
                    if (lane.Paths.Count != 0)
                    {
                        var cursor = start;
                        for (var j = 0; j < 769 && cursor < end; j++)
                        {
                            var next = Math.Min(end, cursor + laneStep);
                            var source = lane.BodyAt(cursor, next);
                            if (source is null)
                            {
                                var i = TimelineTrackLayout.LowerBound(lane.Starts, next);
                                if (i == lane.Starts.Count || lane.Starts[i] >= end) break;
                                cursor = Math.Max(lane.Starts[i], next);
                                continue;
                            }
                            var left = Math.Max(cursor, source.Start);
                            var right = Math.Min(source.End, end);
                            if (right > left) Marks.Add(new(source.Target, row, TimelineGlyph.Body,
                                new(frame.X(left), y), frame.X(right), lane.Type));
                            cursor = Math.Max(next, right);
                        }
                    }
                    var hasActiveHead = false; var hasActiveNode = false;
                    var iMark = TimelineTrackLayout.LowerBound(lane.MarkBars, start);
                    while (iMark < lane.Marks.Count && lane.MarkBars[iMark] <= end)
                    {
                        var mark = lane.Marks[iMark];
                        AddNoteMark(mark);
                        var next = TimelineTrackLayout.LowerBound(lane.MarkBars, mark.Bar + laneStep, iMark + 1);
                        iMark = next;
                    }
                    // A selected authored member remains addressable even if a dense raster bin coalesced it.
                    if (!hasActiveHead && activeNote is { } owner && lane.HeadIndex.TryGetValue(owner, out var head) && head.Bar >= start && head.Bar <= end)
                        AddNoteMark(head);
                    if (!hasActiveNode && activeNode is { } node && lane.NodeIndex.TryGetValue(node, out var pathNode) && pathNode.Bar >= start && pathNode.Bar <= end)
                        AddNoteMark(pathNode);
                    void AddNoteMark(TimelineTrackLayout.Mark mark)
                    {
                        if (mark.Target.Kind == TimelineTargetKind.Note && mark.Target.NoteKey == activeNote) hasActiveHead = true;
                        if (mark.Target.Kind == TimelineTargetKind.PathNode && mark.Target.NodeKey == activeNode) hasActiveNode = true;
                        var glyph = mark.Target.Kind == TimelineTargetKind.Note ? TimelineGlyph.Head : mark.Tail ? TimelineGlyph.Tail
                            : mark.Judge ? TimelineGlyph.Judge : TimelineGlyph.Node;
                        var point = new Point(frame.X(mark.Bar), y);
                        if (Marks.Count == 0 || !Marks[^1].Target.SameEntity(mark.Target) || Marks[^1].Glyph != glyph)
                            Marks.Add(new(mark.Target, row, glyph, point, NoteType: mark.Type));
                    }
                }
                continue;
            }
            var events = row.Kind switch
            {
                TimelineRowKind.Scroll or TimelineRowKind.ScrollPlot => scroll,
                TimelineRowKind.Speed => speed,
                TimelineRowKind.Position => position,
                _ => null,
            };
            if (events is null) continue;
            var visible = new List<TimelineEventPoint>();
            var n = TimelineTrackLayout.LowerBound(events.Bars, start);
            while (n < events.Points.Length && events.Bars[n] <= end)
            {
                var point = events.Points[n]; visible.Add(point);
                n = TimelineTrackLayout.LowerBound(events.Bars, point.Bar + Math.Max(step, 5 / frame.Scale), n + 1);
            }
            if (selected is not null && events.Find(selected) is { } current && current.Bar >= start && current.Bar <= end && !visible.Contains(current))
                visible.Add(current);
            if (row.Kind == TimelineRowKind.ScrollPlot) Plot = new TimelineScrollPlot(frame, row, events, visible, compile);
            foreach (var point in visible)
            {
                var positionAt = row.Kind == TimelineRowKind.ScrollPlot ? Plot!.PointAt(point.Bar, point.Parameters.Value)
                    : new Point(frame.X(point.Bar), row.Center);
                Marks.Add(new(point.Target, row, TimelineGlyph.Event, positionAt, Value: point.Parameters.Value));
            }
        }
    }

    internal TimelineMark? Hit(Point p)
    {
        if (!Frame.TimeArea.Contains(p)) return null;
        TimelineMark? match = null;
        var distance = double.PositiveInfinity;
        // Reverse paint order breaks coincident ties, so a visibly highlighted mark receives the click.
        for (var i = Marks.Count - 1; i >= 0; i--)
        {
            var mark = Marks[i];
            if (!mark.Hit(p) || !(mark.Distance(p) < distance)) continue;
            match = mark; distance = mark.Distance(p);
        }
        return match;
    }
}
