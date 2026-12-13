using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor;

internal enum UnfoldedRange { Full, Zoom125, Zoom150, Zoom200, Recommended }

internal readonly record struct UnfoldedViewport(UnfoldedRange Range, float Left = 0, float Center = 0, float Right = 0)
{
    internal float Offset(EditorTrack track) => track switch
    {
        EditorTrack.Left => Left, EditorTrack.Center => Center, _ => Right,
    };

    internal UnfoldedViewport Shift(EditorTrack track, float delta) => track switch
    {
        EditorTrack.Left => this with { Left = Left + delta },
        EditorTrack.Center => this with { Center = Center + delta },
        _ => this with { Right = Right + delta },
    };
}

/// <summary>One invertible authored projection. Rail geometry follows the frozen gameplay
/// position and visual-width mappings; authored bars remain independent of runtime scrolling.</summary>
internal readonly record struct EditorAuthoredProjection(
    StageViewMode Mode, double Bar, Vector2 Pan, double VisibleBars = EditorAuthoredProjection.DefaultVisibleBars,
    UnfoldedViewport Viewport = default)
{
    internal const double DefaultVisibleBars = 1.6d;
    internal const double MinVisibleBars = DefaultVisibleBars / 4;
    internal const double MaxVisibleBars = DefaultVisibleBars * 4;
    internal const float DesignWidth = GameplayStageGeometry.DesignWidth;
    internal const float DesignHeight = GameplayStageGeometry.DesignHeight;
    internal const float HeaderHeight = 48;
    internal const float FooterY = DesignHeight - 60;
    internal const float JudgeY = FooterY - PositionRulerHeight;
    internal const float BodyOverhang = 14;
    internal const float DesignTravel = JudgeY - HeaderHeight;
    internal const float TimeRulerWidth = 92;
    internal const float PositionRulerHeight = 52;
    private const float SingleSideUnit = DesignWidth * GameplayStageGeometry.SideUnitPx / DesignHeight;
    private const float SingleSideOrigin = (DesignHeight - GameplayStageGeometry.SideY0) * DesignWidth / DesignHeight;
    // Leave room for edge notes and the 40px vertical translation of the effects stage.
    private const float UnfoldedRailInset = 22;
    private const float AvailableWidth = DesignWidth - 6 * UnfoldedRailInset;
    private const float FullScale = AvailableWidth / (DesignWidth + 2 * DesignHeight);
    private const float RecommendedScale = AvailableWidth /
        (5 * (GameplayStageGeometry.CenterUnitPx + 2 * GameplayStageGeometry.SideUnitPx));
    internal static readonly EditorTrack[] AllTracks = [EditorTrack.Left, EditorTrack.Center, EditorTrack.Right];
    internal bool Combined => Mode == StageViewMode.Unfolded;
    internal float Scale => !Combined ? 1 : Viewport.Range switch
    {
        UnfoldedRange.Recommended => RecommendedScale,
        UnfoldedRange.Zoom125 => FullScale * 1.25f,
        UnfoldedRange.Zoom150 => FullScale * 1.5f,
        UnfoldedRange.Zoom200 => FullScale * 2,
        _ => FullScale,
    };
    internal float PixelsPerBar => DesignTravel / (float)VisibleBars;
    internal float Judge => JudgeY + Pan.Y;
    internal float Top => Judge - DesignTravel;
    internal IEnumerable<EditorTrack> Tracks => Mode.SingleTrack() is { } track ? [track] : AllTracks;
    internal bool Shows(EditorTrack track) => Combined || Mode.SingleTrack() == track;
    internal float Unit(EditorTrack track) => Combined ? NativeUnit(track) * Scale
        : track == EditorTrack.Center ? GameplayStageGeometry.CenterUnitPx : SingleSideUnit;
    private float WidthScale(EditorTrack track) => Unit(track) / NativeUnit(track);
    internal float Y(double bar) => Judge - (float)((bar - Bar) * PixelsPerBar);
    internal double BarAt(float y) => Bar + (Judge - (double)y) / PixelsPerBar;
    internal float X(EditorTrack track, double center) => X0(track) + (float)(center * Unit(track));
    internal double CenterAt(EditorTrack track, float x) => (x - (double)X0(track)) / Unit(track);
    private float X0(EditorTrack track)
    {
        if (!Combined) return Pan.X + (track == EditorTrack.Center ? GameplayStageGeometry.CenterX0 : SingleSideOrigin);
        var column = Column(track);
        var origin = Viewport.Range == UnfoldedRange.Recommended ? -2.5f * NativeUnit(track)
            : track == EditorTrack.Center ? GameplayStageGeometry.CenterX0 - DesignWidth / 2
            : DesignHeight / 2 - GameplayStageGeometry.SideY0;
        return column.GetCenter().X + origin * Scale + Viewport.Offset(track);
    }

    private static float NativeUnit(EditorTrack track) => track == EditorTrack.Center
        ? GameplayStageGeometry.CenterUnitPx : GameplayStageGeometry.SideUnitPx;

    internal Rect2 Column(EditorTrack track)
    {
        if (!Combined) return new(Vector2.Zero, new(DesignWidth, DesignHeight));
        var side = (Viewport.Range == UnfoldedRange.Recommended
            ? 5 * GameplayStageGeometry.SideUnitPx * RecommendedScale : DesignHeight * FullScale) + 2 * UnfoldedRailInset;
        var center = DesignWidth - 2 * side;
        var start = track switch { EditorTrack.Left => 0, EditorTrack.Center => side, _ => DesignWidth - side };
        return new(start, 0, track == EditorTrack.Center ? center : side, DesignHeight);
    }

    internal Rect2 EditArea(EditorTrack track)
    {
        var column = Column(track);
        return new(column.Position.X, HeaderHeight, column.Size.X, JudgeY - HeaderHeight);
    }

    internal Rect2 Travel(EditorTrack track) => EditArea(track).Intersection(new Rect2(0, Top, DesignWidth, DesignTravel));
    internal Rect2 Surface(EditorTrack track) => Travel(track).GrowIndividual(0, BodyOverhang, 0, BodyOverhang)
        .Intersection(EditArea(track).GrowIndividual(0, 0, 0, BodyOverhang));

    internal Rect2 PositionSpan(EditorTrack track) => new Rect2(X(track, 0), HeaderHeight, 5 * Unit(track), JudgeY - HeaderHeight)
        .Intersection(EditArea(track));

    internal EditorTrack? TrackAt(Vector2 point)
    {
        if (point.X < 0 || point.X >= DesignWidth) return null;
        if (!Combined) return Mode.SingleTrack();
        return point.X < Column(EditorTrack.Center).Position.X ? EditorTrack.Left
            : point.X < Column(EditorTrack.Right).Position.X ? EditorTrack.Center : EditorTrack.Right;
    }

    internal Rect2 Bounds(EditorTrack track, V2NoteType type, bool node, double bar, double center, double width)
    {
        var runtimeTrack = track == EditorTrack.Center ? Track.Center : Track.Left;
        var size = GameplayVisualMapper.SizeFor(RuntimeType(type, node), runtimeTrack, width);
        if (runtimeTrack != Track.Center) size = new(size.Y, size.X);
        size.X *= WidthScale(track);
        var position = new Vector2(X(track, center), Y(bar));
        return new Rect2(position - size * .5f, size);
    }

    internal float VisualWidthUnit(EditorTrack track, V2NoteType type = V2NoteType.Tap) => (track == EditorTrack.Center
        ? GameplayStageGeometry.CenterUnitPx : type == V2NoteType.BarLine
        ? GameplayStageGeometry.SidePositionUnitPx : GameplayStageGeometry.SideNoteLengthUnitPx) *
        GameplayStageGeometry.NoteVisualScale * WidthScale(track);

    internal float RibbonHalf(EditorTrack track, V2NoteType type, double width)
    {
        if (type == V2NoteType.Mixer) return 5;
        return track == EditorTrack.Center
            ? Mathf.Max(4f * Scale, (float)(width * Unit(track) * .4))
            : Mathf.Max(6f * Scale, (float)(width * VisualWidthUnit(track) * .5));
    }

    internal bool ShowsBar(double bar) => bar >= Bar - 1e-6 && bar <= Bar + VisibleBars + 1e-6 &&
        Y(bar) is >= HeaderHeight and <= JudgeY;

    internal static ExactBarTime TargetTime(double bar, int grid, bool snap)
    {
        var exact = PointerDelta(Math.Max(0, bar));
        return snap ? EditorGeometry.Snap(exact, grid) : exact;
    }

    internal static ExactBarTime PointerDelta(double bars) => ExactBarTime.FromFraction(
        new System.Numerics.BigInteger(Math.Round(bars * 1_000_000d)), 1_000_000);

    internal static NoteType RuntimeType(V2NoteType type, bool node) => type switch
    {
        V2NoteType.Tap => NoteType.Tap, V2NoteType.Drag => NoteType.Drag, V2NoteType.ExTap => NoteType.ExTap,
        V2NoteType.Mine => NoteType.Mine, V2NoteType.BarLine => NoteType.BarLine,
        V2NoteType.Hold => node ? NoteType.HoldNode : NoteType.HoldHead,
        _ => node ? NoteType.MixerNode : NoteType.MixerHead,
    };
}
