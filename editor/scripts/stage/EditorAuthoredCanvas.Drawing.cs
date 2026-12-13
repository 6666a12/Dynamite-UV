using System.Globalization;
using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Ui;

namespace DynamiteUniverse.Editor;

internal sealed partial class EditorAuthoredCanvas
{
    private readonly int[] _guideLevels = [0, 0, 0];
    private static readonly Color DragInk = new("ffd166");
    private static readonly Color InvalidInk = EditorPlacementGhost.InvalidInk;
    private static readonly Color SceneField = new("152039", .32f);
    private static readonly Color Strip = new("091127", .72f);
    private readonly List<Vector2> _clipA = new(8), _clipB = new(8);
    private readonly List<EditorAuthoredScene.Ribbon> _dragRibbons = [];

    internal void SetGuides(int left, int center, int right)
    {
        _guideLevels[0] = left; _guideLevels[1] = center; _guideLevels[2] = right;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var projection = Projection;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(UiFonts.Bg, .26f));
        foreach (var rail in projection.Tracks) DrawRail(projection, rail);
        if (_scene is not { } scene) return;
        var marked = _marquee.Active && _marquee.Moved ? _marquee.Preview : _selection;
        foreach (var ribbon in scene.Ribbons) DrawRibbon(ribbon, NoteVisualSpec.BaseColor(ribbon.Parent.Note.Type));
        foreach (var marker in scene.Markers)
        {
            var inner = marker.Tip + new Vector2(marker.Left ? 12 : -12, 0);
            DrawColoredPolygon([marker.Tip, inner + new Vector2(0, -7), inner + new Vector2(0, 7)],
                NoteVisualSpec.BaseColor(marker.Type));
        }
        foreach (var body in scene.Bodies)
        {
            if (marked.Contains(body.Point.RuntimeId) || marked.Contains(body.Parent.Points[0].RuntimeId))
                DrawRect(body.Bounds.Grow(5).Intersection(body.Clip), UiFonts.Cyan, false, 2f);
        }
        if (_marquee.Active && _marquee.Moved)
        {
            var rail = _marquee.Track;
            Vector2 Point(EditorMarqueeSelection.Point p) => new(projection.X(rail, p.Center), projection.Y(p.Time.ToDouble()));
            var start = Point(_marquee.Start);
            var rect = new Rect2(start, Point(_marquee.End) - start).Abs().Intersection(projection.EditArea(rail));
            if (rect.HasArea())
            {
                DrawRect(rect, new Color(UiFonts.Cyan, .12f));
                DrawRect(rect, UiFonts.Cyan, false, 2);
            }
            DrawString(UiFonts.TechBold, _marquee.Pointer + new Vector2(14, -12), $"{_marquee.Preview.Count}", fontSize: 23, modulate: UiFonts.Cyan);
        }
        var geometry = VisibleGeometry;
        if (geometry is not null) DrawDrag(projection, geometry.Drag, geometry.Intent, geometry.Reason is not null);
        if (PreviewDrag is { } drag && _intent is { } intent) DrawDrag(projection, drag, intent);
        var pending = geometry is { Reason: null };
        foreach (var (visual, _) in _pending.Values)
            if (projection.Shows((EditorTrack)visual.Track) && !projection.Combined)
            {
                DrawPlacement(projection, visual, true);
                pending = true;
            }
        if (_placement is { } preview) DrawPlacement(projection, preview, false);
        DrawStatus(pending, geometry?.Reason);
        const float footer = EditorAuthoredProjection.FooterY;
        DrawRect(new Rect2(0, footer, Size.X, 60), Strip);
        var mode = Tool == "PLACE" ? Label("Inspector." + _type, _type.ToString()) : Tool;
        DrawLine(new(24, footer + 16), new(24, footer + 44), UiFonts.Cyan, 4);
        DrawString(UiFonts.TechBold, new(42, footer + 39), mode, fontSize: 25, modulate: UiFonts.Text);
        DrawString(UiFonts.TechBold, new(240, footer + 39), _modifiers.Snap ? $"1/{_grid}" : "FREE", fontSize: 24, modulate: UiFonts.Cyan);
        if (projection.Combined) DrawRangeButtons();
    }

    private static readonly UnfoldedRange[] RangeOptions = Enum.GetValues<UnfoldedRange>();
    internal static Rect2 RangeButton(UnfoldedRange range) =>
        new(625 + 126 * (int)range, EditorAuthoredProjection.FooterY + 6, 124, 48);

    private void DrawRangeButtons()
    {
        foreach (var range in RangeOptions)
        {
            var text = range switch
            {
                UnfoldedRange.Full => Label("Stage.FullWidth", "FULL"),
                UnfoldedRange.Zoom125 => "125%",
                UnfoldedRange.Zoom150 => "150%",
                UnfoldedRange.Zoom200 => "200%",
                _ => "0 – 5",
            };
            var rect = RangeButton(range);
            var selected = _unfolded.Range == range;
            var ink = _pickup is not null ? UiFonts.Dim : selected ? UiFonts.Cyan : UiFonts.Text;
            DrawRect(rect, new Color(ink, selected ? .16f : .05f));
            if (selected) DrawLine(new(rect.Position.X, rect.End.Y), rect.End, ink, 3);
            DrawString(UiFonts.TechBold, rect.Position + new Vector2(0, 32), text, HorizontalAlignment.Center,
                rect.Size.X, 23, ink);
        }
    }

    private void DrawRail(EditorAuthoredProjection projection, EditorTrack rail)
    {
        const float header = EditorAuthoredProjection.HeaderHeight;
        const float rulerWidth = EditorAuthoredProjection.TimeRulerWidth;
        const float rulerY = EditorAuthoredProjection.JudgeY;
        var column = projection.Column(rail);
        var travel = projection.Travel(rail);
        var span = projection.PositionSpan(rail);
        var rulerEdge = column.Position.X + rulerWidth;
        var label = rail switch
        {
            EditorTrack.Left => Label("stageLeft", "LEFT"),
            EditorTrack.Right => Label("stageRight", "RIGHT"),
            _ => Label("stageCenter", "CENTER"),
        };
        DrawRect(new Rect2(column.Position.X, 0, column.Size.X, header), Strip);
        var accent = rail == EditorTrack.Left ? new Color("76c8ff") : rail == EditorTrack.Right ? new Color("e897bc") : UiFonts.Cyan;
        var x0 = column.Position.X;
        DrawColoredPolygon([new(x0, 0), new(x0 + 178, 0), new(x0 + 160, header - 2), new(x0, header - 2)], new Color(accent, .12f));
        DrawLine(new(x0 + 2, 0), new(x0 + 2, header - 2), accent, 4);
        DrawString(UiFonts.TechBold, new(x0 + 22, 33), label, fontSize: 24, modulate: UiFonts.Text);
        DrawLine(new(x0, header), new(column.End.X, header), new Color(accent, .36f), 1.5f);
        DrawRect(new Rect2(column.Position.X, rulerY, column.Size.X, EditorAuthoredProjection.PositionRulerHeight), Strip);
        if (projection.Combined && rail != EditorTrack.Left)
            DrawLine(column.Position, new(column.Position.X, rulerY + EditorAuthoredProjection.PositionRulerHeight), UiFonts.Line, 2);

        if (travel.HasArea() && projection.Combined)
        {
            DrawRect(travel, new Color("050b18", .42f));
            if (span.HasArea()) DrawRect(new Rect2(span.Position.X, travel.Position.Y, span.Size.X, travel.Size.Y),
                new Color(accent, .085f));
            var first = Math.Ceiling(projection.CenterAt(rail, column.Position.X));
            var last = Math.Floor(projection.CenterAt(rail, column.End.X));
            for (var index = first; index <= last; index++)
            {
                var x = projection.X(rail, index);
                var alpha = index is 0 or 5 ? .52f : index is > 0 and < 5 ? .14f : .08f;
                DrawLine(new(x, travel.Position.Y), new(x, travel.End.Y), new Color(accent, alpha),
                    index is 0 or 5 ? 2 : 1, antialiased: true);
            }
        }
        else if (travel.HasArea() && span.HasArea())
        {
            DrawRect(new Rect2(span.Position.X, travel.Position.Y, span.Size.X, travel.Size.Y), SceneField);
            for (var index = 0; index <= 5; index++)
            {
                var x = projection.X(rail, index);
                if (x < span.Position.X || x > span.End.X + .01f) continue;
                var boundary = index is 0 or 5;
                DrawLine(new(x, travel.Position.Y), new(x, travel.End.Y), new Color(UiFonts.Line, boundary ? .9f : .55f),
                    boundary ? 2 : 1, antialiased: true);
            }
        }

        var guidesEnabled = GuideLevel(rail) != 0;
        var font = UiFonts.Tech;
        var ink = new Color("a8b8cf");
        foreach (var guide in GuideLines(projection, rail))
        {
            var whole = guide.Tick % EditorBarGuideGrid.Subdivisions == 0;
            var beat = guide.Tick % (EditorBarGuideGrid.Subdivisions / 4) == 0;
            var eighth = guide.Tick % (EditorBarGuideGrid.Subdivisions / 8) == 0;
            var sixteenth = guide.Tick % (EditorBarGuideGrid.Subdivisions / 16) == 0;
            var tickLength = whole ? 14 : beat ? 10 : eighth ? 7 : sixteenth ? 5 : 4;
            if (!projection.Combined)
                DrawLine(new(rulerEdge - tickLength, guide.Y), new(rulerEdge, guide.Y),
                    new Color(ink, Math.Min(1, guide.Alpha * 2.4f)), guide.Width, antialiased: true);
            if (DrawsFullWidthGuide(guide.Tick, guidesEnabled))
                DrawLine(new(travel.Position.X, guide.Y), new(travel.End.X, guide.Y), new Color(ink, guide.Alpha), guide.Width, antialiased: true);
            if (guide.Label is not { } text) continue;
            var labelSize = GuideFontSize;
            var availableWidth = rulerWidth - 25;
            var textWidth = font.GetStringSize(text, fontSize: labelSize).X;
            if (textWidth > availableWidth)
            {
                labelSize = Math.Max(12, (int)(labelSize * availableWidth / textWidth));
                textWidth = font.GetStringSize(text, fontSize: labelSize).X;
            }
            if (textWidth > availableWidth && text.IndexOf('+') is var plus && plus >= 0)
            {
                text = text[(plus + 1)..];
                textWidth = font.GetStringSize(text, fontSize: labelSize).X;
            }
            if (textWidth <= availableWidth)
            {
                var baselineShift = (font.GetAscent(labelSize) - font.GetDescent(labelSize)) / 2;
                var origin = new Vector2(rulerEdge - 20 - textWidth, guide.Y + baselineShift);
                DrawRect(new Rect2(origin.X - 3, guide.Y - 2, textWidth + 6, 4), UiFonts.Bg);
                DrawString(font, origin, text,
                    fontSize: labelSize, modulate: whole ? UiFonts.Text : ink);
            }
        }

        DrawPositionRuler(projection, rail, column, rulerY);
        if (projection.Judge is >= header and <= rulerY)
        {
            DrawLine(new(column.Position.X, projection.Judge), new(column.End.X, projection.Judge), new Color(UiFonts.Cyan, .13f), 8);
            DrawLine(new(column.Position.X, projection.Judge), new(column.End.X, projection.Judge), UiFonts.Cyan, 2);
        }
    }

    private const int GuideFontSize = 19;

    private void DrawPositionRuler(EditorAuthoredProjection projection, EditorTrack rail, Rect2 column, float y)
    {
        var left = column.Position.X;
        var right = column.End.X;
        DrawLine(new(left, y), new(right, y), UiFonts.Line, 1);
        var font = UiFonts.Tech;
        var first = Math.Ceiling(projection.CenterAt(rail, left) * 2 - .00001) / 2;
        var intervals = (int)Math.Ceiling(column.Size.X / projection.Unit(rail) * 2);
        for (var i = 0; i <= intervals; i++)
        {
            var value = first + i * .5;
            var x = projection.X(rail, value);
            if (x < left - .01f || x > right + .01f) continue;
            var major = value % 1 == 0;
            DrawLine(new(x, y), new(x, y + (major ? 11 : 6)), new Color(UiFonts.Dim, major ? .85f : .5f), 1.5f);
            if (!major) continue;
            var text = value.ToString("0", CultureInfo.InvariantCulture);
            var textWidth = font.GetStringSize(text, fontSize: GuideFontSize).X;
            if (x - textWidth / 2 >= left && x + textWidth / 2 <= right)
                DrawString(font, new(x - textWidth / 2, y + 37), text, fontSize: GuideFontSize, modulate: UiFonts.Dim);
        }
    }

    private int GuideLevel(EditorTrack rail) => _guideLevels[Array.IndexOf(EditorAuthoredProjection.AllTracks, rail)];

    internal static bool DrawsFullWidthGuide(long tick, bool guidesEnabled) =>
        tick % EditorBarGuideGrid.Subdivisions == 0 ||
        guidesEnabled && tick % (EditorBarGuideGrid.Subdivisions / 16) == 0;

    internal IEnumerable<(long Tick, float Y, float Width, float Alpha, string? Label)> GuideLines(
        EditorAuthoredProjection projection, EditorTrack rail)
    {
        if (!projection.Shows(rail)) yield break;
        const int ticksPerBar = EditorBarGuideGrid.Subdivisions;
        const long maxTick = 1L << 53;
        var level = GuideLevel(rail);
        var pixelsPerTick = projection.PixelsPerBar / ticksPerBar;
        var step = level == 0 ? ticksPerBar : StepFor(6);
        var labelStep = level == 0 ? ticksPerBar : Math.Max(4, StepFor(46));
        var travel = projection.Travel(rail);
        if (!travel.HasArea()) yield break;
        var first = Math.Max(0, Math.Ceiling((projection.BarAt(travel.End.Y) * ticksPerBar - 1e-6) / step) * step);
        if (first > maxTick || !double.IsFinite(first)) yield break;
        var end = Math.Min(maxTick, projection.BarAt(travel.Position.Y) * ticksPerBar + 1e-6);
        for (var tick = (long)first; tick <= end; tick += step)
        {
            var y = projection.Y(tick / (double)ticksPerBar);
            if (y < travel.Position.Y - .01f || y > travel.End.Y + .01f) continue;
            var whole = tick % ticksPerBar == 0;
            var beat = tick % (ticksPerBar / 4) == 0;
            var eighth = tick % (ticksPerBar / 8) == 0;
            var sixteenth = tick % (ticksPerBar / 16) == 0;
            var width = whole ? 2.4f : beat ? 1.7f : eighth ? 1.2f : 1f;
            var alpha = whole && level == 0 ? .32f :
                (whole ? .6f : beat ? .42f : eighth ? .28f : sixteenth ? .18f : .1f) * (level == 1 ? .55f : 1);
            var label = !projection.Combined && tick % labelStep == 0 && y >= EditorAuthoredProjection.HeaderHeight + 13
                ? new EditorBarGuideGrid.Sample(tick, 0).Label : null;
            yield return (tick, y, width, alpha, label);
        }

        int StepFor(float separation)
        {
            var stride = 1;
            while (stride < ticksPerBar && stride * pixelsPerTick < separation) stride *= 2;
            return stride;
        }
    }

    private void DrawRibbon(EditorAuthoredScene.Ribbon ribbon, Color color)
    {
        DrawRibbonFace(ribbon.A, ribbon.B, ribbon.HalfA, ribbon.HalfB, ribbon.Clip, new Color(color, .25f));
        var start = new Vector2(ribbon.A.X - ribbon.HalfA, ribbon.A.Y);
        var end = new Vector2(ribbon.B.X - ribbon.HalfB, ribbon.B.Y);
        DrawClippedRibbonEdge(start, end, ribbon.Clip, new Color(color, .71f));
        start.X = ribbon.A.X + ribbon.HalfA; end.X = ribbon.B.X + ribbon.HalfB;
        DrawClippedRibbonEdge(start, end, ribbon.Clip, new Color(color, .71f));
    }

    private void DrawClippedRibbonEdge(Vector2 a, Vector2 b, Rect2 clip, Color color)
    {
        if (Math.Max(a.X, b.X) < clip.Position.X || Math.Min(a.X, b.X) > clip.End.X) return;
        var x1 = Math.Clamp(a.X, clip.Position.X, clip.End.X);
        var x2 = Math.Clamp(b.X, clip.Position.X, clip.End.X);
        if (a.X != b.X)
        {
            var delta = b - a;
            b = a + delta * ((x2 - a.X) / delta.X);
            a += delta * ((x1 - a.X) / delta.X);
        }
        DrawLine(a, b, color, 1.5f);
    }

    private void DrawRibbonFace(Vector2 a, Vector2 b, float wa, float wb, Rect2 clip, Color color)
    {
        if (a.Y == b.Y || !clip.HasArea() || !a.IsFinite() || !b.IsFinite() || !float.IsFinite(wa) || !float.IsFinite(wb)) return;
        _clipA.Clear(); _clipB.Clear();
        _clipA.Add(new(a.X - wa, a.Y)); _clipA.Add(new(a.X + wa, a.Y));
        _clipA.Add(new(b.X + wb, b.Y)); _clipA.Add(new(b.X - wb, b.Y));
        ClipRibbon(_clipA, _clipB, clip.Position.X, true);
        _clipA.Clear();
        ClipRibbon(_clipB, _clipA, clip.End.X, false);
        if (_clipA.Count >= 3) DrawColoredPolygon(_clipA.ToArray(), color);
    }

    private static void ClipRibbon(List<Vector2> source, List<Vector2> target, float boundary, bool keepGreater)
    {
        if (source.Count == 0) return;
        var a = source[^1];
        foreach (var b in source)
        {
            var insideA = keepGreater ? a.X >= boundary : a.X <= boundary;
            var insideB = keepGreater ? b.X >= boundary : b.X <= boundary;
            if (insideA != insideB) target.Add(new(boundary, a.Y + (b.Y - a.Y) * ((boundary - a.X) / (b.X - a.X))));
            if (insideB) target.Add(b);
            a = b;
        }
    }

    private void DrawBody(Rect2 rect, V2NoteType type, bool node, Color color, float alpha = 1)
    {
        if (rect.HasArea() && rect.IsFinite())
            DrawRect(rect.Grow(3), new Color(color, alpha), false, node ? 2 : 3);
    }

    private void DrawDrag(EditorAuthoredProjection projection, Drag drag, DragIntent intent, bool rejected = false)
    {
        var ink = !rejected && intent.Error is null ? DragInk : InvalidInk;
        if (intent.Error is not null) DrawRect(drag.Hit.Visible.Grow(3), ink, false, 2);
        if (intent.Error is not null && intent.BarDelta == ExactBarTime.Zero && intent.CenterDelta == 0 && intent.Span is null) return;
        if (intent.Error is null && intent.Paths is { } paths)
        {
            _dragRibbons.Clear();
            foreach (var path in paths)
                if (projection.Shows(path.Track)) EditorAuthoredScene.AddGhostRibbons(path, projection, _dragRibbons);
            foreach (var ribbon in _dragRibbons) DrawRibbon(ribbon, ink);
        }
        foreach (var body in DragBodies(projection, drag, intent))
        {
            var rect = body.Bounds.Intersection(projection.Surface(body.Track));
            if (rect.HasArea() && rect.IsFinite()) DrawRect(rect.Grow(3), ink, false, 2.5f);
        }
    }

    private void DrawPlacement(EditorAuthoredProjection projection, EditorPlacementVisual place, bool pending)
    {
        if (!place.IsWritable) return;
        var rail = (EditorTrack)place.Track;
        var color = pending ? DragInk : NoteVisualSpec.BaseColor(place.NoteType);
        var invalid = !place.TailValid || place.TargetPastLine;
        void Body(ExactBarTime time, bool node)
        {
            if (!projection.ShowsBar(time.ToDouble())) return;
            var rect = projection.Bounds(rail, place.NoteType, node, time.ToDouble(), place.Center, place.Width)
                .Intersection(projection.Surface(rail));
            DrawBody(rect, place.NoteType, node, node && invalid ? InvalidInk : color, pending ? .82f : .7f);
        }
        if (place.HasTail && !place.Resizing && place.TailValid)
        {
            var a = Math.Max(projection.Bar, place.Time.ToDouble());
            var b = Math.Min(projection.Bar + projection.VisibleBars, place.TailTime.ToDouble());
            if (a < b)
            {
                var x = projection.X(rail, place.Center);
                var w = projection.RibbonHalf(rail, place.NoteType, place.Width);
                DrawRibbonFace(new Vector2(x, projection.Y(a)), new Vector2(x, projection.Y(b)), w, w,
                    projection.Travel(rail), new Color(color, .28f));
            }
            Body(place.TailTime, true);
        }
        Body(place.Time, false);
        if (!pending)
        {
            var time = place.TailStage ? place.TailTime : place.Time;
            if (projection.ShowsBar(time.ToDouble()))
            {
                var y = projection.Y(time.ToDouble());
                var travel = projection.Travel(rail);
                if (travel.HasArea() && y >= travel.Position.Y && y <= travel.End.Y)
                    DrawLine(new(travel.Position.X, y), new(travel.End.X, y), new Color(invalid ? InvalidInk : color, .48f), 2);
            }
            foreach (var body in _scene!.Bodies)
            {
                if (body.Parent.Track != rail) continue;
                var samePosition = Math.Abs(body.Point.Center - place.Center) <= 1e-6;
                var sameWidth = Math.Abs(body.Point.Width - place.Width) <= 1e-6;
                if (samePosition || sameWidth)
                    DrawRect(body.Visible, new Color(samePosition && sameWidth ? UiFonts.Pink : samePosition ? UiFonts.Cyan : InvalidInk, .65f), false, 2);
            }
        }
    }

    private readonly Control _readout = new() { ZIndex = 8, MouseFilter = MouseFilterEnum.Ignore };

    private void DrawReadout()
    {
        var projection = Projection;
        if (PreviewDrag is { Origin: not null } drag && _intent is { Error: null } move)
        {
            var head = drag.Hit.Point;
            var time = head.Time + move.BarDelta;
            Reticle(drag.Hit.Parent.Track, drag.Hit.Parent.Note.Type, time.ToDouble(), EditorSpatialMath.Add(head.Center, move.CenterDelta),
                head.Width, ExactBarTimeText.Format(time), DragInk);
        }
        if (_placement is not { IsWritable: true, TargetPastLine: false } place) return;
        var rail = (EditorTrack)place.Track;
        var active = place.TailStage ? place.TailTime : place.Time;
        var caption = place.TailStage ? place.TailTimeText : place.HeadTimeText;
        if (place.TailStage && place.TailValid)
        {
            var duration = place.TailTime - place.Time;
            caption += "   Δ " + (duration.IsJsonSafeCanonical ? ExactBarTimeText.Format(duration) :
                duration.ToDouble().ToString("0.######", CultureInfo.InvariantCulture));
        }
        Reticle(rail, place.NoteType, active.ToDouble(), place.Center, place.Width, caption,
            place.TailValid ? NoteVisualSpec.BaseColor(place.NoteType) : InvalidInk);

        void Reticle(EditorTrack track, V2NoteType type, double bar, double center, double width, string beat, Color ink)
        {
            var area = projection.Travel(track);
            if (!area.HasArea() || !projection.ShowsBar(bar)) return;
            var x = projection.X(track, center);
            var y = projection.Y(bar);
            _readout.DrawLine(new(x, area.Position.Y), new(x, area.End.Y), new Color(Colors.White, .60f), 2);
            _readout.DrawCircle(new(x, y), 5, UiFonts.Text);
            var left = "X " + center.ToString("0.######", CultureInfo.InvariantCulture);
            var right = "W " + width.ToString("0.######", CultureInfo.InvariantCulture);
            const int size = 25;
            var font = UiFonts.TechBold;
            float Measure(string value) => font.GetStringSize(value, fontSize: size).X + 22;
            var w = Measure(left);
            var gap = Math.Max(26, projection.Bounds(track, type, false, bar, center, width).Size.X * .5f + 12);
            var edge = gap > 235 || x - w - gap < area.Position.X || x + Measure(right) + gap > area.End.X;
            var dir = y - area.Position.Y < 114 ? 1 : -1;
            Plate(beat, x - Measure(beat) / 2, y + dir * (edge ? 90 : 56), ink.Lightened(.32f));
            if (edge)
            {
                var pair = left + "    " + right;
                Plate(pair, x - Measure(pair) / 2, y + dir * 48, UiFonts.Text);
            }
            else
            {
                Plate(left, x - w - gap, y, ink.Lightened(.4f));
                Plate(right, x + gap, y, UiFonts.Text);
            }
            void Plate(string value, float start, float middle, Color color)
            {
                var widthPx = Math.Min(area.Size.X - 8, Measure(value));
                var px = Math.Clamp(start, area.Position.X + 4, area.End.X - widthPx - 4);
                var py = Math.Clamp(middle, EditorAuthoredProjection.HeaderHeight + 19, EditorAuthoredProjection.JudgeY - 19);
                _readout.DrawRect(new Rect2(px, py - 18, widthPx, 36), new Color("050b18", .9f));
                _readout.DrawString(font, new(px + 11, py + (font.GetAscent(size) - font.GetDescent(size)) / 2),
                    value, HorizontalAlignment.Left, widthPx - 20, size, color);
            }
        }
    }

    private void DrawStatus(bool pending, string? geometryRejection)
    {
        var y = 32f;
        const float rowStart = 198f;
        void Row(string text, Color color)
        {
            var size = UiFonts.Tech.GetStringSize(text, fontSize: 22);
            var box = new Rect2(rowStart, y - 25, size.X + 24, 33);
            DrawRect(box, UiFonts.Panel);
            DrawLine(box.Position, new Vector2(box.Position.X, box.End.Y), color, 2);
            DrawString(UiFonts.Tech, new Vector2(rowStart + 12, y), text, fontSize: 22, modulate: color);
            y += 37;
        }
        if (_pickup is { } held && _intent?.Error is null && _failure is null)
            Row(Label("Placement.Pickup", "Moving note") + "  ·  " + Label("Stage.Mode." + held.Origin?.Mode, held.Origin?.Mode.ToString() ?? ""), DragInk);
        if ((_intent?.Error ?? _failure ?? geometryRejection) is { } failure) Row(failure, InvalidInk);
        if (pending) Row(Label("Placement.Pending", "Waiting for chart update"), DragInk);
        if (_placement is not { } place) return;
        if (!place.IsWritable) { Row(Label("Placement.TimeRange", "This beat cannot be written to the chart"), InvalidInk); return; }
        if (place.TargetPastLine) Row(Label("Placement.PastJudgeLine", "Target passed the visible judgement span · scroll to place"), InvalidInk);
        else if (!place.TailValid) Row(string.Format(CultureInfo.InvariantCulture, Label("Placement.TailTooEarly", "Tail must be at or after {0}"),
            ExactBarTimeText.Format(place.MinimumTailTime!.Value)), InvalidInk);
        else if (place.TailStage) Row(Label("Placement.Tail", "Scroll to locate · click to set tail"), UiFonts.Dim);
        else if (place.Resizing && place.HasTail) Row(Label("Placement.Resize", "Release to scroll"), UiFonts.Dim);
        var risk = EditorSpatialAnalysis.Point((EditorTrack)place.Track, place.NoteType, place.Center, place.Width);
        if (risk != EditorSpatialRisk.None) Row($"[!] {risk}", DragInk);
        if (place.TargetPastLine)
            Row(place.TailStage ? place.TailTimeText : place.HeadTimeText, UiFonts.Text);
    }
}
