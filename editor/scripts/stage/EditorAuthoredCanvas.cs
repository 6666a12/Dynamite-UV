using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor;

/// <summary>Owns captures and placement drafts for the authored views. A capture is scoped to
/// one installed view; an eligible path tail is scoped to its original rail, tool and chart.</summary>
internal sealed partial class EditorAuthoredCanvas : Control
{
    private readonly Dictionary<long, (EditorPlacementVisual Visual, long Context)> _pending = [];
    private readonly EditorMarqueeSelection _marquee = new();
    private EditorMarqueeSelection.Candidate[] _marqueeCandidates = [];
    private EditorAuthoredScene? _scene;
    internal EditorAuthoredScene? Scene => _scene;
    private StageViewMode _mode = StageViewMode.Center;
    private IReadOnlySet<int> _selection = new HashSet<int>();
    private string _tool = "SELECT";
    private V2NoteType _type = V2NoteType.Tap;
    private double _width = 1, _bar;
    private int _grid = EditorDocument.DefaultGridDivisor;
    private bool _positionSnap = true, _pressedInView, _releasedInView, _ignoreLeft;
    private ExactBarTime? _anchor;
    private Vector2? _pointer;
    private StagePlacementDraft? _draft;
    private EditorTrack _draftTrack;
    private bool _headSnapped;
    private long _context, _sequence;
    private EditorPlacementVisual? _placement;
    private Drag? _drag, _pickup;
    private Drag? PreviewDrag => _drag ?? (_pickup?.Origin?.Mode == _mode ? _pickup : null);
    private int? _lastHead;
    internal double? GuideBar => _pointer is null ? null :
        _placement is { IsWritable: true } p ? (p.TailStage ? p.TailTime : p.Time).ToDouble() :
        PreviewDrag is { Origin: not null } drag && _intent is { Error: null } intent
            ? (drag.Hit.Point.Time + intent.BarDelta).ToDouble() : null;
    private DragIntent? _intent;
    private long _editSequence;
    private GeometryReceipt? _geometry;
    private GeometryReceipt? VisibleGeometry => _geometry is { } geometry && geometry.View == _mode ? geometry : null;
    internal (long Request, string? Reason)? GeometryOverlay => VisibleGeometry is { } g ? (g.Request, g.Reason) : null;
    private string? _failure;
    private Vector2 _pan;
    private readonly Dictionary<StageViewMode, Vector2> _viewPans = [];
    private PanCapture? _panCapture;
    private UnfoldedViewport _unfolded;
    private (EditorTrack Track, float StartX, UnfoldedViewport Origin)? _rulerPan;
    private Modifiers _modifiers;
    private IReadOnlyDictionary<string, string> _text = new Dictionary<string, string>();
    private double _visibleBars = EditorAuthoredProjection.DefaultVisibleBars;
    internal EditorAuthoredProjection Projection => new(_mode, _bar, _pan, _visibleBars, _unfolded);
    internal float PixelsPerBar => Projection.PixelsPerBar;
    internal double VisibleBars => _visibleBars;
    internal void SetVisibleBars(double visibleBars)
    {
        if (!double.IsFinite(visibleBars)) return;
        var next = Math.Clamp(visibleBars, EditorAuthoredProjection.MinVisibleBars, EditorAuthoredProjection.MaxVisibleBars);
        if (_visibleBars == next) return;
        LoseCapture();
        _visibleBars = next;
        Refresh();
    }
    private string Tool => _mode == StageViewMode.Unfolded ? "SELECT" : _tool;
    private bool TailVisible => _draft is { TailStage: true } && _draftTrack == _mode.SingleTrack();
    internal bool CapturesPointer => _draft is { TailStage: false } || _drag is not null || _marquee.Active ||
        _panCapture is not null || _rulerPan is not null;
    internal bool HasActiveGesture => CapturesPointer || TailVisible || _pickup is not null;
    internal EditorPlacementVisual? Placement => _placement;
    internal int PendingCount => _pending.Count;
    internal IReadOnlySet<int> MarqueePreview => _marquee.Preview;
    internal Rect2? BodyOf(int id) => _scene?.Bodies.FirstOrDefault(b => b.Point.RuntimeId == id).Visible is { } rect && rect.HasArea() ? rect : null;

    internal event Action<int, bool>? NotePicked;
    internal event Action<int>? PathPicked;
    internal event Action<IReadOnlySet<int>>? BoxSelected;
    internal event Action<StagePlacementIntent>? PlaceRequested;
    internal event Action<StagePathAddRequest>? PathAddRequested;
    internal event Action<StagePathMoveRequest>? PathMoveRequested;
    internal event Action<StageNoteMoveRequest>? NoteMoveRequested;
    internal event Action<StageNoteResizeRequest>? NoteResizeRequested;
    internal event Action? PanStarted, PanCanceled, PanEnded;
    internal event Action<double>? PanTimeDelta;
    internal event Action<Vector2>? ContextRequested;

    internal EditorAuthoredCanvas()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new(EditorAuthoredProjection.DesignWidth, EditorAuthoredProjection.DesignHeight);
        AddChild(new DynamiteUniverse.Game.GameplayBackdrop { ZIndex = -1 });
        AddChild(_readout);
        _readout.Draw += DrawReadout;
    }

    internal void SetView(StageViewMode mode)
    {
        LoseCapture();
        if (_mode.SingleTrack() is not null) _viewPans[_mode] = _pan;
        _mode = mode;
        _pan = _viewPans.GetValueOrDefault(mode);
        Refresh();
    }

    internal void SetClock(double bar) { _bar = bar; Refresh(); }
    internal void SetAnchor(ExactBarTime? anchor) { _anchor = anchor; Refresh(); }
    internal void SetSelection(IReadOnlySet<int> selected) { _selection = selected; QueueRedraw(); }
    internal void SetText(IReadOnlyDictionary<string, string> labels) { _text = labels; QueueRedraw(); }

    internal void SetChart(V2RuntimeAdapterResult adapted, bool incremental, long applied) =>
        Install(new EditorAuthoredScene(adapted), incremental, applied);

    internal void Install(EditorAuthoredScene next, bool incremental, long applied)
    {
        if (!incremental)
        {
            LoseCapture();
            _pickup = null;
            ClearDraft();
            _pending.Clear();
            _geometry = null;
            _viewPans.Clear();
            _pan = Vector2.Zero;
            _unfolded = default;
        }
        else
        {
            // Runtime IDs can shift even when a different rail received just one new note.
            // Keep an exact gesture only if every participating source is still identical.
            _lastHead = null;
            if (_geometry is { } pending) _geometry = pending with { SameRevision = false };
            if (_marquee.Active) LoseCapture();
            if (_drag is { } drag && (_drag = Rebind(drag, next)) is null)
            {
                _ignoreLeft = true;
                _failure = Label("Placement.ContextChanged", "Chart changed");
            }
            if (_pickup is { } held && (_pickup = Rebind(held, next)) is null)
                _failure = Label("Placement.ContextChanged", "Chart changed");
            foreach (var id in _pending.Keys.Where(id => id <= applied).ToArray()) _pending.Remove(id);
        }
        _sequence = Math.Max(_sequence, applied);
        _scene = next;
        Refresh();
    }

    private static Drag? Rebind(Drag drag, EditorAuthoredScene next)
    {
        var members = new Dictionary<string, EditorAuthoredScene.Parent>(StringComparer.Ordinal);
        foreach (var old in drag.Members)
        {
            var parent = next.Find(old.Note.Id);
            if (parent is null || old.Track != parent.Track || !StageNotePatch.Same(old.Note, parent.Note)) return null;
            members.Add(old.Note.Id, parent);
        }
        var hit = drag.Hit with { Parent = members[drag.Hit.Parent.Note.Id] };
        return drag with { Hit = hit, Members = drag.Members.Select(p => members[p.Note.Id]).ToArray() };
    }

    internal void Configure(string tool, V2NoteType type, double width, int grid, bool positionSnap)
    {
        if (_tool != tool || _type != type)
        {
            ClearDraft();
            _pickup = null;
            LoseCapture();
        }
        _tool = tool; _type = type; _width = Math.Max(width, .1);
        _grid = Math.Max(1, grid); _positionSnap = positionSnap;
        Refresh();
    }

    internal void ClearPointer()
    {
        if (CapturesPointer) return;
        _pointer = null;
        Refresh();
    }

    internal void LoseCapture()
    {
        // A release (possibly delivered by the root fallback after the HWND changes focus) can
        // never complete the previous view's gesture or seed a double click in the new view.
        _ignoreLeft |= CapturesPointer || _pressedInView || Input.IsMouseButtonPressed(MouseButton.Left);
        _lastHead = null;
        _pressedInView = _releasedInView = false;
        _drag = null; _intent = null;
        _marquee.Cancel();
        if (_rulerPan is { } ruler)
        {
            _unfolded = ruler.Origin;
            _rulerPan = null;
        }
        if (_draft is { TailStage: false }) ClearDraft();
        if (_panCapture is { } pan)
        {
            _panCapture = null;
            _pan = pan.Origin;
            PanCanceled?.Invoke();
            PanEnded?.Invoke();
        }
        _pointer = null; _failure = null;
        Refresh();
    }

    internal void CancelGesture()
    {
        _pickup = null;
        if (TailVisible) ClearDraft();  // A hidden draft belongs only to the originating rail.
        LoseCapture();
    }

    internal void ClearChartGestures()
    {
        ClearDraft();
        _pickup = null;
        _geometry = null;
        LoseCapture();
    }

    internal void CompleteGeometry(long request, string? reason)
    {
        if (_geometry is not { Reason: null } current || current.Request != request) return;
        if (reason is not null && current.Drag.Origin.HasValue && _tool == "SELECT" &&
            current.SameRevision && _pickup is null)
        {
            _pickup = current.Drag;
            _failure = reason;
            _geometry = null;
        }
        else _geometry = reason is null ? null : current with { Reason = reason };
        Refresh();
    }

    internal void RejectPlacement(long id, string reason)
    {
        if (!_pending.Remove(id, out var pending)) return;
        var visual = pending.Visual;
        if (pending.Context == _context && visual.TailStage && _draft is null && _tool == "PLACE" && (int)_type == visual.Type)
        {
            _draftTrack = (EditorTrack)visual.Track;
            _headSnapped = visual.Snapped;
            _draft = new(visual.Time, visual.Center, visual.Width, visual.Center);
            _draft.BeginTail(_grid);
            _draft.UpdateTail(visual.TailTime, _grid);
        }
        if (_mode.SingleTrack() == (EditorTrack)visual.Track) _failure = reason;
        Refresh();
    }

    internal bool ObserveWheel(Vector2 point, InputEventMouseButton wheel)
    {
        if (_mode == StageViewMode.Unfolded && wheel.CtrlPressed)
        {
            if (!HasActiveGesture && Projection.TrackAt(point) is { } rail)
            {
                var zoomIn = wheel.ButtonIndex == MouseButton.WheelUp;
                var next = _unfolded.Range == UnfoldedRange.Recommended
                    ? (zoomIn ? UnfoldedRange.Zoom200 : UnfoldedRange.Zoom150)
                    : (UnfoldedRange)Math.Clamp((int)_unfolded.Range + (zoomIn ? 1 : -1), 0, (int)UnfoldedRange.Zoom200);
                if (next != _unfolded.Range) SetRange(next, rail, point.X);
            }
            return true;
        }
        if ((Tool == "PLACE" || _pickup is not null) && Projection.TrackAt(point) is { } track)
            ResolvePointer(point, ContainsInput(Projection, track, point));
        return false;
    }

    private void SetRange(UnfoldedRange range, EditorTrack? focus = null, float x = 0)
    {
        var old = Projection;
        _unfolded = new(range);
        if (range is not (UnfoldedRange.Full or UnfoldedRange.Recommended))
        {
            foreach (var rail in EditorAuthoredProjection.AllTracks)
            {
                var anchor = rail == focus ? x : old.Column(rail).GetCenter().X;
                var target = rail == focus ? x : Projection.Column(rail).GetCenter().X;
                _unfolded = _unfolded.Shift(rail, target - Projection.X(rail, old.CenterAt(rail, anchor)));
            }
        }
        _lastHead = null;
        Refresh();
    }

    private void PanRuler(float x)
    {
        if (_rulerPan is not { } pan) return;
        _unfolded = pan.Origin.Shift(pan.Track, x - pan.StartX);
        Refresh();
    }

    private static bool ContainsInput(EditorAuthoredProjection projection, EditorTrack track, Vector2 point) =>
        projection.EditArea(track).GrowIndividual(0, 0, 0, EditorAuthoredProjection.PositionRulerHeight).HasPoint(point);

    internal void RefreshModifiers()
    {
        if (_modifiers != ReadModifiers()) Refresh();
    }

    private readonly record struct Modifiers(bool Snap, double CenterStep, double WidthStep);
    private Modifiers ReadModifiers() => new(!Input.IsKeyPressed(Key.Z),
        !_positionSnap ? 0 : Input.IsKeyPressed(Key.X) ? .01 : .1,
        !_positionSnap ? 0 : Input.IsKeyPressed(Key.X) ? .01 : .05);

    private enum DragKind { Note, Path, Resize }
    private sealed record Drag(DragKind Kind, EditorAuthoredScene.Body Hit, EditorAuthoredScene.Parent[] Members,
        Vector2 Start, double Clock, bool LeftEdge, EditorAuthoredProjection? Origin = null);
    private sealed record PanCapture(Vector2 Origin, Vector2 Pointer);
    private sealed record DragIntent(ExactBarTime BarDelta, double CenterDelta, EditorStagePlacement.ResizedSpan? Span,
        double Edge, string? Error, IReadOnlyList<EditorAuthoredScene.Parent>? Paths = null);
    private sealed record GeometryReceipt(long Request, StageViewMode View, Drag Drag, DragIntent Intent,
        string? Reason = null, bool SameRevision = true);

    internal bool Handle(InputEvent input, Vector2 point, Vector2 localPoint)
    {
        if (_scene is null || _mode == StageViewMode.Effects || !point.IsFinite()) return false;
        var projection = Projection;
        var track = projection.TrackAt(point);
        var inside = track is { } hoverTrack && ContainsInput(projection, hoverTrack, point);
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            if (HasActiveGesture) CancelGesture();
            else if (track is { } face && projection.Column(face).HasPoint(point) && _scene.Hit(face, point) is null)
            {
                ClearPointer();
                ContextRequested?.Invoke(localPoint);
            }
            return true;
        }
        if (input is InputEventMouseMotion motion)
        {
            if (_ignoreLeft)
            {
                if ((motion.ButtonMask & MouseButtonMask.Left) != 0) return true;
                _ignoreLeft = false;
            }
            if (_rulerPan is not null) PanRuler(point.X);
            else if (_panCapture is not null) ApplyPan(point, motion.ShiftPressed || Input.IsKeyPressed(Key.Shift));
            else ResolvePointer(point, inside);
            return CapturesPointer || inside;
        }
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } left) return false;
        if (_ignoreLeft)
        {
            // A new down is a genuine press even if Win32 consumed the old up while changing focus.
            if (!left.Pressed || left.DoubleClick) { _ignoreLeft = false; return true; }
            _ignoreLeft = false;
        }
        if (!left.Pressed)
        {
            _releasedInView |= _pressedInView;
            _pressedInView = false;
            if (!CapturesPointer) return _releasedInView;
            if (_rulerPan is not null)
            {
                PanRuler(point.X);
                _rulerPan = null;
            }
            else if (_panCapture is not null)
            {
                ApplyPan(point, left.ShiftPressed || Input.IsKeyPressed(Key.Shift));
                _panCapture = null;
                PanEnded?.Invoke();
            }
            else
            {
                ResolvePointer(point, inside);
                if (_marquee.Active)
                {
                    var selected = _marquee.Finish();
                    BoxSelected?.Invoke(selected);
                }
                else if (_drag is not null) CommitDrag();
                else if (_draft is { TailStage: false }) EndPlacementWidth();
            }
            Refresh();
            return true;
        }
        if (projection.Combined && !CapturesPointer && track is { } rail &&
            point.Y >= EditorAuthoredProjection.JudgeY + EditorAuthoredProjection.BodyOverhang)
        {
            if (_pickup is not null) return true;
            _lastHead = null;
            if (point.Y < EditorAuthoredProjection.FooterY)
                _rulerPan = (rail, point.X, _unfolded);
            else
                foreach (var range in RangeOptions)
                    if (RangeButton(range).HasPoint(point)) { SetRange(range); break; }
            return true;
        }
        if (!inside || track is not { } faceTrack || CapturesPointer) return false;
        _pressedInView = true;
        if (VisibleGeometry?.Reason is not null) _geometry = null;
        _failure = null;
        ResolvePointer(point, inside);
        if (_pickup is { } held)
        {
            if (held.Origin?.Mode != _mode || faceTrack != held.Hit.Parent.Track)
                _failure = Label("stageSameRail", "Return to the original rail");
            else if (_intent?.Error is null)
            {
                _pickup = null;
                _drag = held;
                CommitDrag();
            }
            Refresh();
            return true;
        }
        switch (Tool)
        {
            case "PLACE": PressPlacement(faceTrack, point); break;
            case "PAN":
                _panCapture = new(_pan, point);
                PanStarted?.Invoke();
                break;
            case "PATH" when left.DoubleClick:
                if (_releasedInView && _mode.AcceptsNativeMutation("pathAdd")) InsertPath(faceTrack, point);
                break;
            case "PATH":
                if (_scene.Hit(faceTrack, point) is { Parent.Note: V2PathNote } path) BeginDrag(path, point, false, true);
                break;
            case "SELECT":
                var additive = left.ShiftPressed || Input.IsKeyPressed(Key.Shift);
                var hit = _scene.Hit(faceTrack, point);
                var head = hit is { Index: 0 } candidate && !additive ? candidate.Point.RuntimeId : (int?)null;
                if (left.DoubleClick && _releasedInView && head is not null && head == _lastHead &&
                    hit is { } picked && _geometry is not { Reason: null })
                {
                    _pickup = new(DragKind.Note, picked, [picked.Parent], point, _bar, false, projection);
                    _lastHead = null;
                    NotePicked?.Invoke(picked.Point.RuntimeId, false);
                }
                else
                {
                    _lastHead = head;
                    if (hit is { } body) BeginDrag(body, point, additive, false);
                    else BeginMarquee(faceTrack, point, additive);
                }
                break;
        }
        Refresh();
        return true;
    }

    private void ResolvePointer(Vector2 pointer, bool inside)
    {
        // Do not resolve twice if the release repeats the last motion's point and modifiers.
        var next = inside || CapturesPointer ? (Vector2?)pointer : null;
        if (next == _pointer && ReadModifiers() == _modifiers) return;
        _pointer = next;
        Refresh();
    }

    private void ApplyPan(Vector2 point, bool spatialOnly)
    {
        if (_panCapture is not { } pan || pan.Pointer == point) return;
        var delta = point - pan.Pointer;
        _panCapture = pan with { Pointer = point };
        _pan += new Vector2(delta.X, spatialOnly ? delta.Y : 0);
        if (!spatialOnly) PanTimeDelta?.Invoke(delta.Y);
        Refresh();
    }

    private void BeginMarquee(EditorTrack track, Vector2 point, bool additive)
    {
        _marqueeCandidates = _scene!.On(track).Select(parent => new EditorMarqueeSelection.Candidate(parent.Points[0].RuntimeId,
            parent.Note.Time, parent.Note.Center)).ToArray();
        _marquee.Begin(track, point, MarqueePoint(track, point), _selection, additive);
    }

    private EditorMarqueeSelection.Point MarqueePoint(EditorTrack track, Vector2 point)
    {
        var p = Projection;
        var column = p.Column(track);
        var x = p.Combined ? Math.Clamp(point.X, column.Position.X, column.End.X) : point.X;
        return new(EditorAuthoredProjection.TargetTime(p.BarAt(point.Y), _grid, false), p.CenterAt(track, x));
    }

    private void BeginDrag(EditorAuthoredScene.Body body, Vector2 point, bool additive, bool pathTool)
    {
        var parent = body.Parent;
        var already = _selection.Contains(body.Point.RuntimeId);
        if (additive && parent.Points.Any(p => _selection.Contains(p.RuntimeId)))
        { NotePicked?.Invoke(body.Point.RuntimeId, true); return; }
        if (!additive && (pathTool || body.Index != 0))
        {
            PathPicked?.Invoke(body.Point.RuntimeId);
            _drag = new(DragKind.Path, body, [parent], point, _bar, false);
            return;
        }
        var selected = already || additive ? _scene!.Selected(_selection) : [];
        if (!selected.Contains(parent)) selected.Add(parent);
        if (!already) NotePicked?.Invoke(body.Point.RuntimeId, additive);
        var onEdge = false; var leftEdge = false;
        if (!additive && _mode.AcceptsNativeMutation("noteResize"))
        {
            var width = body.Bounds.Size.X * .5f;
            var from = point.X - body.Bounds.GetCenter().X;
            onEdge = MathF.Abs(MathF.Abs(from) - width) <= MathF.Min(14, width * .5f);
            leftEdge = from < 0;
        }
        _drag = new(onEdge ? DragKind.Resize : DragKind.Note, body, onEdge ? [parent] : selected.ToArray(), point, _bar, leftEdge);
    }

    private DragIntent? ResolveDrag(Drag drag, Vector2 point)
    {
        var projection = Projection;
        var anchor = drag.Hit.Point;
        var track = drag.Hit.Parent.Track;
        if (drag.Start.DistanceSquaredTo(point) <= 36 && Math.Abs(drag.Clock - _bar) <= 1e-6) return null;
        if (projection.Combined && projection.TrackAt(point) != track)
            return new(ExactBarTime.Zero, 0, null, 0, Label("stageSameRail", "Return to the original rail to move"));
        if (drag.Kind == DragKind.Resize)
        {
            var edge = anchor.Center + (drag.LeftEdge ? -1 : 1) * anchor.Width / 2d;
            edge += (point.X - drag.Start.X) / ((projection.Unit(track) + projection.VisualWidthUnit(track, drag.Hit.Parent.Note.Type)) * .5d);
            var span = EditorStagePlacement.ResizeSnappedFromEdge(anchor.Center, anchor.Width, edge, drag.LeftEdge, _modifiers.WidthStep);
            var failure = ResolvePathGeometry(drag.Hit.Parent, 0, ExactBarTime.Zero,
                EditorSpatialMath.Subtract(span.Center, anchor.Center), span.Width, out var preview);
            return new(ExactBarTime.Zero, 0, span, edge, failure, preview is null ? null : [preview]);
        }
        var raw = _bar - drag.Clock + (drag.Start.Y - (double)point.Y) / projection.PixelsPerBar;
        var delta = EditorStagePlacement.ResolveMoveDelta(anchor.Time, EditorAuthoredProjection.PointerDelta(raw), _grid, _modifiers.Snap);
        var earliest = drag.Members.Min(member => member.Note.Time);
        if (drag.Hit.Index == 0 && earliest + delta < ExactBarTime.Zero) delta = ExactBarTime.Zero - earliest;
        if (drag.Origin is { } source &&
            (!source.ShowsBar((anchor.Time + delta).ToDouble()) || !projection.ShowsBar((anchor.Time + delta).ToDouble())))
            return new(delta, 0, null, 0, Label("Placement.Outside", "Outside original view"));
        var center = EditorStagePlacement.ResolvePositionDelta(anchor.Center,
            (point.X - (double)drag.Start.X) / projection.Unit(track), _modifiers.CenterStep);
        var absDelta = delta.IsNonNegative ? delta : ExactBarTime.Zero - delta;
        string? error = !absDelta.IsJsonSafeCanonical || !double.IsFinite(center)
            ? Label("Placement.TimeRange", "This beat cannot be written to the chart") : null;
        List<EditorAuthoredScene.Parent>? previews = null;
        if (error is null)
            foreach (var member in drag.Members)
            {
                error = ResolvePathGeometry(member, drag.Hit.Index, delta, center, null, out var preview, drag.Origin.HasValue);
                if (error is not null) break;
                if (preview is not null) (previews ??= []).Add(preview);
            }
        return new(delta, center, null, 0, error, previews);
    }

    private string? ResolvePathGeometry(EditorAuthoredScene.Parent parent, int pointIndex, ExactBarTime delta, double center,
        double? width, out EditorAuthoredScene.Parent? preview, bool translatePath = false)
    {
        preview = null;
        var points = parent.Points;
        for (var i = 0; i < points.Length; i++)
        {
            var time = i == pointIndex || pointIndex == 0 ? points[i].Time + delta : points[i].Time;
            if (!time.IsJsonSafeCanonical || (i == pointIndex || translatePath) && !double.IsFinite(EditorSpatialMath.Add(points[i].Center, center)))
                return Label("Placement.TimeRange", "This beat cannot be written to the chart");
        }
        if (parent.Note is not V2PathNote path) return null;
        if (pointIndex > 0 && delta != ExactBarTime.Zero)
        {
            var target = points[pointIndex].Time + delta;
            if (target <= points[pointIndex - 1].Time || pointIndex + 1 < points.Length && target >= points[pointIndex + 1].Time)
                return Label("stagePathOrder", "Path points must stay between their neighbors");
        }
        if (width is null && center == 0 && delta == ExactBarTime.Zero) return null;
        var changed = pointIndex == 0 ? path with
        {
            Time = path.Time + delta, Center = EditorSpatialMath.Add(path.Center, center), Width = width ?? path.Width,
            Nodes = delta == ExactBarTime.Zero && !translatePath ? path.Nodes : path.Nodes.Select(node => node with
            {
                Time = node.Time + delta,
                Center = translatePath ? EditorSpatialMath.Add(node.Center, center) : node.Center,
            }).ToArray(),
        } : path with
        {
            Nodes = path.Nodes.Select((node, index) => index != pointIndex - 1 ? node : node with
            { Time = node.Time + delta, Center = EditorSpatialMath.Add(node.Center, center) }).ToArray(),
        };
        var ghost = parent.WithPath(changed);
        // A smooth/custom interpolation can become illegal even though every edited knot is valid.
        var sameShape = pointIndex == 0 && center == 0 && (width is null || path.Width == width);
        if (!sameShape && !ghost.Evaluator!.IsFiniteAndPositive(out _, out var reason)) return reason;
        preview = ghost;
        return null;
    }

    private void CommitDrag()
    {
        var drag = _drag!;
        var intent = _intent;
        _drag = null; _intent = null;
        if (intent is null) return;
        if (intent.Error is { } error) { _failure = error; return; }
        var hit = drag.Hit;
        var note = hit.Parent.Note;
        var point = hit.Point;
        var endBar = (point.Time + intent.BarDelta).ToDouble();
        var endCenter = EditorSpatialMath.Add(point.Center, intent.CenterDelta);
        long AwaitGeometry()
        {
            var request = ++_editSequence;
            _geometry = new(request, _mode, drag, intent);
            return request;
        }
        if (drag.Kind == DragKind.Resize && intent.Span is { } span && _mode.AcceptsNativeMutation("noteResize"))
        {
            if (span.Center == point.Center && span.Width == point.Width) return;
            NoteResizeRequested?.Invoke(new(note.Id, drag.LeftEdge, intent.Edge, _modifiers.WidthStep,
                point.Center + (drag.LeftEdge ? 1 : -1) * point.Width / 2, hit.Parent.Track, note.Type, span.Center, span.Width, AwaitGeometry()));
        }
        else if (intent.BarDelta != ExactBarTime.Zero || intent.CenterDelta != 0d)
        {
            if (drag.Kind == DragKind.Path && _mode.AcceptsNativeMutation("pathMove"))
                PathMoveRequested?.Invoke(new(note.Id, point.NodeId, point.Bar, endBar, point.Center, endCenter,
                    false, 0, intent.BarDelta, intent.CenterDelta, AwaitGeometry()));
            else if (drag.Kind == DragKind.Note && _mode.AcceptsNativeMutation("noteMove"))
                NoteMoveRequested?.Invoke(new(note.Id, point.Bar, endBar, point.Center, endCenter, false, 0,
                    drag.Members.Select(item => item.Note.Id).Order(StringComparer.Ordinal).ToArray(), intent.BarDelta, intent.CenterDelta, AwaitGeometry(), drag.Origin.HasValue));
        }
    }

    private void InsertPath(EditorTrack track, Vector2 point)
    {
        if (_scene!.HitPath(track, point) is not { } body) return;
        var target = EditorAuthoredProjection.TargetTime(Projection.BarAt(point.Y), _grid, _modifiers.Snap);
        var path = (V2PathNote)body.Parent.Note;
        var from = body.Parent.Points[body.Index]; var to = body.Parent.Points[body.Index + 1];
        if (target <= from.Time || target >= to.Time || !target.IsJsonSafeCanonical || !Projection.ShowsBar(target.ToDouble()))
            _failure = Label("stagePathInsert", "Choose a beat strictly between the two visible path points");
        else if ((body.Index == 0 ? path.CurveToNext : path.Nodes[body.Index - 1].CurveToNext) == V2PathCurve.Custom)
            _failure = Label("Curve.Insert", "Choose a built-in curve before splitting a custom segment");
        else if ((body.Index == 0 ? path.HeadPositionKeys : path.Nodes[body.Index - 1].PositionKeys).Count != 0 ||
            path.Nodes[body.Index].PositionKeys.Count != 0)
            _failure = Label("Placement.V3PathInsert", "Insert the path point before animating its adjacent nodes");
        else PathAddRequested?.Invoke(new(path.Id, target));
    }

    private void PressPlacement(EditorTrack track, Vector2 point)
    {
        if (!_mode.AcceptsNativeMutation("place") || _placement is not { } preview ||
            !preview.IsWritable || preview.TargetPastLine) return;
        if (TailVisible) { if (preview.TailValid) CommitPlacement(preview); }
        else
        {
            _context++;
            _draftTrack = track;  // Starting another placement explicitly supersedes a hidden tail.
            _headSnapped = preview.Snapped;
            _draft = new(preview.Time, preview.Center, preview.Width, Projection.CenterAt(track, point.X));
        }
    }

    private void EndPlacementWidth()
    {
        if (_draft is not { } draft) return;
        if (_type is V2NoteType.Hold or V2NoteType.Mixer)
        {
            draft.BeginTail(_grid);
            Refresh();
        }
        else if (_placement is { IsWritable: true, TargetPastLine: false } preview) CommitPlacement(preview);
        else ClearDraft();
    }

    private void CommitPlacement(EditorPlacementVisual preview)
    {
        if (PlaceRequested is not { } send) return;
        _width = preview.Width;
        _draft = null; _placement = null;
        var id = ++_sequence;
        _pending.Add(id, (preview, _context));
        send(new(id, preview.Type, preview.Track, preview.Time, preview.Center, preview.Width, preview.TailTime));
    }

    private void ClearDraft() { _context++; _draft = null; _placement = null; }

    private void Refresh()
    {
        _modifiers = ReadModifiers();
        if (_mode != StageViewMode.Effects) _scene?.Frame(Projection);
        if (_marquee.Active && _pointer is { } box) _marquee.Update(box, MarqueePoint(_marquee.Track, box), _marqueeCandidates);
        _intent = PreviewDrag is { } drag && _pointer is { } at ? ResolveDrag(drag, at) : null;
        _placement = ResolvePlacement();
        RefreshVisuals();
        _readout.QueueRedraw();
        QueueRedraw();
    }

    private EditorPlacementVisual? ResolvePlacement()
    {
        if (_scene is null || Tool != "PLACE" || _mode.SingleTrack() is not { } track) return null;
        var projection = Projection;
        var draft = _draftTrack == track ? _draft : null;
        var span = _type is V2NoteType.Hold or V2NoteType.Mixer;
        var minimum = ExactBarTime.FromFraction(1, _grid);
        var pointer = _pointer;
        if (pointer is null && draft is null) return null;
        var raw = pointer is { } p ? projection.BarAt(p.Y) : _bar;
        var target = pointer is { } tip && _anchor is { } exact && Math.Abs(tip.Y - projection.Judge) < .001
            ? exact : EditorAuthoredProjection.TargetTime(raw, _grid, _modifiers.Snap);
        var center = projection.CenterAt(track, pointer?.X ?? 0);
        if (draft is null)
        {
            var width = Math.Max(EditorStagePlacement.QuantizePosition(_width, _modifiers.WidthStep), .1);
            return new((int)_type, (int)track, target, span ? target + minimum : target,
                EditorStagePlacement.QuantizePosition(center, _modifiers.CenterStep), width, false, _modifiers.Snap,
                TargetPastLine: !projection.ShowsBar(target.ToDouble()));
        }
        if (pointer is not null)
        {
            if (draft.TailStage) draft.UpdateTail(target, _grid);
            else draft.UpdateWidth(center, _modifiers.WidthStep);
        }
        return new((int)_type, (int)track, draft.Time, draft.TailStage ? draft.TailTime : draft.Time,
            draft.Center, draft.Width, draft.TailStage, _headSnapped, TailSnapped: _modifiers.Snap,
            MinimumTailTime: draft.TailStage ? draft.MinimumTailTime : null, Resizing: !draft.TailStage,
            TargetPastLine: !projection.ShowsBar((draft.TailStage ? draft.TailTime : draft.Time).ToDouble()));
    }

    private string Label(string key, string english) => _text.GetValueOrDefault(key, english);
}
