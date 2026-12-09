using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;
using Godot;

namespace DynamiteUniverse.Editor;

/// <summary>A hit on a rendered sustain face, with progress along the real, unclipped link.</summary>
internal readonly record struct EditorPathBodyHit(Note From, Note To, double Progress, double? SourceStart = null, double? SourceEnd = null)
{
    internal static float TravelAxis(Track track, Vector2 point) => track == Track.Center ? point.Y : point.X;
    private static double WidthAxis(Track track, Vector2 point) => track == Track.Center ? point.X : point.Y;

    internal static EditorPathBodyHit? Pick(Vector2 point, Note from, Note to, ReadOnlySpan<Vector2> polygon,
        Vector2 translation, float unclippedStart)
    {
        if (polygon.Length != 4 || from.SubNoteId != to.Id || from.Track != to.Track || from.Second >= to.Second ||
            from.V2Metadata is not { SourceType: V2NoteType.Hold or V2NoteType.Mixer } source ||
            to.V2Metadata?.ParentSourceId != source.ParentSourceId) return null;

        var visible = FaceProgress(point, from.Track, polygon, translation);
        if (visible is null) return null;
        var axis = (double)TravelAxis(from.Track, point);
        var end = TravelAxis(from.Track, polygon[2] + translation);
        // Recover time on the real v2 edge instead of rerunning the full stage inverse.
        var progress = (axis - unclippedStart) / (end - unclippedStart);
        return progress is >= 0d and <= 1d ? new(from, to, progress) : null;
    }

    internal static EditorPathBodyHit? PickV3(Vector2 point, Note from, Note to, ReadOnlySpan<Vector2> polygon,
        double startSecond, double endSecond)
    {
        if (polygon.Length != 4 || from.Track != to.Track || startSecond >= endSecond ||
            from.V2Metadata is not { SourceType: V2NoteType.Hold or V2NoteType.Mixer } source ||
            to.V2Metadata?.ParentSourceId != source.ParentSourceId) return null;
        return FaceProgress(point, from.Track, polygon, Vector2.Zero) is { } progress
            ? new(from, to, progress, startSecond, endSecond) : null;
    }

    private static double? FaceProgress(Vector2 point, Track track, ReadOnlySpan<Vector2> polygon, Vector2 translation)
    {
        // Vertices use GameplayVisualMapper.WriteLinkPolygon's winding. The two ends sit on
        // constant travel-axis slices, so testing their interpolated width tests the actual face.
        var center = track == Track.Center;
        var a = polygon[0] + translation;
        var b = polygon[2] + translation;
        var axis = (double)TravelAxis(track, point);
        var start = (double)TravelAxis(track, a);
        var end = (double)TravelAxis(track, b);
        var visible = (axis - start) / (end - start);
        if (!(visible is >= 0d and <= 1d)) return null; // Includes zero-area step joins.
        var lowA = WidthAxis(track, a);
        var lowB = WidthAxis(track, polygon[center ? 3 : 1] + translation);
        var highA = WidthAxis(track, polygon[center ? 1 : 3] + translation);
        var highB = WidthAxis(track, b);
        var across = WidthAxis(track, point);
        if (across < lowA + (lowB - lowA) * visible || across > highA + (highB - highA) * visible) return null;

        return visible;
    }

    internal StagePathAddRequest ResolveInsertion(V2BpmTimeline bpm, int gridDivisor, bool snap, V3MotionMap? motion = null)
    {
        var source = From.V2Metadata!;
        // Preserve exact existing endpoints (e.g. 1/3) instead of rounding a click on a knot
        // into a second node just beside it. Only interpolated pointer positions need the mouse budget.
        var start = SourceStart ?? From.Second; var end = SourceEnd ?? To.Second;
        ExactBarTime? endpoint = Progress == 0d && start == From.Second ? source.ExactTime :
            Progress == 1d && end == To.Second ? To.V2Metadata!.ExactTime : null;
        if (endpoint is { IsJsonSafeCanonical: true } exact)
            return new(source.ParentSourceId, snap ? EditorGeometry.Snap(exact, gridDivisor) : exact);
        var second = start + (end - start) * Progress;
        if (motion is not null && source.SourceType != V2NoteType.Hold)
        {
            var travel = motion.Travel(From, start, end);
            if (travel != 0)
            {
                var lo = start; var hi = end;
                for (var i = 0; i < 48; i++)
                {
                    var middle = lo + (hi - lo) * .5;
                    if (middle == lo || middle == hi) break;
                    if (motion.Travel(From, start, middle) / travel < Progress) lo = middle;
                    else hi = middle;
                }
                second = lo + (hi - lo) * .5;
            }
        }
        return new(source.ParentSourceId, EditorStagePlacement.ResolveTarget(bpm.RuntimeBarAt(second), gridDivisor, snap));
    }
}
