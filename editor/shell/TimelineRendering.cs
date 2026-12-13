using System.Globalization;
using Avalonia;
using Avalonia.Media;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal sealed class TimelineRendering
{
    internal const double ActionWidth = 20;
    private static IBrush Ink(string hex) => new SolidColorBrush(Color.Parse(hex));
    private static readonly IBrush Background = Ink("#090F1E"), Ruler = Ink("#111C2E"),
        Gutter = Ink("#111A2B"), Even = Ink("#0C1525"), Odd = Ink("#0F192B"), EventLane = Ink("#101E31"),
        Density = Ink("#69879C"), Label = Ink("#AAC0CF"), Primary = Ink("#E3FAFF"),
        Accent = Ink("#70D8F1"), Range = Ink("#24364C"), Negative = Ink("#EF92B7"), Warning = Ink("#FF8E9F");
    private static readonly IBrush[] NoteInk = [Ink("#40C9FF"), Ink("#FFC66A"), Ink("#B5EBFF"), Ink("#56EEA5"), Ink("#FF75BB"), Ink("#FF6977")];
    private static readonly IPen[] GlyphPens = NoteInk.Select(brush => (IPen)new Pen(brush, 1.6)).ToArray();
    private static readonly IPen[] BodyPens = NoteInk.Select(brush => (IPen)new Pen(brush, 2.4)).ToArray();
    private static readonly IPen GridBar = new Pen(Ink("#304059")), GridBeat = new Pen(Ink("#1C293C")),
        Edge = new Pen(Ink("#223248")), Pane = new Pen(Ink("#77C8D9")), Cursor = new Pen(Primary, 1.25),
        Active = new Pen(Primary, 1), Ghost = new Pen(Accent, 1.5), Invalid = new Pen(Warning, 1.5),
        PositiveLine = new Pen(Accent, 1.5), NegativeLine = new Pen(Negative, 1.5), ZeroLine = new Pen(Label, 1.3);
    private readonly Dictionary<(string Text, IBrush Ink, int Size), FormattedText> _labels = [];
    private (double Width, double Maximum)? _overviewKey;
    private StreamGeometry? _overview;

    internal void InvalidateOverview() => _overviewKey = null;

    internal void Draw(DrawingContext dc, TimelineGeometry geometry, TimelineRhythmData? rhythm, TimelineEventLane? speed,
        TimelineEventLane? position, double maximum, double current, bool plotOpen, TimelineMark? hover, TimelineTarget? selected,
        EditorEntityKey? activeNote, EditorEntityKey? activeNode, TimelineEditRequest? preview, TimelineMark? previewMark,
        string snapCaption, IWorkbenchLocalizer text, double? stageGuide)
    {
        var frame = geometry.Frame;
        using var clip = dc.PushClip(new Rect(frame.Size));
        dc.FillRectangle(Background, new Rect(frame.Size));
        dc.FillRectangle(Gutter, new Rect(0, 0, frame.Gutter, frame.Size.Height));
        DrawOverview(dc, frame, rhythm, maximum, current);
        Text(dc, text["Timeline.Overview"], 8, 0, Label, 9, frame.Gutter - 12, TimelineFrame.OverviewHeight);
        Text(dc, text["Timeline.Ruler"], 8, TimelineFrame.OverviewHeight + 1, Primary, 10, frame.Gutter - 12, frame.RulerBottom - 12);
        var n = 0;
        foreach (var row in frame.Rows)
        {
            var top = row.Bounds.Y; var height = row.Bounds.Height;
            var field = row.Kind == TimelineRowKind.Notes ? n++ % 2 == 0 ? Even : Odd : row.Kind == TimelineRowKind.ScrollPlot ? Even : EventLane;
            dc.FillRectangle(field, new Rect(frame.Gutter, top, Math.Max(0, frame.Right - frame.Gutter), height));
            dc.DrawLine(Edge, new Point(0, top), new Point(frame.Right, top));
            var y = top + Math.Max(0, (height - 13) / 2);
            switch (row.Kind)
            {
                case TimelineRowKind.Notes:
                    var trackKey = row.Track switch { EditorTrack.Left => "Timeline.Left", EditorTrack.Right => "Timeline.Right", _ => "Timeline.Center" };
                    Text(dc, text[trackKey], 8, y, Label, 10, frame.Gutter - 12, height);
                    break;
                case TimelineRowKind.Scroll:
                    Text(dc, plotOpen ? "▾" : "▸", 8, y, Accent, 10, 10, height);
                    Text(dc, text["Timeline.Scroll"], 20, y, Primary, 10, frame.Gutter - 44, height);
                    if (rhythm is not null) AddButton();
                    break;
                case TimelineRowKind.Speed:
                case TimelineRowKind.Position:
                    if (speed is null)
                    {
                        if (frame.Compact || row.Kind == TimelineRowKind.Speed)
                            Text(dc, text["Timeline.SelectNote"], 8, y, Label, 10, frame.Gutter - 12, height);
                        break;
                    }
                    var name = row.Kind == TimelineRowKind.Speed ? "Timeline.SpeedRail" : position?.Scope.MotionTrack switch
                    {
                        V3EditorMotionTrack.HeadPosition => "Timeline.HeadRail",
                        V3EditorMotionTrack.NodePosition => "Timeline.NodeRail",
                        _ => "Timeline.PositionRail",
                    };
                    var toggle = frame.Compact ? 20 : 8;
                    if (frame.Compact) Text(dc, "↕", 7, y, Accent, 11, 13, height);
                    Text(dc, text[name] + (row.Kind == TimelineRowKind.Position && position?.LastOffset is not null &&
                        rhythm?.FindNote(activeNote)?.Nodes.Length > 0 ? " ▸" : ""), toggle, y, Accent, 10,
                        frame.Gutter - toggle - ActionWidth - 4, height);
                    if (row.Kind == TimelineRowKind.Speed ? speed is not null : position is not null) AddButton();
                    break;
                case TimelineRowKind.ScrollPlot:
                    if (geometry.Plot is { } plot)
                    {
                        Text(dc, Metric(plot.Maximum), 8, top + 2, Accent, 10, frame.Gutter - 16, 14);
                        if (plot.Minimum < 0) Text(dc, Metric(plot.Minimum), 8, row.Bounds.Bottom - 16, Negative, 10, frame.Gutter - 16, 14);
                    }
                    break;
            }
            void AddButton()
            {
                var x = frame.Gutter - ActionWidth;
                dc.DrawLine(Edge, new(x, top + 2), new(x, top + height - 2));
                Text(dc, "+", x + 5, y - 1, Accent, 13, ActionWidth - 7, 15);
            }
        }
        dc.DrawLine(Edge, new(frame.Gutter, TimelineFrame.OverviewHeight), new(frame.Gutter, frame.Size.Height));
        if (frame.Right <= frame.Gutter || !double.IsFinite(frame.Scale)) return;
        using var inside = dc.PushClip(frame.TimeArea);
        DrawRuler(dc, frame);
        foreach (var row in frame.Rows)
        {
            var lane = row.Kind == TimelineRowKind.Speed ? speed : row.Kind == TimelineRowKind.Position ? position : null;
            if (lane is null) continue;
            var anchor = lane.Anchor.ToDouble();
            if (anchor < frame.Window.Start || anchor > frame.Window.End) continue;
            var x = frame.X(anchor);
            dc.DrawLine(Pane, new(x, row.Bounds.Y + 1), new(x, row.Bounds.Bottom - 1));
        }
        if (geometry.Plot is { } graph)
        {
            dc.DrawLine(Edge, new(frame.Gutter, graph.ZeroY), new(frame.Right, graph.ZeroY));
            foreach (var part in graph.Segments()) dc.DrawLine(part.Sign < 0 ? NegativeLine : part.Sign > 0 ? PositiveLine : ZeroLine, part.A, part.B);
        }
        if (stageGuide is { } beat)
        {
            var overviewX = frame.Gutter + (frame.Right - frame.Gutter) * Math.Clamp(beat / maximum, 0, 1);
            dc.DrawLine(Ghost, new(overviewX, 0), new(overviewX, TimelineFrame.OverviewHeight));
            if (beat >= frame.Window.Start && beat <= frame.Window.End)
            {
                var x = frame.X(beat);
                dc.DrawLine(Ghost, new(x, frame.RulerBottom), new(x, frame.Size.Height));
                dc.FillRectangle(Accent, new Rect(x - 3, frame.RulerBottom - 3, 6, 3));
            }
        }
        if (current >= frame.Window.Start && current <= frame.Window.End)
        {
            var x = frame.X(current);
            dc.DrawLine(Cursor, new Point(x, TimelineFrame.OverviewHeight), new Point(x, frame.Size.Height));
            dc.FillRectangle(Primary, new Rect(x - 2, TimelineFrame.OverviewHeight, 4, 3));
        }
        foreach (var mark in geometry.Marks.Where(mark => mark.Glyph == TimelineGlyph.Body))
            DrawMark(dc, mark, mark.Target.NoteKey == activeNote, mark == hover);
        foreach (var mark in geometry.Marks.Where(mark => mark.Glyph != TimelineGlyph.Body))
        {
            var highlighted = mark.Target.Kind == TimelineTargetKind.Note ? mark.Target.NoteKey == activeNote :
                mark.Target.Kind == TimelineTargetKind.PathNode ? mark.Target.NodeKey == activeNode : mark.Target.SameEntity(selected);
            DrawMark(dc, mark, highlighted, mark == hover);
        }
        if (preview is not null) DrawPreview(dc, frame, geometry, preview, previewMark, rhythm?.FindNote(preview.Target.NoteKey), text);
        else if (frame.TimeArea.Width > 168)
        {
            var title = plotOpen && geometry.Plot is null ? text["Timeline.ResizePlot"] : snapCaption;
            if (title.Length > 0)
            {
                var f = Formatted(title, Label, 10);
                var width = Math.Min(f.Width + 12, frame.TimeArea.Width * .65);
                var x = frame.Right - width;
                dc.FillRectangle(Ruler, new Rect(x, TimelineFrame.OverviewHeight + 1, width, frame.RulerBottom - TimelineFrame.OverviewHeight - 1));
                Text(dc, title, x + 4, TimelineFrame.OverviewHeight + 2, Label, 10, width - 8, 14);
            }
        }
    }

    private void DrawOverview(DrawingContext dc, TimelineFrame frame, TimelineRhythmData? rhythm, double maximum, double current)
    {
        const double h = TimelineFrame.OverviewHeight;
        var left = frame.Gutter; var width = frame.Right - left;
        if (width <= 1) return;
        dc.FillRectangle(Ruler, new Rect(left, 0, width, h));
        var start = Math.Clamp(frame.Window.Start / maximum, 0, 1); var end = Math.Clamp(frame.Window.End / maximum, 0, 1);
        var range = new Rect(left + width * start, 1, Math.Max(1, width * (end - start)), h - 2);
        dc.FillRectangle(Range, range);
        var key = (width, maximum);
        if (_overviewKey != key)
        {
            _overview = null; _overviewKey = key;
            if (rhythm is { AllHits.Count: > 0 })
            {
                var bins = (int)Math.Clamp(Math.Ceiling(width / 3), 1, 768);
                var counts = TimelineTrackLayout.Density(rhythm.AllHits, maximum, bins);
                var peak = Math.Log(1 + (double)counts.Max());
                if (peak > 0)
                {
                    _overview = new StreamGeometry(); using var g = _overview.Open();
                    for (var i = 0; i < bins; i++)
                    {
                        if (counts[i] == 0) continue;
                        var a = width * i / bins; var b = Math.Max(a + .65, width * (i + 1) / bins - .7);
                        var y = h - 2 - Math.Max(1, (h - 4) * Math.Log(1 + (double)counts[i]) / peak);
                        g.BeginFigure(new Point(a, h - 2), true); g.LineTo(new Point(a, y)); g.LineTo(new Point(b, y));
                        g.LineTo(new Point(b, h - 2)); g.EndFigure(true);
                    }
                }
            }
        }
        if (_overview is not null)
        {
            using var transform = dc.PushTransform(Matrix.CreateTranslation(left, 0));
            dc.DrawGeometry(Density, null, _overview);
        }
        dc.DrawRectangle(null, Pane, range);
        var x = left + width * Math.Clamp(current / maximum, 0, 1);
        dc.DrawLine(Cursor, new Point(x, 1), new Point(x, h - 1));
    }

    private void DrawRuler(DrawingContext dc, TimelineFrame frame)
    {
        var top = TimelineFrame.OverviewHeight;
        dc.FillRectangle(Ruler, new Rect(frame.Gutter, top, frame.TimeArea.Width, frame.RulerBottom - top));
        var first = Math.Floor(frame.Window.Start);
        var labelRight = frame.Gutter - 4d;
        for (var q = 0; q <= 36; q++)
        {
            var bar = first + q / 4d;
            if (bar < frame.Window.Start || bar > frame.Window.End) continue;
            var x = frame.X(bar); var whole = q % 4 == 0;
            dc.DrawLine(whole ? GridBar : GridBeat, new Point(x, whole ? top : frame.RulerBottom - 5), new Point(x, frame.Size.Height));
            if (!whole || x < labelRight + 4) continue;
            var label = Formatted(bar.ToString("0", CultureInfo.InvariantCulture), Label, 10);
            if (x + label.Width + 4 >= frame.Right) continue;
            dc.DrawText(label, new Point(x + 4, top + 2)); labelRight = x + label.Width + 4;
        }
    }

    private static void DrawMark(DrawingContext dc, TimelineMark mark, bool selected, bool hovered)
    {
        var (x, y) = (mark.Point.X, mark.Point.Y);
        if (mark.Glyph == TimelineGlyph.Event)
        {
            var ink = mark.Value > 0 ? Accent : mark.Value < 0 ? Negative : Primary;
            if (selected || hovered) dc.DrawEllipse(null, Active, mark.Point, 6, 6);
            if (mark.Value == 0) dc.DrawRectangle(ink, null, new Rect(x - 2.5, y - 2.5, 5, 5));
            else Diamond(dc, ink, null, x, y, 4, 4);
            return;
        }
        var color = NoteInk[(int)mark.NoteType]; var pen = GlyphPens[(int)mark.NoteType];
        if (mark.Glyph == TimelineGlyph.Body)
        {
            if (selected || hovered) dc.DrawLine(Active, new(x, y + 3), new(mark.EndX, y + 3));
            dc.DrawLine(BodyPens[(int)mark.NoteType], mark.Point, new(mark.EndX, y));
            return;
        }
        if (selected || hovered) dc.DrawRectangle(null, Active, new Rect(x - 4, y - 4.5, 8, 9));
        switch (mark.Glyph)
        {
            case TimelineGlyph.Node: dc.DrawEllipse(Background, pen, mark.Point, 2, 2); break;
            case TimelineGlyph.Judge: dc.DrawLine(Active, new(x, y - 3), new(x, y + 3)); break;
            case TimelineGlyph.Tail: dc.DrawLine(pen, new(x, y - 3), new(x, y + 3)); break;
            default:
                switch (mark.NoteType)
                {
                    case V2NoteType.Drag: dc.DrawLine(pen, new(x - 2, y + 3), new(x + 2, y - 3)); break;
                    case V2NoteType.ExTap: Diamond(dc, null, pen, x, y, 2.5, 3.5); break;
                    case V2NoteType.Mine:
                        dc.DrawLine(pen, new(x - 2.5, y - 2.5), new(x + 2.5, y + 2.5));
                        dc.DrawLine(pen, new(x - 2.5, y + 2.5), new(x + 2.5, y - 2.5)); break;
                    default: dc.FillRectangle(color, new Rect(x - 1, y - 3.5, 2, 7)); break;
                }
                break;
        }
    }

    private void DrawPreview(DrawingContext dc, TimelineFrame frame, TimelineGeometry geometry, TimelineEditRequest preview,
        TimelineMark? origin, TimelineRhythmNote? note, IWorkbenchLocalizer text)
    {
        var x = Math.Clamp(frame.X(preview.TargetTime.ToDouble()), frame.Gutter + 1, frame.Right - 1);
        var ink = preview.Error is null ? Accent : Warning;
        var pen = preview.Error is null ? Ghost : Invalid;
        var kind = origin?.Row.Kind ?? (preview.Target.MotionTrack switch
        {
            V3EditorMotionTrack.Speed => TimelineRowKind.Speed,
            not null => TimelineRowKind.Position,
            _ => TimelineRowKind.Scroll,
        });
        var row = frame.Rows.FirstOrDefault(r => r.Kind == kind && r.Track == origin?.Row.Track);
        var y = row.Center;
        if (row.Kind == TimelineRowKind.ScrollPlot && geometry.Plot is { } plot && origin is { } mark)
            y = plot.PointAt(preview.TargetTime.ToDouble(), mark.Value).Y;
        dc.DrawLine(pen, new(x, frame.RulerBottom), new(x, frame.Size.Height));
        if (y >= frame.RulerBottom)
        {
            if (note is { Nodes.Length: > 0 } path)
            {
                var start = preview.Target.Kind == TimelineTargetKind.Note ? preview.TargetTime : path.Time;
                var end = preview.Target.Kind == TimelineTargetKind.Note ? preview.TargetTime + (path.EndTime - path.Time) :
                    origin?.Glyph == TimelineGlyph.Tail ? preview.TargetTime : path.EndTime;
                var a = Math.Max(frame.Gutter, frame.X(start.ToDouble()));
                var b = Math.Min(frame.Right, frame.X(end.ToDouble()));
                if (b > a && (preview.Target.Kind == TimelineTargetKind.Note || origin?.Glyph == TimelineGlyph.Tail))
                {
                    dc.DrawLine(pen, new(a, y), new(b, y));
                    if (b == frame.X(end.ToDouble())) dc.DrawLine(pen, new(b, y - 3), new(b, y + 3));
                }
            }
            Diamond(dc, Background, pen, x, y, 5, 4);
        }
        var absolute = preview.TargetTime.IsJsonSafeCanonical ? ExactBarTimeText.Format(preview.TargetTime) : TimelineEventDraft.Signed(preview.TargetTime);
        var caption = text.Format("Timeline.Preview", absolute);
        if (preview.Error is { } error) caption += " · " + error;
        var f = Formatted(caption, ink, 10);
        var infoX = Math.Max(frame.Gutter, Math.Min(x + 7, frame.Right - f.Width - 6));
        dc.FillRectangle(Ruler, new Rect(infoX, TimelineFrame.OverviewHeight, Math.Min(f.Width + 8, frame.Right - infoX), frame.RulerBottom - TimelineFrame.OverviewHeight));
        Text(dc, caption, infoX + 4, TimelineFrame.OverviewHeight + 2, ink, 10, frame.Right - infoX - 5, 14);
    }

    private static void Diamond(DrawingContext dc, IBrush? ink, IPen? pen, double x, double y, double dx, double dy)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(x, y - dy), ink is not null); g.LineTo(new Point(x + dx, y));
            g.LineTo(new Point(x, y + dy)); g.LineTo(new Point(x - dx, y)); g.EndFigure(true);
        }
        dc.DrawGeometry(ink, pen, geometry);
    }
    private static string Metric(double value) => value.ToString("G4", CultureInfo.InvariantCulture);
    private FormattedText Formatted(string value, IBrush ink, int size)
    {
        var key = (value, ink, size);
        if (_labels.TryGetValue(key, out var label)) return label;
        if (_labels.Count >= 256) _labels.Clear();
        return _labels[key] = new(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ShellTypography.OfficialTypeface, size, ink);
    }
    private void Text(DrawingContext dc, string value, double x, double y, IBrush ink, int size, double width, double height)
    {
        if (width < 3 || height < 3) return;
        using var clip = dc.PushClip(new Rect(x, y, width, height));
        dc.DrawText(Formatted(value, ink, size), new Point(x, y));
    }
}
