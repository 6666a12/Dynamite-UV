using Avalonia;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal enum TimelineRowKind { Notes, Scroll, Speed, Position, ScrollPlot }
internal readonly record struct TimelineRow(TimelineRowKind Kind, Rect Bounds, EditorTrack? Track = null)
{
    internal double Center => Bounds.Y + Bounds.Height / 2;
}

internal sealed class TimelineFrame(Size size, TimelineBarWindow window, IReadOnlyList<EditorTrack> tracks,
    bool motion, bool compactPosition, bool plot)
{
    internal Size Size { get; } = size;
    internal TimelineBarWindow Window { get; } = window;
    internal double Gutter { get; } = Math.Min(120, Math.Max(64, size.Width * .28));
    internal double Right { get; } = Math.Max(1, size.Width - 8);
    internal double Scale => Math.Max(1, Right - Gutter) / Math.Max(double.Epsilon, Window.End - Window.Start);
    internal const double OverviewHeight = 12;
    internal bool Compact => Size.Height < 128;
    internal double RulerBottom => Compact ? 28 : 32;
    internal Rect TimeArea => new(Gutter, OverviewHeight, Math.Max(1, Right - Gutter), Math.Max(0, Size.Height - OverviewHeight));
    internal double X(double bar) => Gutter + (bar - Window.Start) * Scale;
    internal double Fraction(double x) => Math.Clamp((x - Gutter) / Math.Max(1, Right - Gutter), 0, 1);
    internal IReadOnlyList<TimelineRow> Rows => _rows ??= BuildRows();
    private List<TimelineRow>? _rows;

    private List<TimelineRow> BuildRows()
    {
        var result = new List<TimelineRow>(7);
        var y = RulerBottom;
        var usable = Math.Max(0, Size.Height - y);
        var rowHeight = Compact ? 16 : 20;
        var plotFits = plot && usable >= 136;
        var local = motion && usable >= 64;
        var noteBudget = Compact ? (local ? 36 : 52) : (local ? 48 : 88);
        var noteTotal = Math.Min(noteBudget, Math.Max(12, usable - rowHeight * (local ? Compact ? 2 : 3 : 1)));
        foreach (var track in tracks) Add(TimelineRowKind.Notes, noteTotal / tracks.Count, track);
        Add(TimelineRowKind.Scroll, rowHeight);
        if (local)
        {
            if (!Compact || !compactPosition) Add(TimelineRowKind.Speed, rowHeight);
            if (!Compact || compactPosition) Add(TimelineRowKind.Position, rowHeight);
        }
        if (plotFits) Add(TimelineRowKind.ScrollPlot, Math.Max(0, Size.Height - y));
        return result;

        void Add(TimelineRowKind kind, double height, EditorTrack? track = null)
        {
            height = Math.Min(height, Size.Height - y);
            if (height < 1) return;
            result.Add(new(kind, new Rect(0, y, Size.Width, height), track));
            y += height;
        }
    }
}

internal enum TimelineGlyph { Head, Body, Node, Judge, Tail, Event }
internal sealed record TimelineMark(TimelineTarget Target, TimelineRow Row, TimelineGlyph Glyph, Point Point, double EndX = 0,
    V2NoteType NoteType = V2NoteType.Tap, double Value = 0)
{
    private double RadiusY => Math.Min(Row.Bounds.Height / 2, Glyph == TimelineGlyph.Body ? 3 : 5);
    internal bool Hit(Point p) => p.Y >= Row.Bounds.Y && p.Y < Row.Bounds.Bottom && Math.Abs(p.Y - Point.Y) <= RadiusY &&
        (Glyph == TimelineGlyph.Body ? p.X >= Point.X && p.X <= EndX : Math.Abs(p.X - Point.X) <= 5);
    internal double Distance(Point p)
    {
        var dx = p.X - Point.X; var dy = p.Y - Point.Y;
        return Glyph == TimelineGlyph.Body ? 100 + Math.Abs(dy) : dx * dx + dy * dy;
    }
}
