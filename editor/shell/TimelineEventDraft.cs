using System.Globalization;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal sealed class TimelineEventDraft(TimelineEventLane lane, TimelineEventPoint point, bool isNew)
{
    internal TimelineEventLane Lane { get; } = lane;
    internal TimelineTarget Target => point.Target;
    internal bool IsNew { get; } = isNew;
    private readonly string _originalTime = FormatTime(lane, point.Target.Time);
    private readonly string _originalValue = point.Parameters.Value.ToString("R", CultureInfo.InvariantCulture);
    internal string Time { get; set; } = FormatTime(lane, point.Target.Time);
    internal string Value { get; set; } = point.Parameters.Value.ToString("R", CultureInfo.InvariantCulture);
    internal V2ScrollCurve? Curve { get; set; } = point.Parameters.Curve;
    internal string Expression { get; set; } = point.Parameters.Expression ?? "";
    internal string? Error { get; set; }
    internal TimelineEditRequest? Intent { get; set; }
    internal bool IsEquivalent { get; private set; }
    internal bool IsDirty => IsNew || Time != _originalTime || Value != _originalValue || Curve != point.Parameters.Curve ||
        Curve == V2ScrollCurve.Custom && Expression != point.Parameters.Expression;
    internal bool Matches(TimelineEventLane lane) => Lane.Scope.SameEntity(lane.Scope) && Lane.Anchor == lane.Anchor && Lane.LastOffset == lane.LastOffset &&
        (Lane.IsMotion ? Lane.MotionKeys!.SequenceEqual(lane.MotionKeys!) : IsNew || lane.Find(Target)?.Parameters == point.Parameters);

    internal void Resolve(int format, TimelineEventLane? current)
    {
        Error = null; Intent = null; IsEquivalent = false;
        if (!IsDirty) return;
        var text = WorkbenchLocalizer.Shared;
        if (current is null || !Matches(current)) { Error = text["V3.Motion.TargetChanged"]; return; }
        var input = Time.Trim();
        if (!(Lane.IsMotion ? V3MotionTrackText.TryOffset(input, out var time) : ExactBarTimeText.TryParse(input, out time)))
        { Error = text["Timeline.InvalidTime"]; return; }
        if (Lane.IsMotion) time += Lane.Anchor;
        if (!double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
        { Error = text["Timeline.InvalidValue"]; return; }
        var expr = Curve == V2ScrollCurve.Custom ? Expression.Trim() : null;
        if (expr is { Length: > 0 })
        {
            try { _ = CustomCurve.Compile(expr); }
            catch (FormatException error) { Error = error.Message; return; }
        }
        var parameters = new TimelineEventParameters(value, Curve, expr);
        if (!IsNew && time == point.Target.Time && parameters == point.Parameters) { IsEquivalent = true; return; }
        var request = new TimelineEditRequest(IsNew ? TimelineEditOperation.Add : TimelineEditOperation.Change, Target, time, parameters, current);
        request.Error = request.Check(format);
        Error = request.Error; Intent = request;
    }

    private static string FormatTime(TimelineEventLane lane, ExactBarTime time) => lane.IsMotion ? Signed(time - lane.Anchor) :
        time.IsJsonSafeCanonical ? ExactBarTimeText.Format(time) : Signed(time);

    internal static string Signed(ExactBarTime value) => value.ImproperNumerator.ToString(CultureInfo.InvariantCulture) +
        (value.Denominator.IsOne ? "" : "/" + value.Denominator.ToString(CultureInfo.InvariantCulture));
}
