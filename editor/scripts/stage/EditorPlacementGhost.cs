using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;

namespace DynamiteUniverse.Editor;

/// <summary>Retained visuals for one placement. Endpoint visibility must not govern a crossing
/// ribbon: the author can be multiple screens away from one or both ends of the draft.</summary>
internal sealed class EditorPlacementGhost
{
    internal static readonly Color InvalidInk = new("ff838b");
    internal static readonly Color PendingInk = new("ffd166");
    private readonly Polygon2D _body = new() { Name = "Body", Visible = false, ZIndex = -1 };
    private readonly Line2D _frame = new() { Name = "Frame", Visible = false, Width = 3, ZIndex = -1 };
    private readonly List<double> _travelCuts = [];
    private readonly Vector2[] _polygon = new Vector2[4], _outline = new Vector2[5];
    private NoteView? _head, _tail;
    internal Node2D Root { get; }
    internal Vector2 HeadPoint { get; private set; }
    internal Vector2 TailPoint { get; private set; }
    internal float HeadRemaining { get; private set; }
    internal float TailRemaining { get; private set; }
    internal bool HeadVisible => Root.Visible && _head is { Visible: true };
    internal bool TailVisible => Root.Visible && _tail is { Visible: true };

    internal EditorPlacementGhost(Node parent, string name)
    {
        Root = new Node2D { Name = name, ZIndex = 4, Visible = false };
        parent.AddChild(Root);
        Root.AddChild(_body);
        Root.AddChild(_frame);
    }

    internal void Update(EditorPlacementVisual? value, V2RuntimeChartMetadata? metadata,
        double second, double playerSpeed, bool playbackProjection, Rect2 viewport, bool pending = false)
    {
        Root.Visible = value is { IsWritable: true } && (!value.AmbiguousTime || value.TailStage) && metadata is not null && viewport.HasArea();
        if (!Root.Visible || value is not { } place || metadata is null) return;
        var track = EditorStagePlacement.ToRuntimeTrack((EditorTrack)place.Track);
        var type = place.NoteType;
        var color = NoteVisualSpec.BaseColor(type);
        var alpha = pending ? .82f : .6f;
        var currentBar = metadata.BpmTimeline.RuntimeBarAt(second);
        var motion = V3MotionMap.For(metadata);
        float Remaining(ExactBarTime time, out bool passed)
        {
            var bar = time.ToDouble();
            var targetSecond = metadata.BpmTimeline.RuntimeSecondsAt(bar);
            passed = EditorStagePlacement.IsPastJudgeLine(targetSecond, second);
            if (motion is not null)
                return (float)V3EditorStageProjection.Distance(motion, null, targetSecond, second, playerSpeed);
            return (float)VisualScrollMath.DistancePixels(targetSecond, second,
                GameplayStageGeometry.BaseFallSpeedPx, metadata.ScrollMap.RuntimeSpeedAt(playbackProjection ? currentBar : bar), playerSpeed);
        }

        var headSecond = metadata.BpmTimeline.ToSeconds(place.Time);
        var tailSecond = place.HasTail ? metadata.BpmTimeline.ToSeconds(place.TailTime) : headSecond;
        var hold = motion is not null && type == V2NoteType.Hold && place.HasTail && tailSecond > headSecond
            ? motion.HoldProjection(null, second, headSecond, tailSecond) : (V3HoldProjection?)null;
        var scale = GameplayStageGeometry.BaseFallSpeedPx * playerSpeed;
        HeadRemaining = Remaining(place.Time, out var headPassed);
        if (hold is { } headProjection) HeadRemaining = (float)(headProjection.Origin * scale);
        HeadPoint = Point(track, place.Center, HeadRemaining);
        var headType = type switch
        {
            V2NoteType.Drag => NoteType.Drag, V2NoteType.ExTap => NoteType.ExTap,
            V2NoteType.Hold => NoteType.HoldHead, V2NoteType.Mixer => NoteType.MixerHead,
            V2NoteType.Mine => NoteType.Mine, V2NoteType.BarLine => NoteType.BarLine, _ => NoteType.Tap,
        };
        var head = Surface(ref _head, "Head", headType, track, place, HeadPoint, color, alpha, viewport, headPassed || motion is not null && HeadRemaining < 0);
        if (!place.HasTail || place.Resizing)
        {
            _tail?.Hide();
            HideRibbon();
            return;
        }

        TailRemaining = Remaining(place.TailTime, out var tailPassed);
        if (hold is { } tailProjection) TailRemaining = (float)(tailProjection.DistanceAt(tailSecond) * scale);
        TailPoint = Point(track, place.Center, TailRemaining);
        var tailType = type == V2NoteType.Hold ? NoteType.HoldNode : NoteType.MixerNode;
        var tail = Surface(ref _tail, "Tail", tailType, track, place, TailPoint,
            place.TailValid ? color : InvalidInk, alpha, viewport, tailPassed || motion is not null && TailRemaining < 0);
        var a = HeadPoint;
        var b = TailPoint;
        if (motion is not null && hold is null)
        {
            var start = Math.Max(second, metadata.BpmTimeline.RuntimeSecondsAt(place.Time.ToDouble()));
            var end = metadata.BpmTimeline.RuntimeSecondsAt(place.TailTime.ToDouble());
            if (start >= end) { HideRibbon(); return; }
            _travelCuts.Clear(); _travelCuts.Add(start); _travelCuts.Add(end);
            motion.AddTravelCuts(null, start, end, _travelCuts, extremaOnly: true);
            var minimum = double.PositiveInfinity; var maximum = double.NegativeInfinity;
            foreach (var cut in _travelCuts)
            {
                var distance = V3EditorStageProjection.Distance(motion, null, cut, second, playerSpeed);
                minimum = Math.Min(minimum, distance); maximum = Math.Max(maximum, distance);
            }
            if (maximum <= 0) { HideRibbon(); return; }
            // The draft has constant center and width. The union of its visible portions is a single span.
            a = Point(track, place.Center, (float)Math.Max(0, minimum));
            b = Point(track, place.Center, (float)maximum);
        }
        var wa = GameplayVisualMapper.LinkHalfFor(head);
        var wb = GameplayVisualMapper.LinkHalfFor(tail);
        if (!place.TailValid || a == b || !a.IsFinite() || !b.IsFinite() ||
            !GameplayVisualMapper.ClipToJudgeLine(track, ref a, ref b, ref wa, ref wb))
        {
            HideRibbon();
            return;
        }
        // Keep the full clipped ribbon and let the parent Control clip the viewport edges. Cutting
        // our outline at the viewport itself would add a fake end cap at the screen edge.
        var reach = track == Track.Center ? new Vector2(Math.Max(wa, wb), 2) : new Vector2(2, Math.Max(wa, wb));
        var lo = a.Min(b) - reach;
        var hi = a.Max(b) + reach;
        if (!viewport.Intersects(new Rect2(lo, hi - lo)))
        {
            HideRibbon();
            return;
        }

        var bodyColor = GameplayVisualMapper.LinkColorFor(head);
        _body.Color = new Color(bodyColor, bodyColor.A * alpha);
        GameplayVisualMapper.WriteLinkPolygon(track, a, b, wa, wb, _polygon);
        _body.Polygon = _polygon;
        _body.Visible = true;
        if (type != V2NoteType.Hold)
        {
            _frame.Hide();
            return;
        }
        _frame.DefaultColor = new Color(pending ? PendingInk : NoteVisualSpec.Hold, .9f * alpha);
        GameplayVisualMapper.WriteLinkFrame(track, a, b, wa, wb, _outline);
        _frame.Points = _outline;
        _frame.Visible = true;
    }

    private void HideRibbon() => _body.Visible = _frame.Visible = false;

    private Note Surface(ref NoteView? view, string name, NoteType type, Track track, EditorPlacementVisual place,
        Vector2 point, Color color, float alpha, Rect2 viewport, bool passed)
    {
        var position = place.Center - place.Width * .5;
        if (view?.Model is not { } previous || previous.Type != type || previous.Track != track ||
            previous.Position != position || previous.Width != place.Width ||
            (name == "Tail" && _tailWasValid != place.TailValid))
        {
            var model = new Note { Id = -1, SubNoteId = -1, Type = type, Track = track, Position = position,
                Width = place.Width, BarTime = 0, Second = 0, BakedSecond = 0 };
            var size = GameplayVisualMapper.SizeFor(model);
            if (view is null || (view.Model.Type == NoteType.BarLine) != (type == NoteType.BarLine))
            {
                if (view is not null) { view.Hide(); view.QueueFree(); }
                view = NoteView.Create(model, size, color);
                view.Name = name;
                Root.AddChild(view);
            }
            else view.Reuse(model, size, color);
            if (name == "Tail") _tailWasValid = place.TailValid;
        }
        var bodySize = view.BodySize;
        view.Visible = !passed && point.IsFinite() && viewport.Intersects(new Rect2(point - bodySize * .5f, bodySize).Grow(2));
        if (view.Visible) view.Position = point;
        view.SetDepthAlpha(alpha);
        return view.Model;
    }

    private bool _tailWasValid;

    internal static Vector2 Point(Track track, double center, float remaining)
    {
        var p = GameplayStageGeometry.PositionAt(track, center, remaining);
        return new(p.X, p.Y);
    }
}
