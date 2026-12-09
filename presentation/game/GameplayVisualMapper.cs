using Godot;
using DynamiteUniverse.Shared.Chart;

namespace DynamiteUniverse.Game;

/// <summary>Shared note geometry and sustain-link rendering rules for gameplay and DynaMaker UV.</summary>
public static class GameplayVisualMapper
{
    public const float BaseFallSpeedPx = GameplayStageGeometry.BaseFallSpeedPx;
    public const float SideLeadPx = GameplayStageGeometry.SideLeadPx;

    // mirrored 显式传入：映射本体在 GameplayStageGeometry，调用方决定是否读镜像设置
    // （客户端传 GameplayMirror.Enabled，编辑器预览恒为 false）。
    public static Vector2 PositionAt(Note note, float remainingPx, bool mirrored = false)
    {
        var (track, center) = GameplayStageGeometry.MirroredDisplay(
            note.Track, note.Position + note.Width * .5, mirrored);
        return GameplayStageGeometry.PositionAt(track, center, remainingPx)
            is var p ? new Vector2(p.X, p.Y) : Vector2.Zero;
    }

    public static Vector2 SizeFor(Note note) => SizeFor(note.Type, note.Track, note.Width);

    /// <summary>Final on-stage bounds after the NoteView orientation transform. Side-track
    /// sizes are already expressed in stage axes; callers must not swap them a second time.</summary>
    public static Rect2 BoundsAt(Note note, float remainingPx, bool mirrored = false, float grow = 0f)
    {
        var size = SizeFor(note);
        var bounds = new Rect2(PositionAt(note, remainingPx, mirrored) - size * .5f, size);
        return grow == 0f ? bounds : bounds.Grow(grow);
    }

    public static Vector2 SizeFor(NoteType type, Track track, double width)
    {
        if (track == Track.Center)
        {
            var axis = GameplayStageGeometry.CenterWidthPx(width);
            return type switch
            {
                NoteType.HoldHead or NoteType.HoldNode => new Vector2(axis, 26f),
                NoteType.MixerHead or NoteType.MixerNode => new Vector2(axis, 24f),
                NoteType.BarLine => new Vector2(axis, 6f),
                _ => new Vector2(axis, 24f),
            };
        }

        if (type == NoteType.BarLine)
            return new Vector2(10f, Mathf.Max(12f, (float)width *
                GameplayStageGeometry.SidePositionUnitPx * GameplayStageGeometry.NoteVisualScale));

        return new Vector2(17f, Mathf.Max(12f, (float)width *
            GameplayStageGeometry.SideNoteLengthUnitPx * GameplayStageGeometry.NoteVisualScale));
    }

    public static Color ColorFor(Note note) => NoteVisualSpec.BaseColor(note.Type);
    public static Color LinkColorFor(Note note) => NoteVisualSpec.LinkColor(note.Type);

    public static float LinkHalfFor(Note note) => LinkHalfFor(note.Type, note.Track, note.Width);

    internal static float LinkHalfFor(NoteType type, Track track, double width)
    {
        if (type is NoteType.HoldHead or NoteType.HoldNode)
            return track == Track.Center
                ? Mathf.Max(4f, (float)width * GameplayStageGeometry.CenterUnitPx * .4f)
                : Mathf.Max(6f, (float)width * GameplayStageGeometry.SideNoteLengthUnitPx * .5f *
                    GameplayStageGeometry.NoteVisualScale);
        if (type is NoteType.MixerHead or NoteType.MixerNode)
            return 5f;
        return track == Track.Center
            ? Mathf.Max(4f, (float)width * GameplayStageGeometry.CenterUnitPx * .4f)
            : 4f;
    }

    public static bool ClipToJudgeLine(Track track, ref Vector2 a, ref Vector2 b,
        ref float wa, ref float wb, bool mirrored = false)
    {
        track = GameplayStageGeometry.MirroredTrack(track, mirrored);
        bool Beyond(Vector2 point) => track switch
        {
            Track.Center => point.Y > GameplayStageGeometry.CenterLineY,
            Track.Left => point.X < GameplayStageGeometry.LeftLineX,
            _ => point.X > GameplayStageGeometry.RightLineX,
        };

        if (Beyond(b)) return false;
        if (!Beyond(a)) return true;

        var denominator = track switch
        {
            Track.Center => b.Y - a.Y,
            Track.Left or Track.Right => b.X - a.X,
            _ => 0f,
        };
        if (Mathf.IsZeroApprox(denominator)) return false;
        var numerator = track switch
        {
            Track.Center => GameplayStageGeometry.CenterLineY - a.Y,
            Track.Left => GameplayStageGeometry.LeftLineX - a.X,
            _ => GameplayStageGeometry.RightLineX - a.X,
        };
        var k = numerator / denominator;
        a += (b - a) * k;
        wa += (wb - wa) * k;
        return true;
    }

    public static Vector2[] LinkPolygon(Track track, Vector2 a, Vector2 b, float wa, float wb)
    {
        var polygon = new Vector2[4];
        WriteLinkPolygon(track, a, b, wa, wb, polygon);
        return polygon;
    }

    // 写入调用方持有的缓冲（长度 >= 4），复用数组避免每帧分配；缓冲不足时先扩容再调用。
    public static void WriteLinkPolygon(Track track, Vector2 a, Vector2 b, float wa, float wb,
        Vector2[] buffer)
    {
        if (track == Track.Center)
        {
            buffer[0] = new Vector2(a.X - wa, a.Y);
            buffer[1] = new Vector2(a.X + wa, a.Y);
            buffer[2] = new Vector2(b.X + wb, b.Y);
            buffer[3] = new Vector2(b.X - wb, b.Y);
        }
        else
        {
            buffer[0] = new Vector2(a.X, a.Y - wa);
            buffer[1] = new Vector2(b.X, b.Y - wb);
            buffer[2] = new Vector2(b.X, b.Y + wb);
            buffer[3] = new Vector2(a.X, a.Y + wa);
        }
    }

    public static Vector2[] LinkFrame(Track track, Vector2 a, Vector2 b, float wa, float wb)
    {
        var frame = new Vector2[5];
        WriteLinkFrame(track, a, b, wa, wb, frame);
        return frame;
    }

    // 写入调用方持有的缓冲（长度 >= 5），复用数组避免每帧分配；缓冲不足时先扩容再调用。
    public static void WriteLinkFrame(Track track, Vector2 a, Vector2 b, float wa, float wb,
        Vector2[] buffer)
    {
        WriteLinkPolygon(track, a, b, wa, wb, buffer);
        buffer[4] = buffer[0];
    }

    public static Vector2[] LinkRibbon(Track track, IReadOnlyList<Vector2> points, IReadOnlyList<float> halfWidths)
    {
        if (points.Count != halfWidths.Count || points.Count < 2) return Array.Empty<Vector2>();
        var polygon = new Vector2[points.Count * 2];
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var half = halfWidths[i];
            if (track == Track.Center)
            {
                polygon[i] = new Vector2(point.X - half, point.Y);
                polygon[polygon.Length - 1 - i] = new Vector2(point.X + half, point.Y);
            }
            else
            {
                polygon[i] = new Vector2(point.X, point.Y - half);
                polygon[polygon.Length - 1 - i] = new Vector2(point.X, point.Y + half);
            }
        }
        return polygon;
    }

    public static Vector2[] LinkRibbonFrame(Track track, IReadOnlyList<Vector2> points, IReadOnlyList<float> halfWidths)
    {
        if (points.Count != halfWidths.Count || points.Count < 2) return Array.Empty<Vector2>();
        var edge = new Vector2[points.Count * 2];
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var half = halfWidths[i];
            edge[i] = track == Track.Center ? new Vector2(point.X - half, point.Y) : new Vector2(point.X, point.Y - half);
            edge[edge.Length - 1 - i] = track == Track.Center ? new Vector2(point.X + half, point.Y) : new Vector2(point.X, point.Y + half);
        }
        return edge;
    }
}
