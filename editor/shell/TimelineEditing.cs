using System.Numerics;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal enum TimelineTargetKind { Note, PathNode, Scroll, Motion }
internal enum TimelineEditOperation { Add, Change, Delete }

/// <summary>Entity keys are not display IDs. V3 keys have no model ID; owner, track and unique offset
/// identify a row within its captured immutable track baseline.</summary>
internal sealed record TimelineTarget(TimelineTargetKind Kind, EditorEntityKey ChartKey, ExactBarTime Time,
    EditorEntityKey? NoteKey = null, EditorEntityKey? NodeKey = null, EditorEntityKey? ScrollKey = null,
    V3EditorMotionTrack? MotionTrack = null, ExactBarTime? Offset = null, string? NoteId = null, string? NodeId = null)
{
    internal bool SameEntity(TimelineTarget? other) => other is not null && Kind == other.Kind && ChartKey == other.ChartKey &&
        NoteKey == other.NoteKey && NodeKey == other.NodeKey && ScrollKey == other.ScrollKey &&
        MotionTrack == other.MotionTrack && Offset == other.Offset;
}

internal sealed record TimelineEventParameters(double Value, V2ScrollCurve? Curve = null, string? Expression = null);
internal sealed record TimelineEventPoint(TimelineTarget Target, TimelineEventParameters Parameters)
{
    internal double Bar => Target.Time.ToDouble();
}

internal sealed class TimelineEventLane(TimelineTarget scope, ExactBarTime anchor, ExactBarTime? lastOffset,
    double fallback, TimelineEventPoint[] points, V3MotionKey[]? motionKeys = null)
{
    internal TimelineTarget Scope { get; } = scope;
    internal ExactBarTime Anchor { get; } = anchor;
    internal double Fallback { get; } = fallback;
    internal ExactBarTime? LastOffset { get; } = lastOffset;
    internal TimelineEventPoint[] Points { get; } = points;
    internal V3MotionKey[]? MotionKeys { get; } = motionKeys;
    private readonly double[] _bars = points.Select(point => point.Bar).ToArray();
    internal IReadOnlyList<double> Bars => _bars;
    internal bool IsMotion => Scope.Kind == TimelineTargetKind.Motion;
    internal TimelineEventPoint? Find(TimelineTarget target)
    {
        var bar = target.Time.ToDouble();
        for (var i = TimelineTrackLayout.LowerBound(_bars, bar); i < Points.Length && _bars[i] == bar; i++)
            if (Points[i].Target.SameEntity(target)) return Points[i];
        return null;
    }

    internal bool HasTime(ExactBarTime time, TimelineTarget? except)
    {
        var bar = time.ToDouble();
        for (var i = TimelineTrackLayout.LowerBound(_bars, bar); i < Points.Length && _bars[i] == bar; i++)
            if (Points[i].Target.Time == time && !Points[i].Target.SameEntity(except)) return true;
        return false;
    }
}

/// <summary>One intent shared by the canvas ghost, right sidebar and host command router.
/// Constructing, validating or resolving it never writes to the chart.</summary>
internal sealed class TimelineEditRequest(TimelineEditOperation operation, TimelineTarget target, ExactBarTime targetTime,
    TimelineEventParameters? parameters = null, TimelineEventLane? laneBaseline = null,
    TimelineRhythmNote? noteBaseline = null)
{
    public TimelineEditOperation Operation { get; } = operation;
    public TimelineTarget Target { get; } = target;
    public ExactBarTime TargetTime { get; } = targetTime;
    public TimelineEventParameters? Parameters { get; } = parameters;
    public string? Error { get; set; }

    internal string? Check(int format)
    {
        string T(string key) => WorkbenchLocalizer.Shared[key];
        if (Target.Kind is TimelineTargetKind.Note or TimelineTargetKind.PathNode)
        {
            if (noteBaseline is null || Operation != TimelineEditOperation.Change || !TargetTime.IsJsonSafeCanonical)
                return T("Timeline.InvalidTime");
            if (Target.Kind == TimelineTargetKind.Note)
            {
                if (!(TargetTime + (noteBaseline.EndTime - noteBaseline.Time)).IsJsonSafeCanonical) return T("Timeline.InvalidTime");
            }
            else
            {
                var index = Array.FindIndex(noteBaseline.Nodes, n => n.Target.NodeKey == Target.NodeKey);
                if (index < 0) return T("V3.Motion.TargetChanged");
                var previous = index == 0 ? noteBaseline.Time : noteBaseline.Nodes[index - 1].Target.Time;
                if (TargetTime <= previous || index + 1 < noteBaseline.Nodes.Length && TargetTime >= noteBaseline.Nodes[index + 1].Target.Time)
                    return T("Timeline.PathOrder");
                if (index == noteBaseline.Nodes.Length - 1 && noteBaseline.PositionLastOffset is { } offset && TargetTime < noteBaseline.Time + offset)
                    return T("V3.Motion.AfterEndpoint");
            }
            return null;
        }
        if (laneBaseline is not { } lane || (Operation != TimelineEditOperation.Add && lane.Find(Target) is null))
            return T("V3.Motion.TargetChanged");
        if (!lane.IsMotion)
        {
            if (Operation == TimelineEditOperation.Delete)
                return Target.Time.IsZero && lane.Points.Length > 1 ? T("Timeline.ScrollBaseDelete") : null;
            if (!TargetTime.IsJsonSafeCanonical) return T("Timeline.InvalidTime");
            if (Target.Time.IsZero && Operation != TimelineEditOperation.Add && !TargetTime.IsZero)
                return T("Timeline.ScrollBaseMove");
            if (lane.Points.Length == 0 && !TargetTime.IsZero) return T("Timeline.ScrollBaseFirst");
        }
        else
        {
            if (Operation == TimelineEditOperation.Delete) return null;
            var relative = TargetTime - lane.Anchor;
            if (relative.Denominator.Sign <= 0 || relative.Denominator > ExactBarTime.MaxSafeInteger ||
                BigInteger.Abs(relative.ImproperNumerator) > ExactBarTime.MaxSafeInteger) return T("Timeline.InvalidTime");
            if (lane.LastOffset is { } maximum && relative > maximum) return T("V3.Motion.AfterEndpoint");
            if (Operation == TimelineEditOperation.Add && lane.Points.Length >= V2Format.MaxMotionKeysPerTrack)
                return T("Timeline.KeyLimit");
        }
        if (lane.HasTime(TargetTime, Operation == TimelineEditOperation.Add ? null : Target)) return T("Timeline.Duplicate");
        var input = Parameters ?? lane.Find(Target)?.Parameters;
        if (input is null || !double.IsFinite(input.Value)) return T("Timeline.InvalidValue");
        if (lane.Scope.MotionTrack == V3EditorMotionTrack.Speed || !lane.IsMotion && format == V2Format.MotionVersion)
        {
            if (!V2Format.IsValidMotionSpeed(input.Value)) return T("V3.Motion.SpeedRange");
        }
        else if (!lane.IsMotion && input.Value <= 0) return T("Timeline.PositiveScroll");
        if (input.Curve == V2ScrollCurve.Custom && string.IsNullOrWhiteSpace(input.Expression)) return T("Timeline.ExpressionRequired");
        var tail = lane.Points.LastOrDefault();
        var wasTail = tail is not null && Target.SameEntity(tail.Target);
        var remainingTail = wasTail ? (lane.Points.Length >= 2 ? lane.Points[^2] : null) : tail;
        if (input.Curve is not null && (remainingTail is null || TargetTime > remainingTail.Target.Time) ||
            wasTail && remainingTail is { Parameters.Curve: not null } && TargetTime < remainingTail.Target.Time)
            return T("Timeline.NoTailCurve");
        return null;
    }

    public IEditorCommand CreateCommand(EditableChart chart)
    {
        if (chart.Key != Target.ChartKey) throw Stale();
        if (Check(chart.FormatVersion) is { } reason) throw new InvalidOperationException(reason);
        var note = Target.NoteKey is { } key ? chart.Notes.Find(item => item.Key == key) : null;
        switch (Target.Kind)
        {
            case TimelineTargetKind.Note:
            case TimelineTargetKind.PathNode:
                if (note is null || noteBaseline is not { } source || note.Time != source.Time || note.Track != source.Track ||
                    note.Type != source.Type || !note.Nodes.Select(node => (node.Key, node.Time)).SequenceEqual(
                        source.Nodes.Select(node => (node.Target.NodeKey!.Value, node.Target.Time)))) throw Stale();
                if (Target.Kind == TimelineTargetKind.PathNode)
                {
                    var node = note.Nodes.Find(item => item.Key == Target.NodeKey) ?? throw Stale();
                    return new EditPathNodeCommand(note.Id, node.Id, TargetTime, node.Center, node.Width);
                }
                return note.Type is V2NoteType.Hold or V2NoteType.Mixer
                    ? new MovePathNoteCommand(note.Id, TargetTime, note.Center, note.Width)
                    : new MoveNoteCommand(note.Id, TargetTime, note.Center, note.Width);
            case TimelineTargetKind.Scroll:
                var scroll = chart.ScrollSpeeds.Find(item => item.Key == Target.ScrollKey);
                if (Operation == TimelineEditOperation.Add)
                {
                    if (chart.ScrollSpeeds.Any(item => item.Time == TargetTime)) throw Stale();
                    return new AddScrollCommand(TargetTime, Parameters!.Value, Parameters.Curve, Parameters.Expression);
                }
                var expected = laneBaseline?.Find(Target);
                if (scroll is null || expected is null || scroll.Time != Target.Time ||
                    expected.Parameters != new TimelineEventParameters(scroll.Value, scroll.CurveToNext, scroll.CustomExpr)) throw Stale();
                if (Operation == TimelineEditOperation.Delete) return new DeleteScrollCommand(scroll.Time);
                var changed = Parameters ?? expected.Parameters;
                if (!chart.ScrollSpeeds.Any(item => item.Key != scroll.Key && item.Time > TargetTime))
                    changed = changed with { Curve = null, Expression = null };
                return new EditScrollCommand(scroll.Time, TargetTime, changed.Value, changed.Curve, changed.Expression);
            case TimelineTargetKind.Motion:
                if (note is null || Target.MotionTrack is not { } track || laneBaseline is not { MotionKeys: { } baseline } lane ||
                    !TimelineRhythmData.MotionSource(note, track, Target.NodeKey, out var anchor, out var last, out var keys) ||
                    anchor != lane.Anchor || last != lane.LastOffset || !keys.SequenceEqual(baseline)) throw Stale();
                var output = keys.Where(item => Operation == TimelineEditOperation.Add || item.Offset != Target.Offset).ToList();
                if (Operation != TimelineEditOperation.Delete)
                {
                    var value = Parameters ?? lane.Find(Target)!.Parameters;
                    output.Add(new V3MotionKey { Offset = TargetTime - anchor, Value = value.Value, CurveToNext = value.Curve, CustomExpr = value.Expression });
                    output.Sort((a, b) => a.Offset.CompareTo(b.Offset));
                }
                if (output.Count != 0) output[^1] = output[^1] with { CurveToNext = null, CustomExpr = null };
                return new SetV3MotionTrackCommand(note.Key, track, output, Target.NodeKey);
            default: throw Stale();
        }
    }

    private static InvalidOperationException Stale() => new(WorkbenchLocalizer.Shared["V3.Motion.TargetChanged"]);
}
