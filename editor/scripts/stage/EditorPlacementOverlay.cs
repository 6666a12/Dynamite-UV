using System.Globalization;
using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor;

/// <summary>One resolved candidate. Its exact times also supply the commit; display rounding is not input.</summary>
public sealed record EditorPlacementVisual(int Type, int Track, ExactBarTime Time, ExactBarTime TailTime,
    double Center, double Width, bool TailStage, bool Snapped, bool? TailSnapped = null,
    ExactBarTime? MinimumTailTime = null, bool Resizing = false, bool TargetPastLine = false,
    bool AmbiguousTime = false, int CandidateCount = 0, int CandidateIndex = 0,
    bool HasTimePlateau = false, bool TooManyTimes = false)
{
    public V2NoteType NoteType => (V2NoteType)Type;
    public bool HasTail => NoteType is V2NoteType.Hold or V2NoteType.Mixer;
    public bool TailValid => MinimumTailTime is not { } minimum || TailTime >= minimum;
    public bool IsWritable => Time.IsJsonSafeCanonical && (!HasTail || TailTime.IsJsonSafeCanonical) &&
        double.IsFinite(Center) && double.IsFinite(Width) && Width > 0;
    public string HeadTimeText => TimeText(Time, Snapped);
    public string TailTimeText => TimeText(TailTime, TailSnapped ?? Snapped);
    private static string TimeText(ExactBarTime time, bool snapped) => snapped
        ? ExactBarTimeText.Format(time)
        : time.ToDouble().ToString("0.######", CultureInfo.InvariantCulture);
}

/// <summary>Draft readouts and retained ghost views in rail-local design coordinates. The stage
/// owns the pointer and receipts; this Control only displays the intent and its status.</summary>
public partial class EditorPlacementOverlay : Control
{
    private const float GuideAlpha = .5f;
    private const float AlignTolerance = .000001f;
    private const int LabelFontSize = 22;
    private static readonly Track[] Tracks = [Track.Center, Track.Left, Track.Right];
    private static readonly Color ProjectionMagenta = new(1f, .25f, .85f, GuideAlpha);
    private static readonly Color BackingColor = new(.02f, .03f, .05f, .82f);
    private static readonly Color AlignSamePosition = new(.25f, .55f, 1f);
    private static readonly Color AlignSameWidth = new(1f, .3f, .3f);
    private static readonly Color AlignBoth = new(1f, .3f, .85f);

    private readonly EditorPlacementGhost _ghost;
    private readonly Control _guideLayer;
    private readonly Dictionary<long, (EditorPlacementGhost Ghost, EditorPlacementVisual Visual)> _pending = [];
    private IReadOnlyDictionary<string, string> _text = new Dictionary<string, string>();
    private Rect2 _visibleStage = new(0, -40, GameplayStageGeometry.DesignWidth, GameplayStageGeometry.DesignHeight);
    private EditorPlacementVisual? _placement;
    private V2RuntimeChartMetadata? _metadata;
    private IReadOnlyList<EditorStaticPoint>? _visibleBodies;
    private double _currentTime, _playerSpeed = 1;
    private bool _playbackProjection;
    private string? _failure;

    public EditorPlacementOverlay()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _ghost = new(this, "PlacementGhost");
        _guideLayer = new Control { Name = "PlacementGuides", MouseFilter = MouseFilterEnum.Ignore, ZIndex = 10 };
        AddChild(_guideLayer);
        _guideLayer.Draw += DrawGuides;
    }

    internal void SetVisibleStage(Rect2 bounds)
    {
        if (_visibleStage == bounds) return;
        _visibleStage = bounds;
        Refresh();
    }

    internal void SetText(IReadOnlyDictionary<string, string> text) { _text = text; _guideLayer.QueueRedraw(); }
    internal void SetFailure(string? message)
    {
        if (_failure == message) return;
        _failure = message;
        _guideLayer.QueueRedraw();
    }

    internal void AddPending(long id, EditorPlacementVisual visual)
    {
        var next = new EditorPlacementGhost(this, $"PendingPlacement_{id}");
        _pending.Add(id, (next, visual));
        next.Update(visual, _metadata, _currentTime, _playerSpeed, _playbackProjection, _visibleStage, pending: true);
        _guideLayer.QueueRedraw();
    }

    internal void RemovePending(long id)
    {
        if (!_pending.Remove(id, out var entry)) return;
        entry.Ghost.Root.Hide();
        entry.Ghost.Root.QueueFree();
        _guideLayer.QueueRedraw();
    }

    internal void ClearPending()
    {
        foreach (var (ghost, _) in _pending.Values) { ghost.Root.Hide(); ghost.Root.QueueFree(); }
        _pending.Clear();
        SetFailure(null);
        _guideLayer.QueueRedraw();
    }

    public void SetPlacement(EditorPlacementVisual? value, V2RuntimeChartMetadata? metadata,
        double currentTime, double playerSpeed, IReadOnlyList<EditorStaticPoint>? visibleBodies,
        bool playbackProjection = false)
    {
        var changed = _placement != value || _metadata != metadata || _currentTime != currentTime ||
            _playerSpeed != playerSpeed || _playbackProjection != playbackProjection || _visibleBodies != visibleBodies;
        _placement = value;
        _metadata = metadata;
        _currentTime = currentTime;
        _playerSpeed = playerSpeed;
        _playbackProjection = playbackProjection;
        _visibleBodies = visibleBodies;
        if (changed) Refresh();
    }

    private void Refresh()
    {
        _ghost.Update(_placement, _metadata, _currentTime, _playerSpeed, _playbackProjection, _visibleStage);
        foreach (var (ghost, visual) in _pending.Values)
            ghost.Update(visual, _metadata, _currentTime, _playerSpeed, _playbackProjection, _visibleStage, pending: true);
        _guideLayer.QueueRedraw();
    }

    internal void ShowV3InsertError() => SetFailure(Text("V3PathInsert", "Insert the path point before animating its adjacent nodes"));
    internal void ShowV3DragError() => SetFailure(Text("V3Drag", "Cannot retime here · edit BarTime in the Inspector"));

    private string Text(string key, string fallback) => _text.GetValueOrDefault($"Placement.{key}", fallback);
    private void DrawGuides()
    {
        if (!_visibleStage.HasArea()) return;
        var status = _visibleStage.Position + new Vector2(16, 16);
        if (_placement is { } value)
        {
            var canWrite = value.IsWritable;
            var invalid = !canWrite || !value.TailValid || value.TargetPastLine || value.AmbiguousTime;
            if (invalid)
            {
                var reason = !canWrite ? Text("TimeRange", "This beat cannot be written to the chart")
                    : value.TooManyTimes ? Text("V3Many", "Too many beat candidates · seek the timeline, then place on the rail")
                    : value.HasTimePlateau ? Text("V3Plateau", "Zero-speed interval · seek the desired beat, then place on the rail")
                    : value.AmbiguousTime ? Text("V3Time", "No usable beat here · seek the desired beat, then place on the rail")
                    : value.TargetPastLine ? Text("PastJudgeLine", "Target passed the judgement line · scroll back to place")
                    : string.Format(CultureInfo.InvariantCulture, Text("TailTooEarly", "Tail must be at or after {0}"),
                        ExactBarTimeText.Format(value.MinimumTailTime!.Value));
                DrawLabel(status, reason, EditorPlacementGhost.InvalidInk, true);
                status.Y += 39;
            }
            if (!invalid && value.CandidateCount > 1)
            {
                DrawLabel(status, string.Format(CultureInfo.InvariantCulture,
                    Text("V3Candidates", "Beat {0}/{1} · Tab / Shift+Tab to switch"),
                    value.CandidateIndex + 1, value.CandidateCount), new Color("67e8f9"), true);
                status.Y += 39;
            }
            if (!invalid && value.HasTimePlateau)
            {
                DrawLabel(status, Text("V3PlateauMore", "Also a zero-speed interval · use the playhead on the rail for another beat"),
                    new Color("b7d6e9"), false);
                status.Y += 39;
            }
            if (!invalid && (value.TailStage || value.Resizing))
            {
                DrawLabel(status, value.Resizing ? Text("Resize", "Release to scroll") :
                    Text("Tail", "Scroll to locate · click to set tail"), new Color("b7d6e9"), false);
                status.Y += 39;
            }
            if (canWrite)
            {
                var risk = EditorSpatialAnalysis.Point((EditorTrack)value.Track, value.NoteType, value.Center, value.Width);
                if (risk != EditorSpatialRisk.None)
                {
                    DrawLabel(status, $"[!] {risk}", EditorPlacementGhost.PendingInk, false);
                    status.Y += 39;
                }
                DrawCandidate(value);
            }
        }
        if (_pending.Count > 0)
        {
            DrawLabel(status, Text("Pending", "Applying…"), EditorPlacementGhost.PendingInk, true);
            status.Y += 39;
        }
        if (_failure is { } reasonText)
            DrawLabel(status, string.Format(CultureInfo.InvariantCulture, Text("NotApplied", "Not placed · {0}"), reasonText),
                EditorPlacementGhost.InvalidInk, true);
    }

    private void DrawCandidate(EditorPlacementVisual value)
    {
        var track = EditorStagePlacement.ToRuntimeTrack((EditorTrack)value.Track);
        var baseColor = NoteVisualSpec.BaseColor(value.NoteType);
        var guideColor = new Color(baseColor, GuideAlpha);
        var targetRemaining = value.TailStage ? _ghost.TailRemaining : _ghost.HeadRemaining;
        if (!value.TargetPastLine && !value.AmbiguousTime)
            foreach (var other in Tracks)
                DrawTrackTimeLine(other, targetRemaining, other != track ? ProjectionMagenta :
                    value.TailValid ? guideColor : EditorPlacementGhost.InvalidInk, other == track ? 2.5f : 2f);

        if (_ghost.HeadVisible && _visibleStage.HasPoint(_ghost.HeadPoint))
        {
            DrawPositionGuide(track, _ghost.HeadPoint, guideColor);
            var headText = $"{value.HeadTimeText}  c{EditorPlacementGuide.ValueText(value.Center)} w{EditorPlacementGuide.ValueText(value.Width)}";
            DrawLabel(HeadLabelAnchor(track, _ghost.HeadPoint, value.HasTail), headText,
                value.TailStage ? new Color(Colors.White, .65f) : baseColor.Lightened(.45f), !value.TailStage);
        }
        DrawAlignmentSquares(value, track);

        if (value.HasTail && !value.Resizing && _ghost.TailPoint.IsFinite())
        {
            var color = value.TailValid ? baseColor : EditorPlacementGhost.InvalidInk;
            if (_ghost.TailVisible && _visibleStage.Grow(6).HasPoint(_ghost.TailPoint))
            {
                var accent = value.TailStage && value.TailValid ? Colors.White : color.Lightened(.4f);
                _guideLayer.DrawCircle(_ghost.TailPoint, value.TailStage ? 11f : 8f, new Color(color, .9f));
                _guideLayer.DrawArc(_ghost.TailPoint, value.TailStage ? 14f : 11f, 0, Mathf.Tau, 24, accent, 2.5f, true);
            }
            if (!value.TargetPastLine && (value.TailStage || _ghost.TailVisible))
                DrawLabel(TailLabelAnchor(track, _ghost.TailPoint), value.TailTimeText, color.Lightened(.45f), value.TailStage);
        }
        else if (!value.TargetPastLine && !value.AmbiguousTime && !_ghost.HeadVisible && !value.HasTail && _ghost.HeadPoint.IsFinite())
            DrawLabel(HeadLabelAnchor(track, _ghost.HeadPoint, false), value.HeadTimeText, baseColor.Lightened(.45f), true);
    }

    private void DrawTrackTimeLine(Track track, float remaining, Color color, float width)
    {
        if (TimeGuideSpan(track, remaining) is { } line)
            _guideLayer.DrawLine(line.From, line.To, color, width, true);
    }

    internal (Vector2 From, Vector2 To)? TimeGuideSpan(Track track, float remaining)
    {
        if (!_visibleStage.HasArea()) return null;
        var point = GameplayStageGeometry.PositionAt(track, 0, remaining);
        var min = _visibleStage.Position;
        var max = _visibleStage.End;
        if (track == Track.Center)
            return point.Y >= min.Y && point.Y < max.Y ? (new Vector2(min.X, point.Y), new Vector2(max.X, point.Y)) : null;
        return point.X >= min.X && point.X < max.X ? (new Vector2(point.X, min.Y), new Vector2(point.X, max.Y)) : null;
    }

    private void DrawPositionGuide(Track track, Vector2 point, Color color)
    {
        const float overshoot = 48f;
        var (from, to) = track switch
        {
            Track.Center => (new Vector2(point.X, GameplayStageGeometry.CenterLineY), point - new Vector2(0, overshoot)),
            Track.Left => (new Vector2(GameplayStageGeometry.LeftLineX, point.Y), point + new Vector2(overshoot * GameplayStageGeometry.SideDistanceScale, 0)),
            _ => (new Vector2(GameplayStageGeometry.RightLineX, point.Y), point - new Vector2(overshoot * GameplayStageGeometry.SideDistanceScale, 0)),
        };
        _guideLayer.DrawLine(from, to, color, 2f, true);
    }

    private void DrawAlignmentSquares(EditorPlacementVisual value, Track track)
    {
        // Use the static display's working set so markers cannot attach to hidden curve samples
        // or re-scan the entire chart on every pointer event. Auto owns different live bodies.
        if (_visibleBodies is null || value.TailStage) return;
        foreach (var (note, remaining) in _visibleBodies)
        {
            if (note.Track != track) continue;
            var relation = EditorPlacementGuide.Classify(value.Center, value.Width,
                note.Position + note.Width * .5, note.Width, AlignTolerance);
            var color = relation switch
            {
                EditorAlignRelation.SamePosition => AlignSamePosition,
                EditorAlignRelation.SameWidth => AlignSameWidth,
                EditorAlignRelation.Both => AlignBoth,
                _ => (Color?)null,
            };
            if (color is not { } square) continue;
            var point = GameplayVisualMapper.PositionAt(note, remaining);
            if (!_visibleStage.HasPoint(point)) continue;
            var rect = new Rect2(point - new Vector2(7, 7), new Vector2(14, 14));
            _guideLayer.DrawRect(rect.Grow(2), new Color(0f, 0f, 0f, .7f));
            _guideLayer.DrawRect(rect, square);
        }
    }

    private static Vector2 HeadLabelAnchor(Track track, Vector2 point, bool longType) => track == Track.Center
        ? point + new Vector2(30, longType ? -56 : -42) : point + new Vector2(0, 30);
    private static Vector2 TailLabelAnchor(Track track, Vector2 point) => track == Track.Center
        ? point + new Vector2(30, 8) : point - new Vector2(0, 64);

    private void DrawLabel(Vector2 topLeft, string text, Color color, bool emphasized)
    {
        if (!topLeft.IsFinite()) return;
        var font = DynamiteUniverse.Ui.UiFonts.Tech;
        var textSize = font.GetStringSize(text, fontSize: LabelFontSize);
        var size = textSize + new Vector2(14, 10);
        var min = _visibleStage.Position + new Vector2(8, 8);
        var max = (_visibleStage.End - size - new Vector2(8, 8)).Max(min);
        var rect = new Rect2(topLeft.Clamp(min, max), size);
        _guideLayer.DrawRect(rect, BackingColor);
        _guideLayer.DrawRect(rect, new Color(1f, 1f, 1f, emphasized ? .32f : .16f), false, 1.5f);
        var baseline = rect.Position + new Vector2(7, 5 + font.GetAscent(LabelFontSize));
        _guideLayer.DrawString(font, baseline, text, width: Math.Max(1, _visibleStage.End.X - baseline.X - 8),
            fontSize: LabelFontSize, modulate: color);
    }
}
