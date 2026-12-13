using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

public readonly record struct TimelineSeekSample(double Bar, long Gesture, bool Initial);

/// <summary>Chart-bar workbench rail. Owns pointer capture and UI drafts, never document history.</summary>
public sealed class TimelineView : Control
{
    private static readonly EditorTrack[] AllTracks = [EditorTrack.Left, EditorTrack.Center, EditorTrack.Right];
    private readonly Dictionary<EditorTrack, TimelineTrackLayout> _tracks = [];
    private readonly Dictionary<string, CustomCurve> _curveCache = [];
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private readonly TimelineRendering _paint = new();
    private TimelineRhythmData? _rhythm;
    private TimelineGeometry? _geometry;
    private EditorTrack _track = EditorTrack.Center;
    private StageViewMode? _stageMode;
    private EditorEntityKey? _activeNote, _activeNode;
    private TimelineTarget? _selectedTarget;
    private V3EditorMotionTrack _positionScope = V3EditorMotionTrack.Position;
    private double _bar, _maximumBar = 32;
    private double? _manualView, _stageGuide;
    internal double? StageGuide
    {
        get => _stageGuide;
        set
        {
            if (_stageGuide == value) return;
            var layoutChanged = _stageGuide.HasValue != value.HasValue;
            _stageGuide = value;
            if (layoutChanged) InvalidateGeometry(); else InvalidateVisual();
        }
    }
    private bool _plot, _compactPosition;
    private IPointer? _pointer;
    private TimelineFrame? _pressedFrame;
    private TimelineMark? _grab;
    private TimelineEventLane? _grabLane;
    private TimelineRhythmNote? _grabNote;
    private int? _grabGrid;
    private (Point Point, TimelineTarget Scope, ExactBarTime Time)? _blankEventPress;
    private Point _press;
    private bool _overviewDrag;
    private TimelineBarWindow? _frozen;
    private double? _lastSeek;
    private long _seekGesture;
    private TimelineEditRequest? _preview;
    private TimelineMark? _previewMark, _hover;
    private readonly Dictionary<DraftIdentity, TimelineEventDraft> _drafts = [];
    private TimelineEventDraft? _eventForm;
    private bool _committing;

    public TimelineView() { Focusable = true; }
    public event EventHandler<TimelineSeekSample>? SeekRequested;
    public event Action<double>? WheelSteps;
    internal event EventHandler<TimelineTarget>? TimelineSelectionRequested;
    internal event EventHandler<TimelineEditRequest>? TimelineEditRequested;
    internal event Action? EventEditorVisibilityChanged, DraftStateChanged, EventFormChanged;
    private string _snapCaption = "";
    internal string SnapCaption
    {
        get => _snapCaption;
        set { if (_snapCaption != value) { _snapCaption = value; InvalidateVisual(); } }
    }
    internal int? GridDivisor { get; set; }
    internal ExactBarTime? CurrentAnchor { get; set; }
    internal bool IsEventEditorOpen => _eventForm is not null;
    internal bool HasDraft => _drafts.Count > 0 || _preview is not null;
    internal TimelineEventDraft? EventForm => _eventForm;
    internal TimelineEditRequest? PreviewIntent => _preview;
    internal TimelineGeometry Geometry => GetGeometry();

    public double CurrentBar
    {
        get => _bar;
        set
        {
            if (!double.IsFinite(value) || value == _bar) return;
            var before = DetailWindow;
            _bar = value;
            _manualView = null;
            if (before != DetailWindow) InvalidateGeometry(); else InvalidateVisual();
        }
    }
    public double MaximumBar
    {
        get => _maximumBar;
        set
        {
            var max = double.IsFinite(value) && value > 0 ? value : 1;
            if (max == _maximumBar) return;
            _maximumBar = max;
            InvalidateGeometry();
        }
    }
    internal TimelineRhythmData? Rhythm
    {
        get => _rhythm;
        set
        {
            if (ReferenceEquals(value, _rhythm)) return;
            _blankEventPress = null;
            var previous = _rhythm;
            var oldChart = previous?.ChartKey;
            foreach (var track in AllTracks)
                if (!ReferenceEquals(previous?.ForTrack(track), value?.ForTrack(track))) _tracks.Remove(track);
            _rhythm = value;
            if (oldChart != value?.ChartKey)
            {
                _stageGuide = null;
                DiscardDraft();
                _manualView = null;
            }
            else if (!_committing)
            {
                // End capture, not the draft: the original intent can no longer write an updated baseline blindly.
                if (_pointer is not null) EndCapture();
                if (_preview is not null) _preview.Error = _text["V3.Motion.TargetChanged"];
                RebindEditor();
            }
            _curveCache.Clear();
            if (!ReferenceEquals(previous?.AllHits, value?.AllHits)) _paint.InvalidateOverview();
            InvalidateGeometry();
        }
    }
    internal EditorTrack Track
    {
        get => _track;
        set
        {
            if (_track == value) return;
            _track = value;
            if (_stageMode is null) ResetViewCapture();
        }
    }
    internal StageViewMode StageMode
    {
        get => _stageMode ?? (StageViewMode)_track;
        set
        {
            if (_stageMode == value) return;
            _stageMode = value;
            ResetViewCapture();
        }
    }
    internal EditorEntityKey? ActiveNote
    {
        get => _activeNote;
        set
        {
            if (_activeNote == value) return;
            _activeNote = value;
            if (_eventForm is { Target.Kind: TimelineTargetKind.Motion } form && form.Target.NoteKey != value) ClearEventSelection();
            InvalidateGeometry();
        }
    }
    internal EditorEntityKey? ActiveNode
    {
        get => _activeNode;
        set
        {
            if (_activeNode == value) return;
            _activeNode = value;
            if (_eventForm is { Target.MotionTrack: V3EditorMotionTrack.NodePosition } form && form.Target.NodeKey != value) ClearEventSelection();
            InvalidateGeometry();
        }
    }
    internal TimelineTarget? SelectedTarget
    {
        get => _selectedTarget;
        set
        {
            if (value?.Kind is not (TimelineTargetKind.Scroll or TimelineTargetKind.Motion)) { ClearEventSelection(); return; }
            if (_selectedTarget?.SameEntity(value) == true && _selectedTarget.Time == value.Time) return;
            if (EventLane(value) is { } lane && lane.Find(value) is { } point) OpenEditor(lane, point, false);
        }
    }
    internal double OverviewHeight => TimelineFrame.OverviewHeight;
    private TimelineEventLane? Speed => _rhythm?.Motion(ActiveNote, V3EditorMotionTrack.Speed);
    private TimelineEventLane? Position => _rhythm?.Motion(ActiveNote, _positionScope,
        _positionScope == V3EditorMotionTrack.NodePosition ? ActiveNode : null) ?? _rhythm?.Motion(ActiveNote, V3EditorMotionTrack.Position);
    private double MinimumBar => Math.Min(0, Math.Min(Speed?.Points.FirstOrDefault()?.Bar ?? 0, Position?.Points.FirstOrDefault()?.Bar ?? 0));
    internal TimelineBarWindow DetailWindow => _frozen ?? TimelineBarWindow.Follow(_manualView ?? _bar, _maximumBar, MinimumBar);
    internal double BarAtPoint(Point p)
    {
        var frame = _pressedFrame ?? GetGeometry().Frame;
        var overview = _pointer is not null ? _overviewDrag : p.Y < OverviewHeight;
        return (overview ? new TimelineBarWindow(0, _maximumBar) : frame.Window).AtFraction(frame.Fraction(p.X));
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width < 74 || Bounds.Height < 2) return;
        var geometry = GetGeometry();
        var intent = _preview ?? _eventForm?.Intent;
        var mark = _previewMark;
        _paint.Draw(context, geometry, _rhythm, Speed, Position, _maximumBar, _bar, _plot, _hover, _selectedTarget,
            ActiveNote, ActiveNode, intent, mark, SnapCaption, _text, StageGuide);
    }

    private TimelineGeometry GetGeometry()
    {
        var window = DetailWindow;
        if (_geometry is { } cached && cached.Frame.Size == Bounds.Size && cached.Frame.Window == window) return cached;
        IReadOnlyList<EditorTrack> visible = StageGuide is null && StageMode.SingleTrack() is { } side ? [side] : AllTracks;
        if (_rhythm is { } rhythm)
            foreach (var track in visible)
                if (!_tracks.ContainsKey(track)) _tracks.Add(track, new(rhythm.ForTrack(track)));
        var frame = new TimelineFrame(Bounds.Size, window, visible, _rhythm?.Format == V2Format.MotionVersion, _compactPosition, _plot);
        return _geometry = new(frame, _tracks, _rhythm?.Scroll, Speed, Position, _selectedTarget, ActiveNote, ActiveNode, Compile);
    }

    private CustomCurve Compile(string expression)
    {
        if (_curveCache.TryGetValue(expression, out var curve)) return curve;
        if (_curveCache.Count >= 256) _curveCache.Clear();
        return _curveCache[expression] = CustomCurve.Compile(expression);
    }
    private void InvalidateGeometry() { _geometry = null; _hover = null; InvalidateVisual(); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var button = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        if (button == PointerUpdateKind.RightButtonPressed && CancelInteraction()) { e.Handled = true; return; }
        if (_pointer is not null || button != PointerUpdateKind.LeftButtonPressed) return;
        var p = e.GetPosition(this);
        var geometry = GetGeometry(); var frame = geometry.Frame;
        if (p.X < frame.Gutter)
        {
            if (PressHeader(frame, p)) { Focus(); e.Handled = true; }
            return;
        }
        Focus();
        if (e.ClickCount == 2 && _blankEventPress is { } first && Math.Abs(first.Point.X - p.X) <= 4 &&
            Math.Abs(first.Point.Y - p.Y) <= 4 && EventLane(first.Scope) is { } sameLane && first.Scope.SameEntity(sameLane.Scope))
        {
            _blankEventPress = null;
            BeginAdd(sameLane, first.Time);
            e.Handled = true; return;
        }
        _blankEventPress = null;
        var hit = geometry.Hit(p);
        if (hit is not null)
        {
            ClearPreview();
            if (EventLane(hit.Target) is { } lane && lane.Find(hit.Target) is { } point)
                OpenEditor(lane, point, false);
            else ClearEventSelection();
            // Capture the source and frame before notifying selection. The host may refresh chrome synchronously.
            if (_eventForm?.IsDirty != true)
            {
                _grab = hit; _grabLane = EventLane(hit.Target); _grabNote = _rhythm?.FindNote(hit.Target.NoteKey);
                _grabGrid = GridDivisor;
                BeginCapture(e.Pointer, p, frame, false);
            }
            TimelineSelectionRequested?.Invoke(this, hit.Target);
        }
        else
        {
            if (e.ClickCount == 1 && LaneAt(frame, p) is { } lane)
                _blankEventPress = (p, lane.Scope, Snap(frame.Window.AtFraction(frame.Fraction(p.X)), GridDivisor));
            BeginCapture(e.Pointer, p, frame, p.Y < OverviewHeight);
            Seek(p, initial: true);
        }
        e.Handled = true;
    }

    private bool PressHeader(TimelineFrame frame, Point p)
    {
        var hit = frame.Rows.FirstOrDefault(row => row.Bounds.Contains(p));
        var lane = LaneFor(hit.Kind);
        if (lane is null) return false;
        if (hit.Kind == TimelineRowKind.ScrollPlot) return false;
        if (p.X >= frame.Gutter - TimelineRendering.ActionWidth)
        {
            BeginAdd(lane, DefaultAddTime(lane));
            return true;
        }
        if (hit.Kind == TimelineRowKind.Scroll) { _plot = !_plot; InvalidateGeometry(); return true; }
        if (frame.Compact && p.X < TimelineRendering.ActionWidth)
        {
            _compactPosition = !_compactPosition; InvalidateGeometry(); return true;
        }
        if (hit.Kind == TimelineRowKind.Position)
        {
            var rhythm = _rhythm!;
            var scopes = new[] { V3EditorMotionTrack.Position, V3EditorMotionTrack.HeadPosition, V3EditorMotionTrack.NodePosition }
                .Where(track => rhythm.Motion(ActiveNote, track, track == V3EditorMotionTrack.NodePosition ? ActiveNode : null) is not null).ToArray();
            if (scopes.Length > 1)
            {
                _positionScope = scopes[(Array.IndexOf(scopes, Position!.Scope.MotionTrack!.Value) + 1) % scopes.Length];
                InvalidateGeometry(); return true;
            }
        }
        return false;
    }

    private TimelineEventLane? LaneAt(TimelineFrame frame, Point p) => LaneFor(frame.Rows.FirstOrDefault(row => row.Bounds.Contains(p)).Kind);
    private TimelineEventLane? LaneFor(TimelineRowKind kind) => kind switch
    {
        TimelineRowKind.Scroll or TimelineRowKind.ScrollPlot => _rhythm?.Scroll,
        TimelineRowKind.Speed => Speed,
        TimelineRowKind.Position => Position,
        _ => null,
    };
    private TimelineEventLane? EventLane(TimelineTarget target) => target.Kind switch
    {
        TimelineTargetKind.Scroll => _rhythm?.Scroll,
        TimelineTargetKind.Motion when target.MotionTrack is { } track => _rhythm?.Motion(target.NoteKey, track, target.NodeKey),
        _ => null,
    };

    private void BeginCapture(IPointer pointer, Point p, TimelineFrame frame, bool overview)
    {
        _pointer = pointer; _overviewDrag = overview; _press = p; _pressedFrame = frame;
        _lastSeek = null; _seekGesture++;
        if (!overview) _frozen = frame.Window;
        pointer.Capture(this);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (e.Pointer == _pointer)
        {
            if (_grab is null)
            {
                if (Math.Abs(p.X - _press.X) > 4 || Math.Abs(p.Y - _press.Y) > 4) _blankEventPress = null;
                Seek(p);
            }
            else UpdatePreview(p);
            e.Handled = true;
        }
        else
        {
            var next = GetGeometry().Hit(p);
            if (next != _hover) { _hover = next; InvalidateVisual(); }
        }
    }
    protected override void OnPointerExited(PointerEventArgs e)
    { base.OnPointerExited(e); _hover = null; InvalidateVisual(); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer != _pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        var p = e.GetPosition(this);
        TimelineEditRequest? request = null;
        if (_grab is null) Seek(p);
        else { UpdatePreview(p); request = _preview; }
        EndCapture();
        if (request is { Error: null } && Commit(request)) ClearPreview();
        e.Handled = true;
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    { base.OnPointerCaptureLost(e); if (e.Pointer == _pointer) EndCapture(); }
    private Window? _inputWindow;
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _text.LanguageChanged += InvalidateVisual;
        if (TopLevel.GetTopLevel(this) is Window window) { _inputWindow = window; window.Deactivated += OnWindowDeactivated; }
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _text.LanguageChanged -= InvalidateVisual;
        if (_inputWindow is { } window) { window.Deactivated -= OnWindowDeactivated; _inputWindow = null; }
        EndCapture(); base.OnDetachedFromVisualTree(e);
    }
    private void OnWindowDeactivated(object? sender, EventArgs args) => EndCapture();
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (!double.IsFinite(e.Delta.Y) || e.Delta.Y == 0) return;
        if (_pointer is not null && _grab is not null) { e.Handled = true; return; }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            var focus = _manualView ?? _bar;
            _manualView = Math.Clamp(focus - e.Delta.Y * .25, MinimumBar, MaximumBar);
            InvalidateGeometry(); e.Handled = true; return;
        }
        if (WheelSteps is not { } wheel) return;
        _manualView = null; InvalidateGeometry(); wheel(-e.Delta.Y); e.Handled = true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CancelInteraction()) { e.Handled = true; return; }
        if (e.Key == Key.Enter && _pointer is null && _preview is { } preview)
        {
            if (preview.Error is null && Commit(preview)) ClearPreview();
            e.Handled = true; return;
        }
        if (e.Key == Key.Delete && DeleteSelectedEvent()) { e.Handled = true; return; }
        base.OnKeyDown(e);
    }
    private void Seek(Point p, bool initial = false)
    {
        var bar = Math.Max(0, BarAtPoint(p));
        if (_lastSeek == bar) return;
        _lastSeek = bar; SeekRequested?.Invoke(this, new(bar, _seekGesture, initial));
    }
    private void UpdatePreview(Point p)
    {
        if (_grab is not { } mark || _pressedFrame is not { } frame) return;
        if (Math.Abs(p.X - _press.X) < 3 && _preview is null) return;
        // Translate from the exact authored start, not from the rounded painted pixel or pointer-down time.
        var delta = (p.X - _press.X) / frame.Scale;
        var projected = mark.Target.Time.ToDouble() + delta;
        var time = Math.Abs(p.X - _press.X) < .25 ? mark.Target.Time : Snap(projected, _grabGrid);
        if (time == mark.Target.Time) { ClearPreview(); return; }
        if (_preview?.TargetTime == time) return;
        var request = new TimelineEditRequest(TimelineEditOperation.Change, mark.Target, time, laneBaseline: _grabLane, noteBaseline: _grabNote);
        request.Error = request.Check(_rhythm?.Format ?? 0);
        var wasDraft = HasDraft;
        _preview = request; _previewMark = mark;
        if (!wasDraft) DraftStateChanged?.Invoke();
        InvalidateVisual();
    }
    private void ResetViewCapture()
    {
        _blankEventPress = null;
        EndCapture();
        InvalidateGeometry();
    }
    private void EndCapture()
    {
        var pointer = _pointer;
        _pointer = null; _grab = null; _grabLane = null; _grabNote = null; _pressedFrame = null; _frozen = null; _lastSeek = null;
        if (pointer?.Captured == this) pointer.Capture(null);
        if (pointer is not null) InvalidateGeometry();
    }
    private void ClearPreview()
    {
        if (_preview is null) return;
        _preview = null; _previewMark = null; DraftStateChanged?.Invoke(); InvalidateVisual();
    }
    internal bool CancelInteraction()
    {
        if (_pointer is not null || _preview is not null) { EndCapture(); ClearPreview(); return true; }
        if (_eventForm is null) return false;
        if (_eventForm.IsDirty)
        {
            _drafts.Remove(DraftIdentity.Of(_eventForm.Target));
            if (_eventForm.IsNew) ClearEventSelection(); else RebindEditor(force: true);
            DraftStateChanged?.Invoke();
        }
        else ClearEventSelection();
        return true;
    }
    internal void DiscardDraft()
    {
        EndCapture(); ClearPreview();
        if (_drafts.Count != 0) { _drafts.Clear(); DraftStateChanged?.Invoke(); }
        ClearEventSelection();
    }
    internal void ClearEventSelection()
    {
        _selectedTarget = null;
        if (_eventForm is null) return;
        _eventForm = null;
        EventFormChanged?.Invoke(); EventEditorVisibilityChanged?.Invoke(); InvalidateGeometry();
    }
    private static ExactBarTime Snap(double bar, int? divisor)
    {
        var exact = ExactBarTime.FromDouble(bar);
        if (divisor is { } grid && grid > 0)
        {
            var scaled = exact * ExactBarTime.FromFraction(grid, 1) + ExactBarTime.FromFraction(1, 2);
            return ExactBarTime.FromFraction(scaled.Bar, grid); // Floor, including signed V3 times; half goes later.
        }
        return ExactBarTime.FromFraction(new System.Numerics.BigInteger(Math.Floor(bar * 1_000_000 + .5)), 1_000_000);
    }
    private ExactBarTime DefaultAddTime(TimelineEventLane lane)
    {
        if (!lane.IsMotion && lane.Points.Length == 0) return ExactBarTime.Zero;
        var bar = CurrentAnchor is { } anchor && anchor.ToDouble() == _bar ? anchor : Snap(_bar, GridDivisor);
        return lane.LastOffset is { } offset && bar > lane.Anchor + offset ? lane.Anchor + offset : bar;
    }
    internal void BeginAdd(TimelineEventLane lane, ExactBarTime time)
    {
        var target = lane.Scope with { Time = time };
        var previous = TimelineTrackLayout.LowerBound(lane.Bars, time.ToDouble()) - 1;
        OpenEditor(lane, new TimelineEventPoint(target, new(previous >= 0 ? lane.Points[previous].Parameters.Value : lane.Fallback)), true);
    }
    private void OpenEditor(TimelineEventLane lane, TimelineEventPoint point, bool add)
    {
        var wasOpen = IsEventEditorOpen;
        if (!add && _eventForm?.Target.SameEntity(point.Target) == true && _eventForm.Target.Time == point.Target.Time) return;
        var key = DraftIdentity.Of(point.Target);
        _eventForm = _drafts.GetValueOrDefault(key) ?? new TimelineEventDraft(lane, point, add);
        _selectedTarget = add ? null : point.Target;
        if (_eventForm.IsDirty) ChangeForm(_eventForm);
        EventFormChanged?.Invoke();
        if (!wasOpen) EventEditorVisibilityChanged?.Invoke();
        InvalidateGeometry();
    }
    private void RebindEditor(bool force = false)
    {
        if (_eventForm is not { } form) return;
        var lane = EventLane(form.Target);
        if (lane is null) { ClearEventSelection(); return; }
        var point = lane.Find(form.Target);
        if (form.IsDirty && !force)
        {
            // Other events can change duplicate-time and outgoing-curve constraints.
            form.Resolve(_rhythm!.Format, lane);
            EventFormChanged?.Invoke();
            return;
        }
        if (point is null) { ClearEventSelection(); return; }
        _eventForm = new TimelineEventDraft(lane, point, false);
        _selectedTarget = point.Target;
        EventFormChanged?.Invoke();
    }
    internal void ChangeForm(TimelineEventDraft draft)
    {
        if (draft != _eventForm) return;
        var wasDraft = HasDraft;
        if (draft.IsDirty) _drafts[DraftIdentity.Of(draft.Target)] = draft; else _drafts.Remove(DraftIdentity.Of(draft.Target));
        draft.Resolve(_rhythm?.Format ?? 0, EventLane(draft.Target));
        if (HasDraft != wasDraft) DraftStateChanged?.Invoke();
        InvalidateVisual();
    }
    internal bool SubmitForm()
    {
        if (_eventForm is { IsEquivalent: true } equivalent && EventLane(equivalent.Target) is { } current && equivalent.Matches(current))
        {
            _drafts.Remove(DraftIdentity.Of(equivalent.Target));
            RebindEditor(force: true); DraftStateChanged?.Invoke(); InvalidateVisual(); return true;
        }
        if (_eventForm is not { Intent: { Error: null } intent } form) return false;
        if (!Commit(intent))
        {
            form.Error = intent.Error;
            EventFormChanged?.Invoke();
            return false;
        }
        return true;
    }
    internal bool DeleteSelectedEvent()
    {
        if (_eventForm is not { IsNew: false } form) return false;
        var request = new TimelineEditRequest(TimelineEditOperation.Delete, form.Target, form.Target.Time, laneBaseline: form.Lane);
        request.Error = request.Check(_rhythm?.Format ?? 0);
        if (request.Error is not null || !Commit(request)) { form.Error = request.Error; EventFormChanged?.Invoke(); }
        return true;
    }
    private bool Commit(TimelineEditRequest request)
    {
        if (TimelineEditRequested is not { } edit)
        { request.Error = _text["Timeline.Unavailable"]; InvalidateVisual(); return false; }
        _committing = true;
        try { edit(this, request); }
        finally { _committing = false; }
        if (request.Error is not null) { InvalidateVisual(); return false; }
        _drafts.Remove(DraftIdentity.Of(request.Target));
        if (request.Target.Kind is TimelineTargetKind.Scroll or TimelineTargetKind.Motion)
        {
            if (request.Operation == TimelineEditOperation.Delete) ClearEventSelection();
            else if (EventLane(request.Target) is { } lane)
            {
                var index = TimelineTrackLayout.LowerBound(lane.Bars, request.TargetTime.ToDouble());
                while (index < lane.Points.Length && lane.Points[index].Bar == request.TargetTime.ToDouble() && lane.Points[index].Target.Time != request.TargetTime) index++;
                if (index < lane.Points.Length && lane.Points[index].Target.Time == request.TargetTime)
                {
                    _eventForm = null;
                    OpenEditor(lane, lane.Points[index], false);
                }
            }
        }
        DraftStateChanged?.Invoke();
        return true;
    }
    private readonly record struct DraftIdentity(EditorEntityKey Chart, TimelineTargetKind Kind, EditorEntityKey? Note,
        EditorEntityKey? Node, EditorEntityKey? Scroll, V3EditorMotionTrack? Track, ExactBarTime? Offset)
    {
        internal static DraftIdentity Of(TimelineTarget target) => new(target.ChartKey, target.Kind, target.NoteKey,
            target.NodeKey, target.ScrollKey, target.MotionTrack, target.Offset);
    }
}
