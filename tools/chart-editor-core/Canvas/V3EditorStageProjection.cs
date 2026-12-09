using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>All usable new-note targets at one stage point, ordered from the current playhead outwards.</summary>
public sealed record V3PlacementInverse(ExactBarTime Fallback, IReadOnlyList<ExactBarTime> Candidates,
    bool HasPlateau, bool TooManyCandidates);

/// <summary>V3 stage projection and inverse. Existing-note edits never substitute a different motion branch.</summary>
public static class V3EditorStageProjection
{
    private const double DistanceTolerance = 1e-9;

    public static double Distance(V3MotionMap map, Note? note, double target, double current, double player) =>
        (note is not null && map.HoldProjection(note, current) is { } hold
            ? hold.DistanceAt(target) : map.Travel(note, current, target)) * GameplayStageGeometry.BaseFallSpeedPx * player;

    public static Note DisplayAt(Note note, V3MotionMap map, double time)
    {
        var offset = map.PositionOffset(note, time);
        return offset == 0 ? note : Point(note, note.BarTime, note.Second, note.Position + offset, note.Width);
    }

    public static Note Point(Note note, double bar, double second, double position, double width,
        V2RuntimeNoteMetadata? source = null, int? next = null) => new()
    {
        Id = note.Id, SubNoteId = next ?? note.SubNoteId, Track = note.Track, Type = note.Type,
        BarTime = bar, Second = second, BakedSecond = second, Position = position, Width = width,
        SyncNote = note.SyncNote, V2Metadata = source ?? note.V2Metadata,
    };

    /// <summary>New notes can explicitly select the playhead via a rail click. Otherwise a global, unambiguous forward solution is required.</summary>
    public static bool TryPlace(V2RuntimeChartMetadata metadata, Track track, double pixelDistance, double current,
        double player, int grid, bool snap, out ExactBarTime resolved, ExactBarTime? explicitAnchor = null)
    {
        resolved = EditorStagePlacement.ResolveTarget(metadata.BpmTimeline.RuntimeBarAt(current), grid, snap);
        if (Math.Abs(pixelDistance) <= (track == Track.Center ? 7d : 7d / GameplayStageGeometry.SideDistanceScale))
        {
            if (explicitAnchor is { IsJsonSafeCanonical: true } anchor &&
                Math.Abs(metadata.BpmTimeline.RuntimeSecondsAt(anchor) - current) <= DistanceTolerance) resolved = anchor;
            return true;
        }
        if (pixelDistance < 0 || V3MotionMap.For(metadata) is not { } map) return false;
        if (!TryInvert(metadata, map, pixelDistance, current, player, null, out var target)) return false;
        resolved = EditorStagePlacement.ResolveTarget(metadata.BpmTimeline.RuntimeBarAt(target), grid, snap);
        var second = metadata.BpmTimeline.RuntimeSecondsAt(resolved);
        return IsLegalTime(metadata, resolved) && second >= current && map.Travel(null, current, second) >= 0;
    }

    /// <summary>Resolves every visible new-note branch. A zero-speed plateau stays an interval:
    /// the caller must use an explicit playhead/rail anchor rather than inventing a finite candidate.</summary>
    public static V3PlacementInverse ResolvePlacements(V2RuntimeChartMetadata metadata, Track track,
        double pixelDistance, double current, double player, int grid, bool snap, ExactBarTime? explicitAnchor = null)
    {
        var fallback = EditorStagePlacement.ResolveTarget(metadata.BpmTimeline.RuntimeBarAt(current), grid, snap);
        if (Math.Abs(pixelDistance) <= (track == Track.Center ? 7d : 7d / GameplayStageGeometry.SideDistanceScale))
        {
            if (explicitAnchor is { IsJsonSafeCanonical: true } anchor &&
                Math.Abs(metadata.BpmTimeline.RuntimeSecondsAt(anchor) - current) <= DistanceTolerance) fallback = anchor;
            return new(fallback, [fallback], false, false);
        }
        if (pixelDistance < 0 || V3MotionMap.For(metadata) is not { } map)
            return new(fallback, [], false, false);
        Invert(metadata, map, pixelDistance, current, player, null, out var roots, out var plateau, out var overflow);
        if (overflow) return new(fallback, [], plateau, true);
        var candidates = roots.Select(root => EditorStagePlacement.ResolveTarget(
                metadata.BpmTimeline.RuntimeBarAt(root), grid, snap))
            .Where(target => IsLegalTime(metadata, target) && metadata.BpmTimeline.RuntimeSecondsAt(target) >= current &&
                map.Travel(null, current, metadata.BpmTimeline.RuntimeSecondsAt(target)) >= 0)
            .Distinct().OrderBy(metadata.BpmTimeline.RuntimeSecondsAt).ToArray();
        return new(fallback, candidates, plateau, false);
    }

    public static bool TryRetime(V2RuntimeChartMetadata metadata, Note note, double pixels, double current,
        double player, out double targetBar)
    {
        targetBar = note.V2Metadata?.ExactTime.ToDouble() ?? note.BarTime;
        if (note.V2Metadata is { SourceType: V2NoteType.Hold, IsPathNode: true } ||
            V3MotionMap.For(metadata) is not { } map) return false;
        if (!TryInvert(metadata, map, pixels, current, player, note.Second, out var second)) return false;
        targetBar = metadata.BpmTimeline.RuntimeBarAt(second);
        return double.IsFinite(targetBar);
    }

    public static bool InsertionChangesMotion(V2PathNote path, ExactBarTime target)
    {
        if (target <= path.Time || target >= path.EndTime) return false;
        for (var index = 0; index < path.Nodes.Count; index++)
        {
            var next = path.Nodes[index];
            if (next.Time == target) return false;
            if (next.Time > target)
                return next.PositionKeys.Count != 0 ||
                    (index == 0 ? path.HeadPositionKeys : path.Nodes[index - 1].PositionKeys).Count != 0;
        }
        return false;
    }

    public static bool IsUsableRetime(V2RuntimeChartMetadata metadata, Note note, ExactBarTime exact,
        double current, double player)
    {
        if (!exact.IsJsonSafeCanonical || V3MotionMap.For(metadata) is not { } map) return false;
        var target = metadata.BpmTimeline.RuntimeSecondsAt(exact);
        if (target < current || Distance(map, note, target, current, player) < 0) return false;
        var cuts = new List<double>();
        map.AddTravelCuts(note, Math.Min(target, note.Second), Math.Max(target, note.Second), cuts, extremaOnly: true);
        cuts.Sort();
        return SameBranch(map, cuts, note.Second, target);
    }

    private static bool IsLegalTime(V2RuntimeChartMetadata metadata, ExactBarTime time) =>
        time.IsJsonSafeCanonical &&
        Math.Abs(metadata.BpmTimeline.RuntimeSecondsAt(time)) <= V2Format.MaxMotionAudioSeconds &&
        Math.Abs(metadata.BpmTimeline.ToSeconds(time)) <= V2Format.MaxMotionAudioSeconds;

    private static bool TryInvert(V2RuntimeChartMetadata metadata, V3MotionMap map, double pixels, double current,
        double player, double? original, out double selected)
    {
        selected = 0;
        Invert(metadata, map, pixels, current, player, original, out var roots, out var plateau, out var overflow);
        if (plateau || overflow || roots.Count != 1) return false;
        selected = roots[0];
        return true;
    }

    private static void Invert(V2RuntimeChartMetadata metadata, V3MotionMap map, double pixels, double current,
        double player, double? original, out List<double> resolvedRoots, out bool plateauResult, out bool overflowResult)
    {
        const int maximumNewPlacementRoots = 32;
        var roots = new List<double>(2);
        var plateau = false;
        var overflow = false;
        resolvedRoots = roots;
        plateauResult = overflowResult = false;
        if (!double.IsFinite(pixels) || !(player > 0) || !double.IsFinite(current)) return;
        var delta = pixels / (GameplayStageGeometry.BaseFallSpeedPx * player);
        var bpm = metadata.BpmTimeline;
        var zero = bpm.RuntimeSecondsAt(0);
        var earliest = original is null ? Math.Max(zero, current) : zero;
        var events = metadata.SourceChart.ScrollSpeeds;
        var lastBar = events.Count == 0 ? 0 : events[^1].Time.ToDouble();
        var last = Math.Max(Math.Max(current, earliest), Math.Max(original ?? earliest, bpm.RuntimeSecondsAt(lastBar)));
        var tail = last + Math.Max(1, Math.Abs(last) * 1e-10);
        if (!double.IsFinite(tail) || tail <= earliest) return;
        var cuts = new List<double> { earliest, tail };
        if (original is { } origin && origin > earliest && origin < tail) cuts.Add(origin);
        map.AddTravelCuts(null, earliest, tail, cuts, extremaOnly: true);
        cuts.Sort();
        for (var i = 1; i < cuts.Count; i++)
        {
            var a = cuts[i - 1]; var b = cuts[i];
            if (b <= a) continue;
            var x = map.Travel(null, current, a) - delta;
            var y = map.Travel(null, current, b) - delta;
            var equalX = Math.Abs(x) <= DistanceTolerance;
            var equalY = Math.Abs(y) <= DistanceTolerance;
            if (equalX && equalY && Math.Abs(map.Travel(null, a, b)) <= DistanceTolerance)
            {
                if (original is null || SameBranch(map, cuts, original.Value, (a + b) * .5)) plateau = true;
            }
            else if (equalX) Add(a);
            else if (equalY) Add(b);
            else if (Math.Sign(x) != Math.Sign(y))
            {
                var lo = a; var hi = b;
                for (var iteration = 0; iteration < 56; iteration++)
                {
                    var m = lo + (hi - lo) * .5;
                    if (m == lo || m == hi) break;
                    if (Math.Sign(map.Travel(null, current, m) - delta) == Math.Sign(x)) lo = m; else hi = m;
                }
                Add(lo + (hi - lo) * .5);
            }
        }
        var slope = map.SpeedAt(null, tail);
        var remaining = delta - map.Travel(null, current, tail);
        if (slope != 0 && remaining / slope > 0) Add(tail + remaining / slope);
        else if (slope == 0 && Math.Abs(remaining) <= DistanceTolerance &&
            (original is null || SameBranch(map, cuts, original.Value, tail))) plateau = true;
        plateauResult = plateau;
        overflowResult = overflow;

        void Add(double root)
        {
            if (!double.IsFinite(root) || roots.Any(existing => Math.Abs(existing - root) <= 1e-8) ||
                original is { } start && !SameBranch(map, cuts, start, root)) return;
            if (original is null && roots.Count >= maximumNewPlacementRoots) { overflow = true; return; }
            roots.Add(root);
        }
    }

    private static bool SameBranch(V3MotionMap map, List<double> cuts, double start, double end)
    {
        var a = Math.Min(start, end); var b = Math.Max(start, end);
        if (b - a <= 1e-8) return true;
        var sign = 0;
        foreach (var cut in cuts)
        {
            if (cut <= a || cut >= b) continue;
            if (!Observe(cut)) return false;
        }
        return Observe(b);

        bool Observe(double next)
        {
            var rate = Math.Sign(map.Travel(null, a, next));
            a = next;
            if (rate == 0 || sign != 0 && sign != rate) return false;
            sign = rate;
            return true;
        }
    }
}
