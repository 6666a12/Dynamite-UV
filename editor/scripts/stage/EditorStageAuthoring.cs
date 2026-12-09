using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;

namespace DynamiteUniverse.Editor;

public sealed record StagePathMoveRequest(string NoteId, string? NodeId, double StartBar,
    double EndBar, double StartCenter, double EndCenter, bool Snap = true, double PositionStep = 0);
/// <summary>SELECT-tool whole-note move. Bars/centres travel as gesture deltas so the Shell can
/// re-apply them onto the authoritative document note exactly like <c>pathMove</c>.</summary>
public sealed record StageNoteMoveRequest(string NoteId, double StartBar, double EndBar,
    double StartCenter, double EndCenter, bool Snap = true, double PositionStep = 0, IReadOnlyList<string>? NoteIds = null);
/// <summary>SELECT-tool edge resize. <paramref name="Edge"/> is the target chart coordinate of the
/// grabbed edge (magnetic-snapped on the stage); the Shell resolves the span with
/// <see cref="EditorStagePlacement.ResizeFromEdge"/> so the opposite edge stays fixed.</summary>
public sealed record StageNoteResizeRequest(string NoteId, bool MoveStartEdge, double Edge, double WidthStep,
    double FixedEdge, EditorTrack Track, V2NoteType Type);

public sealed class EditorStageAuthoring
{
    private const float ClickThresholdPx = 6f;
    private const float EdgeHandlePx = 14f;
    private const float MotionDedupePxSq = 1e-3f;
    private readonly EditorObjectMagnet _magnet = new();
    private IReadOnlyList<Note> _magnetNotes = Array.Empty<Note>();
    private IReadOnlySet<int>? _magnetSelection;
    public void SetMagnet(bool enabled, float scale, Rect2 visible)
    { if (_magnet.Enabled != enabled) _magnet.Reset(); _magnet.Enabled = enabled; _magnet.Scale = scale; _magnet.VisibleDesignRect = visible; }
    public (Vector2 From, Vector2 To, int Feature)? MagnetGuide => _magnet.Guide;
    private string _tool = "SELECT";
    private V2NoteType _type = V2NoteType.Tap;
    private EditorTrack _track = EditorTrack.Center;
    private double _width = 1;
    private int _gridDivisor = EditorDocument.DefaultGridDivisor;
    private StagePlacementDraft? _placement;
    private EditorPlacementVisual? _placementPreview;
    private IReadOnlyList<ExactBarTime> _placementCandidates = Array.Empty<ExactBarTime>();
    private int _placementCandidateIndex;
    private bool _placementHasPlateau;
    private bool _placementTooMany;
    private bool _headSnapped;
    private long _placementSequence;
    private PathDrag? _pathDrag;
    private SelectDrag? _selectDrag;
    private PanDrag? _panDrag;
    private Vector2 _lastMotionPoint = new(-1e9f, -1e9f);

    public event Action<StagePlacementIntent, EditorPlacementVisual>? PlaceRequested;
    public event Action<StagePathAddRequest>? PathAddRequested;
    public event Action<StagePathMoveRequest>? PathMoveRequested;
    public event Action<int>? PathNotePicked;
    public event Action<int, bool>? NotePressed;
    public event Action<StageNoteMoveRequest>? NoteMoveRequested;
    public event Action<StageNoteResizeRequest>? NoteResizeRequested;
    public event Action? InvalidTimeDrag;
    public event Action? InvalidPathInsert;
    internal bool DragTimeInvalid { get; private set; }
    public event Action? PanStarted;
    public event Action<Vector2>? PanDelta;
    public event Action? PanEnded;

    public string Tool => _tool;
    public int GridDivisor => _gridDivisor;
    public EditorPlacementVisual? PlacementPreview => _placementPreview;

    // Hosts supply the actual visible bodies in rail-local coordinates. Standalone authoring
    // probes can omit both providers to use the ordinary static projection.
    internal Func<IEnumerable<Note>>? VisibleNoteCandidates { get; set; }
    internal Func<Note, Rect2?>? VisibleNoteBounds { get; set; }

    // Waiting for a tail is an active, cancellable draft, but no button is captured.
    public bool CapturesPointer => _placement is { TailStage: false } || _pathDrag is not null
        || _selectDrag is not null || _panDrag is not null;
    public bool HasActiveDrag => _placement is not null || CapturesPointer;
    internal bool PlacementUsesPlaybackProjection { get; set; }
    internal ExactBarTime? PlacementAnchor { get; set; }
    internal long PlacementContext { get; private set; }
    internal void ObserveAppliedPlacements(long through) => _placementSequence = Math.Max(_placementSequence, through);

    private bool _positionSnap = true;
    public double PositionStep => !_positionSnap ? 0 : Input.IsKeyPressed(Key.X) ? .01 : .1;
    public double WidthStep => !_positionSnap ? 0 : Input.IsKeyPressed(Key.X) ? .01 : .05;

    public void Configure(string tool, V2NoteType type, EditorTrack track, double width, int gridDivisor,
        bool positionSnap = true)
    {
        // A type-only change can reuse the exact hover location, but never an active draft.
        var hover = tool == "PLACE" && tool == _tool && track == _track && type != _type &&
            gridDivisor == _gridDivisor && positionSnap == _positionSnap && _placement is null
            ? _placementPreview : null;
        if (tool != _tool || track != _track || type != _type) Cancel();
        _tool = tool;
        _type = type;
        _track = track;
        _width = Math.Max(width, .1);
        _gridDivisor = Math.Max(1, gridDivisor);
        _positionSnap = positionSnap;
        if (hover is not null)
            _placementPreview = HoverVisual(hover.Time, hover.Center, HoverWidth(), hover.Snapped);
    }

    public void Cancel(bool keepPlacement = false)
    {
        _magnet.Reset();
        if (!keepPlacement)
        {
            PlacementContext++;
            _placement = null;
            _placementPreview = null;
            _placementCandidates = Array.Empty<ExactBarTime>();
            _placementCandidateIndex = 0;
            _placementHasPlateau = _placementTooMany = false;
        }
        _pathDrag = null;
        _selectDrag = null;
        DragTimeInvalid = false;
        if (_panDrag is not null)
        {
            _panDrag = null;
            PanEnded?.Invoke();
        }
    }

    public bool HandleInput(InputEvent input, Vector2 point, IReadOnlyList<Note> notes,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed,
        IReadOnlySet<int>? selection = null) =>
        HandleInput(input, point, notes, metadata, currentTime, playerSpeed, selection, null);

    internal bool HandleInput(InputEvent input, Vector2 point, IReadOnlyList<Note> notes,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed,
        IReadOnlySet<int>? selection, EditorPathBodyHit? pathBody)
    {
        _magnetNotes = notes;
        _magnetSelection = selection;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when _tool == "PLACE":
                Cancel();
                return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } click when click.Pressed:
                return Press(click, point, notes, metadata, currentTime, playerSpeed, selection, pathBody);
            case InputEventMouseButton { ButtonIndex: MouseButton.Left }:
                return Release(point, metadata, currentTime, playerSpeed);
            case InputEventMouseMotion:
                return Motion(point, metadata, currentTime, playerSpeed);
            default:
                return false;
        }
    }

    public bool TryGetSelectPreview(V2RuntimeChartMetadata metadata, double currentTime,
        double playerSpeed, out int runtimeId, out IReadOnlySet<int> groupRuntimeIds,
        out StageNoteMoveRequest? move, out StageNoteResizeRequest? resize)
    {
        runtimeId = 0;
        groupRuntimeIds = new HashSet<int>();
        move = null;
        resize = null;
        if (_selectDrag is not { } drag || drag.Start.DistanceTo(drag.Current) <= ClickThresholdPx) return false;
        runtimeId = drag.RuntimeId;
        groupRuntimeIds = drag.GroupRuntimeIds;
        if (drag.Resize) resize = ResizeRequest(drag, drag.Current, metadata, currentTime, playerSpeed);
        else if ((move = MoveRequest(drag, drag.Current, metadata, currentTime, playerSpeed)) is null) return false;
        return true;
    }

    public int HitNote(Vector2 point, IReadOnlyList<Note> notes, V2RuntimeChartMetadata metadata,
        double currentTime, double playerSpeed)
    {
        var best = -1;
        var bestDistance = float.MaxValue;
        var bestDirect = false;
        foreach (var note in VisibleNoteCandidates?.Invoke() ?? notes)
        {
            if (metadata.SourceChart.FormatVersion == V2Format.MotionVersion &&
                EditorStagePlacement.LogicalRemainingPx(ToEditorTrack(note.Track), point.X, point.Y) < 0) continue;
            // Curve tessellation points are rendering data, not authored/editable nodes.
            if (note.V2Metadata is { } source && (source.IsShapeSample ||
                !metadata.RuntimeIdsBySourceId.TryGetValue(source.SourceId, out var runtimeId) || runtimeId != note.Id))
                continue;
            if (NoteBounds(note, metadata, currentTime, playerSpeed) is not { } rect ||
                !rect.Grow(16f).HasPoint(point)) continue;
            var direct = rect.HasPoint(point);
            var distance = rect.GetCenter().DistanceSquaredTo(point);
            if (!direct && bestDirect || direct == bestDirect && distance >= bestDistance) continue;
            bestDirect = direct;
            bestDistance = distance;
            best = note.Id;
        }
        return best;
    }

    private bool Press(InputEventMouseButton click, Vector2 point, IReadOnlyList<Note> notes,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed,
        IReadOnlySet<int>? selection, EditorPathBodyHit? pathBody)
    {
        if (_tool == "PAN")
        {
            _panDrag = new PanDrag(point);
            PanStarted?.Invoke();
            _lastMotionPoint = point;
            return true;
        }
        if (_tool == "SELECT")
        {
            var hitId = HitNote(point, notes, metadata, currentTime, playerSpeed);
            if (hitId < 0) return false;
            var shift = click.ShiftPressed || Input.IsKeyPressed(Key.Shift);
            var hitNote = notes.Single(item => item.Id == hitId);
            var parentId = hitNote.V2Metadata!.ParentSourceId;
            // Additive selection edits complete notes, including a hit on an authored node.
            // A removed note must not start a drag on the just-deselected object.
            if (shift && notes.Any(n => selection?.Contains(n.Id) == true && n.V2Metadata?.ParentSourceId == parentId))
            {
                NotePressed?.Invoke(hitId, true);
                return true;
            }
            var alreadySelected = selection?.Contains(hitId) == true;
            if (!shift && hitNote.V2Metadata?.IsPathNode == true)
            {
                BeginPathDrag(hitNote, point, metadata, currentTime, playerSpeed);
                return true;
            }
            if (!alreadySelected) NotePressed?.Invoke(hitId, shift);
            var track = ToEditorTrack(hitNote.Track);
            var selectedRuntime = alreadySelected && selection is not null
                ? new HashSet<int>(selection)
                : shift ? new HashSet<int>(selection ?? new HashSet<int>()) : new HashSet<int>();
            selectedRuntime.Add(hitId);
            var parentIds = notes.Where(note => selectedRuntime.Contains(note.Id))
                .Select(note => note.V2Metadata?.ParentSourceId).Where(id => id is not null).ToHashSet();
            var groupRuntimeIds = notes.Where(note => selectedRuntime.Contains(note.Id) ||
                parentIds.Contains(note.V2Metadata?.ParentSourceId)).Select(note => note.Id).ToHashSet();
            var moveStartEdge = false;
            var resize = hitNote.V2Metadata?.IsPathNode != true &&
                TryEdgeResize(hitNote, point, metadata, currentTime, playerSpeed, out moveStartEdge);
            var startEdge = 0d;
            var edgeVisualScale = 1d;
            if (resize)
            {
                var noteCenter = hitNote.Position + hitNote.Width * .5;
                startEdge = moveStartEdge ? noteCenter - hitNote.Width / 2d : noteCenter + hitNote.Width / 2d;
                // With the opposite logical edge fixed, the rendered grabbed edge moves by
                // half the center translation plus half the visual width change. Use that
                // derivative, not absolute rendered coordinates (nor visual width alone).
                var unitSize = GameplayVisualMapper.SizeFor(hitNote.Type, hitNote.Track, 1d);
                var positionUnit = hitNote.Track == Track.Center
                    ? GameplayStageGeometry.CenterUnitPx : GameplayStageGeometry.SideUnitPx;
                var widthUnit = hitNote.Track == Track.Center ? unitSize.X : unitSize.Y;
                edgeVisualScale = (positionUnit + widthUnit) * .5d;
            }
            var v3Drag = CreateV3Drag(hitNote, point, metadata, currentTime, playerSpeed, parentIds);
            _selectDrag = new SelectDrag(hitId, hitNote, point,
                v3Drag is not null ? hitNote.BarTime : BarAt(hitNote.Track, point, metadata, currentTime, playerSpeed,
                    hitNote.V2Metadata?.ScrollSpeedMultiplier ?? 1),
                EditorStagePlacement.CenterAt(track, point.X, point.Y), resize, moveStartEdge,
                groupRuntimeIds, parentIds.OfType<string>().Order(StringComparer.Ordinal).ToArray(), startEdge, edgeVisualScale, v3Drag);
            DragTimeInvalid = false;
            _lastMotionPoint = point;
            return true;
        }
        if (_tool == "PLACE")
        {
            if (_placement is { TailStage: true })
            {
                UpdatePlacement(point, metadata, currentTime, playerSpeed);
                CommitPlacement();
            }
            else if (_placement is null)
            {
                UpdatePlacement(point, metadata, currentTime, playerSpeed);
                if (_placementPreview is { IsWritable: true, TargetPastLine: false, AmbiguousTime: false } preview)
                {
                    PlacementContext++;
                    _headSnapped = preview.Snapped;
                    _placement = new StagePlacementDraft(preview.Time, preview.Center,
                        preview.Width, EditorStagePlacement.CenterAt(_track, point.X, point.Y));
                    UpdatePlacement(point, metadata, currentTime, playerSpeed);
                }
            }
            return true;
        }
        if (_tool != "PATH") return false;
        if (click.DoubleClick)
        {
            _pathDrag = null;
            if (pathBody is { } body)
            {
                var request = body.ResolveInsertion(metadata.BpmTimeline, _gridDivisor,
                    snap: !Input.IsKeyPressed(Key.Z), V3MotionMap.For(metadata));
                if (metadata.SourceChart.FormatVersion == V2Format.MotionVersion &&
                    metadata.SourceChart.AllNotes.FirstOrDefault(pair => pair.Note.Id == request.NoteId).Note is V2PathNote path &&
                    V3EditorStageProjection.InsertionChangesMotion(path, request.Time)) InvalidPathInsert?.Invoke();
                else PathAddRequested?.Invoke(request);
            }
            return true;
        }
        var id = HitNote(point, notes, metadata, currentTime, playerSpeed);
        if (id < 0) return true;
        var note = notes.Single(item => item.Id == id);
        if (note.V2Metadata?.SourceType is not (V2NoteType.Hold or V2NoteType.Mixer)) return true;
        BeginPathDrag(note, point, metadata, currentTime, playerSpeed);
        return true;
    }

    private void BeginPathDrag(Note note, Vector2 point, V2RuntimeChartMetadata metadata,
        double currentTime, double playerSpeed)
    {
        PathNotePicked?.Invoke(note.Id);
        var v3Drag = CreateV3Drag(note, point, metadata, currentTime, playerSpeed, [note.V2Metadata?.ParentSourceId]);
        _pathDrag = new PathDrag(note.Id, note, point,
            v3Drag is not null ? note.BarTime : BarAt(note.Track, point, metadata, currentTime, playerSpeed,
                note.V2Metadata?.ScrollSpeedMultiplier ?? 1),
            EditorStagePlacement.CenterAt(ToEditorTrack(note.Track), point.X, point.Y), v3Drag);
        DragTimeInvalid = false;
    }

    private bool Motion(Vector2 point, V2RuntimeChartMetadata metadata, double currentTime,
        double playerSpeed)
    {
        if (_tool == "PLACE")
        {
            UpdatePlacement(point, metadata, currentTime, playerSpeed);
            return true;
        }
        if (_pathDrag is { } path)
        {
            _pathDrag = path with { Current = point };
            return true;
        }
        if (_selectDrag is null && _panDrag is null) return false;
        // Both the control GuiInput and the root controller fallback may deliver the same motion
        // event; identical design points are the same event and must apply only once.
        if ((point - _lastMotionPoint).LengthSquared() < MotionDedupePxSq) return true;
        _lastMotionPoint = point;
        if (_selectDrag is not null)
        {
            _selectDrag.Current = point;
            return true;
        }
        var delta = point - _panDrag!.Last;
        _panDrag.Last = point;
        PanDelta?.Invoke(delta);
        return true;
    }

    private bool Release(Vector2 point, V2RuntimeChartMetadata metadata, double currentTime,
        double playerSpeed)
    {
        if (_placement is not null)
        {
            if (_placement.TailStage) return true;
            // Apply the release point to the width draft before committing: motion events can
            // be dropped between the last motion and the release, and Hold/Mixer must freeze the
            // head width before the tail stage begins.
            UpdatePlacement(point, metadata, currentTime, playerSpeed);
            if (_type is V2NoteType.Hold or V2NoteType.Mixer)
            {
                _magnet.Reset();
                _placement.BeginTail(_gridDivisor);
                UpdatePlacement(point, metadata, currentTime, playerSpeed);
            }
            else
            {
                CommitPlacement();
                UpdatePlacement(point, metadata, currentTime, playerSpeed);
            }
            return true;
        }
        if (_pathDrag is not { } drag) return ReleaseSelectOrPan(point, metadata, currentTime, playerSpeed);
        _pathDrag = null;
        if (drag.Start.DistanceTo(point) <= ClickThresholdPx)
        {
            PathNotePicked?.Invoke(drag.RuntimeId);
            return true;
        }
        if (PathMoveRequest(drag, point, metadata, currentTime, playerSpeed) is { } pathMove)
            PathMoveRequested?.Invoke(pathMove);
        else InvalidTimeDrag?.Invoke();
        DragTimeInvalid = false;
        _magnet.Reset();
        return true;
    }

    public StagePathMoveRequest? PathPreview(V2RuntimeChartMetadata metadata, double currentTime,
        double playerSpeed) => _pathDrag is { } drag && drag.Start.DistanceTo(drag.Current) > ClickThresholdPx
        ? PathMoveRequest(drag, drag.Current, metadata, currentTime, playerSpeed) : null;

    private StagePathMoveRequest? PathMoveRequest(PathDrag drag, Vector2 point,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed)
    {
        if (!TryEndBar(drag.Note, point, metadata, currentTime, playerSpeed, drag.V3, out var endBar)) return null;
        var source = drag.Note.V2Metadata!;
        var raw = EditorStagePlacement.CenterAt(ToEditorTrack(drag.Note.Track), point.X, point.Y);
        var center = drag.Note.Position + drag.Note.Width / 2 + raw - drag.StartCenter;
        var snapped = MagnetCenter(drag.Note, center, endBar, drag.StartBar, metadata, currentTime, playerSpeed, null);
        return new(source.ParentSourceId,
            source.IsPathNode ? source.SourceId : null, drag.StartBar,
            endBar, drag.StartCenter, snapped is { } value ? drag.StartCenter + value - (drag.Note.Position + drag.Note.Width / 2) : raw,
            !Input.IsKeyPressed(Key.Z), snapped is null ? PositionStep : 0);
    }

    internal void RefreshPlacementTarget(Vector2? point, IReadOnlyList<Note> notes,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed, IReadOnlySet<int> selection)
    {
        if (_tool != "PLACE") return;
        _magnetNotes = notes;
        _magnetSelection = selection;
        if (point is { } p) UpdatePlacement(p, metadata, currentTime, playerSpeed);
        else if (_placement is null) _placementPreview = null;
    }

    internal bool CyclePlacementCandidate(int direction)
    {
        if (_tool != "PLACE" || _placementPreview is not { } preview || _placementCandidates.Count < 2 ||
            _placement is { TailStage: false }) return false;
        var step = direction < 0 ? -1 : 1;
        _placementCandidateIndex = (_placementCandidateIndex + step + _placementCandidates.Count) % _placementCandidates.Count;
        var target = _placementCandidates[_placementCandidateIndex];
        if (_placement is { TailStage: true })
        {
            _placement.UpdateTail(target, _gridDivisor);
            _placementPreview = preview with { TailTime = target, CandidateIndex = _placementCandidateIndex };
        }
        else
        {
            var tail = _type is V2NoteType.Hold or V2NoteType.Mixer
                ? target + ExactBarTime.FromFraction(1, _gridDivisor) : target;
            _placementPreview = preview with { Time = target, TailTime = tail, CandidateIndex = _placementCandidateIndex };
        }
        return true;
    }

    internal void RestoreRejectedTail(EditorPlacementVisual preview, long context)
    {
        if (context != PlacementContext || !preview.TailStage || _placement is not null || _tool != "PLACE" ||
            preview.Type != (int)_type || preview.Track != (int)_track) return;
        _headSnapped = preview.Snapped;
        _placement = new StagePlacementDraft(preview.Time, preview.Center, preview.Width, preview.Center);
        _placement.BeginTail(_gridDivisor);
        _placement.UpdateTail(preview.TailTime, _gridDivisor);
        _placementCandidates = [preview.TailTime];
        _placementCandidateIndex = 0;
        _placementHasPlateau = _placementTooMany = false;
        _placementPreview = preview with { MinimumTailTime = _placement.MinimumTailTime,
            CandidateCount = 1, CandidateIndex = 0, HasTimePlateau = false, TooManyTimes = false };
    }

    private void UpdatePlacement(Vector2 point, V2RuntimeChartMetadata metadata,
        double currentTime, double playerSpeed)
    {
        var snap = !Input.IsKeyPressed(Key.Z);
        var ambiguous = false;
        ExactBarTime TargetTime()
        {
            _placementCandidates = Array.Empty<ExactBarTime>();
            _placementCandidateIndex = 0;
            _placementHasPlateau = _placementTooMany = false;
            if (V3MotionMap.For(metadata) is null)
                return EditorStagePlacement.BarTimeAt(_track, point.X, point.Y, metadata, currentTime, playerSpeed,
                    _gridDivisor, snap, playbackProjection: PlacementUsesPlaybackProjection);
            var previous = _placement is { TailStage: true } ? _placement.TailTime : _placementPreview?.Time;
            var result = V3EditorStageProjection.ResolvePlacements(metadata, EditorStagePlacement.ToRuntimeTrack(_track),
                EditorStagePlacement.LogicalRemainingPx(_track, point.X, point.Y), currentTime, playerSpeed,
                _gridDivisor, snap, PlacementAnchor);
            _placementCandidates = result.Candidates;
            _placementHasPlateau = result.HasPlateau;
            _placementTooMany = result.TooManyCandidates;
            if (result.Candidates.Count == 0) { ambiguous = true; return result.Fallback; }
            if (previous is { } time)
                for (var index = 0; index < result.Candidates.Count; index++)
                    if (result.Candidates[index] == time) { _placementCandidateIndex = index; break; }
            return result.Candidates[_placementCandidateIndex];
        }
        bool PastLine(ExactBarTime time) => EditorStagePlacement.IsPastJudgeLine(
            metadata.BpmTimeline.RuntimeSecondsAt(time), currentTime);
        if (_placement is null)
        {
            var time = TargetTime();
            var width = HoverWidth();
            var center = EditorStagePlacement.QuantizePosition(
                EditorStagePlacement.CenterAt(_track, point.X, point.Y), PositionStep);
            var rawCenter = EditorStagePlacement.CenterAt(_track, point.X, point.Y);
            var probe = PlacementNote(time, rawCenter, width, metadata);
            var magnetic = _magnet.Resolve(probe, rawCenter, width, DistancePixels(probe, metadata, currentTime, playerSpeed),
                _magnetNotes, metadata, currentTime, playerSpeed, _magnetSelection);
            if (magnetic is { } aligned) center = aligned;
            _placementPreview = HoverVisual(time, center, width, snap) with {
                TargetPastLine = metadata.SourceChart.FormatVersion != V2Format.MotionVersion && PastLine(time),
                AmbiguousTime = ambiguous, CandidateCount = _placementCandidates.Count,
                CandidateIndex = _placementCandidateIndex, HasTimePlateau = _placementHasPlateau,
                TooManyTimes = _placementTooMany };
            return;
        }

        if (_placement.TailStage)
        {
            var target = TargetTime();
            if (!ambiguous) _placement.UpdateTail(target, _gridDivisor);
        }
        else
        {
            var pointer = EditorStagePlacement.CenterAt(_track, point.X, point.Y);
            _placement.UpdateWidth(pointer, 0);
            var probe = PlacementNote(_placement.Time, _placement.Center, _placement.Width, metadata);
            var aligned = _magnet.Resolve(probe, _placement.Center, _placement.Width,
                DistancePixels(probe, metadata, currentTime, playerSpeed), _magnetNotes, metadata,
                currentTime, playerSpeed, _magnetSelection, symmetricWidth: true);
            if (aligned is { } value) _placement.AlignWidth(value);
            else _placement.UpdateWidth(pointer, WidthStep);
        }
        _placementPreview = new EditorPlacementVisual((int)_type, (int)_track,
            _placement.Time, _placement.TailTime, _placement.Center,
            _placement.Width, _placement.TailStage, _headSnapped, TailSnapped: snap,
            MinimumTailTime: _placement.TailStage ? _placement.MinimumTailTime : null,
            Resizing: !_placement.TailStage, TargetPastLine: _placement.TailStage &&
                metadata.SourceChart.FormatVersion != V2Format.MotionVersion && PastLine(_placement.TailTime),
            AmbiguousTime: ambiguous,
            CandidateCount: _placement is { TailStage: false } ? 1 : _placementCandidates.Count,
            CandidateIndex: _placementCandidateIndex, HasTimePlateau: _placementHasPlateau,
            TooManyTimes: _placementTooMany);
    }

    private double HoverWidth() => Math.Max(EditorStagePlacement.QuantizePosition(_width, WidthStep), .1);

    private EditorPlacementVisual HoverVisual(ExactBarTime time, double center, double width, bool snap)
    {
        var tail = _type is V2NoteType.Hold or V2NoteType.Mixer
            ? time + ExactBarTime.FromFraction(1, _gridDivisor) : time;
        return new((int)_type, (int)_track, time, tail, center, width, false, snap);
    }

    private Note PlacementNote(ExactBarTime time, double center, double width, V2RuntimeChartMetadata metadata) => new()
    {
        Id = -1, SubNoteId = -1, Track = EditorStagePlacement.ToRuntimeTrack(_track),
        Type = _type switch { V2NoteType.Drag => NoteType.Drag, V2NoteType.ExTap => NoteType.ExTap,
            V2NoteType.Hold => NoteType.HoldHead, V2NoteType.Mixer => NoteType.MixerHead,
            V2NoteType.Mine => NoteType.Mine, V2NoteType.BarLine => NoteType.BarLine, _ => NoteType.Tap },
        BarTime = time.ToDouble(), Second = metadata.BpmTimeline.RuntimeSecondsAt(time.ToDouble()),
        BakedSecond = 0, Position = center - width / 2, Width = width,
    };

    private void CommitPlacement()
    {
        if (_placementPreview is not { IsWritable: true, TailValid: true, TargetPastLine: false, AmbiguousTime: false } preview ||
            _placement is null || _placement.TailStage && !_placement.CanCommitTail) return;
        _width = preview.Width;
        _placement = null;
        _placementPreview = null;
        PlaceRequested?.Invoke(new StagePlacementIntent(++_placementSequence, preview.Type, preview.Track,
            preview.Time, preview.Center, preview.Width, preview.TailTime), preview);
    }

    private bool ReleaseSelectOrPan(Vector2 point, V2RuntimeChartMetadata metadata,
        double currentTime, double playerSpeed)
    {
        if (_selectDrag is { } select)
        {
            _selectDrag = null;
            if (select.Start.DistanceTo(point) > ClickThresholdPx)
                ReleaseSelectDrag(select, point, metadata, currentTime, playerSpeed);
            _magnet.Reset();
            return true;
        }
        if (_panDrag is not { } pan) return false;
        _panDrag = null;
        // Apply the tail from the last motion to the release point so panning still lands fully
        // when motion events were dropped by the embedded window; the state clear keeps the
        // controller-forwarded duplicate release from re-applying it.
        if ((point - pan.Last).LengthSquared() >= MotionDedupePxSq)
            PanDelta?.Invoke(point - pan.Last);
        PanEnded?.Invoke();
        return true;
    }

    private void ReleaseSelectDrag(SelectDrag drag, Vector2 point,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed)
    {
        var note = drag.Note;
        var sourceId = note.V2Metadata?.ParentSourceId;
        if (sourceId is null) return;
        if (drag.Resize) NoteResizeRequested?.Invoke(ResizeRequest(drag, point, metadata, currentTime, playerSpeed));
        else if (MoveRequest(drag, point, metadata, currentTime, playerSpeed) is { } move) NoteMoveRequested?.Invoke(move);
        else InvalidTimeDrag?.Invoke();
        DragTimeInvalid = false;
    }

    private StageNoteResizeRequest ResizeRequest(SelectDrag drag, Vector2 point,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed)
    {
        // Side-chart coordinates increase upwards, opposite to screen Y.
        var pointerDelta = drag.Note.Track == Track.Center
            ? point.X - drag.Start.X : drag.Start.Y - point.Y;
        var edge = drag.StartEdge + pointerDelta / drag.EdgeVisualScale;
        var span = EditorStagePlacement.ResizeSnappedFromEdge(drag.Note.Position + drag.Note.Width / 2,
            drag.Note.Width, edge, drag.MoveStartEdge, 0);
        var snapped = _magnet.Resolve(drag.Note, span.Center, span.Width,
            DistancePixels(drag.Note, metadata, currentTime, playerSpeed), _magnetNotes, metadata,
            currentTime, playerSpeed, drag.GroupRuntimeIds, drag.Note.V2Metadata!.ParentSourceId,
            drag.MoveStartEdge ? -1 : 1, resize: true);
        return new StageNoteResizeRequest(drag.Note.V2Metadata!.ParentSourceId, drag.MoveStartEdge,
            snapped ?? edge, snapped is null ? WidthStep : 0,
            drag.Note.Position + (drag.MoveStartEdge ? drag.Note.Width : 0),
            ToEditorTrack(drag.Note.Track), drag.Note.V2Metadata.SourceType);
    }

    private StageNoteMoveRequest? MoveRequest(SelectDrag drag, Vector2 point,
        V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed)
    {
        if (!TryEndBar(drag.Note, point, metadata, currentTime, playerSpeed, drag.V3, out var endBar)) return null;
        var source = drag.Note.V2Metadata!;
        var raw = EditorStagePlacement.CenterAt(ToEditorTrack(drag.Note.Track), point.X, point.Y);
        var center = drag.Note.Position + drag.Note.Width / 2 + raw - drag.StartCenter;
        var snapped = MagnetCenter(drag.Note, center, endBar, drag.StartBar, metadata, currentTime, playerSpeed, drag.GroupRuntimeIds);
        return new(source.ParentSourceId, drag.StartBar, endBar, drag.StartCenter,
            snapped is { } value ? drag.StartCenter + value - (drag.Note.Position + drag.Note.Width / 2) : raw,
            !Input.IsKeyPressed(Key.Z), snapped is null ? PositionStep : 0, drag.MemberIds);
    }

    private double? MagnetCenter(Note note, double center, double endBar, double startBar,
        V2RuntimeChartMetadata metadata, double time, double speed, IReadOnlySet<int>? excluded)
    {
        var bar = Math.Max(0, note.BarTime + endBar - startBar);
        var source = note.V2Metadata!;
        var target = metadata.BpmTimeline.RuntimeSecondsAt(bar);
        var remaining = V3MotionMap.For(metadata) is { } motion
            ? V3EditorStageProjection.Distance(motion, note, target, time, speed)
            : VisualScrollMath.DistancePixels(target, time, GameplayStageGeometry.BaseFallSpeedPx,
                metadata.ScrollMap.RuntimeSpeedAt(bar), speed, source.ScrollSpeedMultiplier);
        return _magnet.Resolve(note, center, note.Width, remaining, _magnetNotes, metadata, time, speed,
            excluded ?? _magnetSelection, source.ParentSourceId);
    }

    private bool TryEdgeResize(Note note, Vector2 point, V2RuntimeChartMetadata metadata,
        double currentTime, double playerSpeed, out bool moveStartEdge)
    {
        moveStartEdge = false;
        if (NoteBounds(note, metadata, currentTime, playerSpeed) is not { } bounds) return false;
        var center = bounds.GetCenter();
        var centerTrack = note.Track == Track.Center;
        // The positive width axis points right on center and up on the side tracks.
        var alongWidth = centerTrack ? point.X - center.X : center.Y - point.Y;
        var halfWidth = (centerTrack ? bounds.Size.X : bounds.Size.Y) * .5f;
        var fromCenter = MathF.Abs(alongWidth);
        if (!(halfWidth > 0)) return false;
        // Preserve the old exterior grab area but reserve the center half for movement even on
        // the legal 12px minimum-size body, where two fixed 14px handles would cover everything.
        var edgeInset = fromCenter < halfWidth ? MathF.Min(EdgeHandlePx, halfWidth * .5f) : EdgeHandlePx;
        if (MathF.Abs(fromCenter - halfWidth) > edgeInset) return false;
        moveStartEdge = alongWidth < 0f;
        return true;
    }

    private Rect2? NoteBounds(Note note, V2RuntimeChartMetadata metadata, double currentTime, double playerSpeed)
    {
        if (VisibleNoteBounds is { } visible) return visible(note);
        var remaining = DistancePixels(note, metadata, currentTime, playerSpeed);
        if (V3MotionMap.For(metadata) is { } motion)
        {
            if (remaining < 0 || note.Second < currentTime) return null;
            note = V3EditorStageProjection.DisplayAt(note, motion, currentTime);
        }
        if (remaining < -60f || remaining > GameplayStageGeometry.PreviewTravelPx(note.Track) + 60f) return null;
        return GameplayVisualMapper.BoundsAt(note, (float)remaining);
    }

    private static double DistancePixels(Note note, V2RuntimeChartMetadata metadata, double currentTime,
        double playerSpeed) => V3MotionMap.For(metadata) is { } map
        ? V3EditorStageProjection.Distance(map, note, note.Second, currentTime, playerSpeed)
        : VisualScrollMath.DistancePixels(note.Second, currentTime, GameplayStageGeometry.BaseFallSpeedPx,
            metadata.ScrollMap.RuntimeSpeedAt(note.BarTime), playerSpeed, note.V2Metadata?.ScrollSpeedMultiplier ?? 1);

    private sealed record V3Drag(double GrabOffset, double PointerAtPress, bool HasLocalMotion);

    private static V3Drag? CreateV3Drag(Note note, Vector2 pointer, V2RuntimeChartMetadata metadata,
        double current, double speed, IEnumerable<string?> members)
    {
        if (V3MotionMap.For(metadata) is not { } motion) return null;
        var parents = members.ToHashSet(StringComparer.Ordinal);
        var local = metadata.SourceChart.AllNotes.Any(pair => parents.Contains(pair.Note.Id) &&
            (pair.Note.SpeedKeys.Count != 0 || pair.Note.PositionKeys.Count != 0 || pair.Note is V2PathNote path &&
                (path.HeadPositionKeys.Count != 0 || path.Nodes.Any(node => node.PositionKeys.Count != 0))));
        var axis = EditorStagePlacement.LogicalRemainingPx(ToEditorTrack(note.Track), pointer.X, pointer.Y);
        return new(axis - V3EditorStageProjection.Distance(motion, note, note.Second, current, speed), axis, local);
    }

    private bool TryEndBar(Note note, Vector2 point, V2RuntimeChartMetadata metadata, double current,
        double speed, V3Drag? v3, out double bar)
    {
        DragTimeInvalid = false;
        if (v3 is null)
        {
            bar = BarAt(note.Track, point, metadata, current, speed, note.V2Metadata?.ScrollSpeedMultiplier ?? 1);
            return true;
        }
        var axis = EditorStagePlacement.LogicalRemainingPx(ToEditorTrack(note.Track), point.X, point.Y);
        bar = note.BarTime;
        if (Math.Abs(axis - v3.PointerAtPress) <= 2) return true;
        // A local track's parent anchor moves with a retime. Refuse approximation on the canvas;
        // the Inspector's exact BarTime remains the explicit, authoritative edit for this case.
        if (v3.HasLocalMotion || !V3EditorStageProjection.TryRetime(metadata, note, axis - v3.GrabOffset,
                current, speed, out bar) || !V3EditorStageProjection.IsUsableRetime(metadata, note,
                SnappedAnchor(note, bar), current, speed))
        {
            DragTimeInvalid = true;
            return false;
        }
        return true;
    }

    private ExactBarTime SnappedAnchor(Note note, double endBar)
    {
        var anchor = note.V2Metadata!.ExactTime;
        var a = EditorStagePlacement.ResolveTarget(note.BarTime, 1, snap: false);
        var b = EditorStagePlacement.ResolveTarget(endBar, 1, snap: false);
        return anchor + EditorStagePlacement.ResolveMoveDelta(anchor, b - a, _gridDivisor, !Input.IsKeyPressed(Key.Z));
    }

    private static double BarAt(Track track, Vector2 point, V2RuntimeChartMetadata metadata,
        double currentTime, double playerSpeed, double noteSpeedMultiplier = 1) =>
        EditorStagePlacement.BarTimeAt(ToEditorTrack(track), point.X, point.Y, metadata,
            currentTime, playerSpeed, 1, false, noteSpeedMultiplier).ToDouble();

    private static EditorTrack ToEditorTrack(Track track) =>
        EditorStagePlacement.ToEditorTrack(track);

    private sealed record PathDrag(int RuntimeId, Note Note, Vector2 Start, double StartBar,
        double StartCenter, V3Drag? V3)
    {
        public Vector2 Current { get; init; } = Start;
    }

    private sealed class SelectDrag
    {
        public SelectDrag(int runtimeId, Note note, Vector2 start, double startBar,
            double startCenter, bool resize, bool moveStartEdge,
            IReadOnlySet<int> groupRuntimeIds, IReadOnlyList<string> memberIds, double startEdge, double edgeVisualScale, V3Drag? v3)
        {
            RuntimeId = runtimeId;
            Note = note;
            Start = start;
            Current = start;
            StartBar = startBar;
            StartCenter = startCenter;
            Resize = resize;
            MoveStartEdge = moveStartEdge;
            GroupRuntimeIds = groupRuntimeIds;
            MemberIds = memberIds;
            StartEdge = startEdge;
            EdgeVisualScale = edgeVisualScale;
            V3 = v3;
        }

        public int RuntimeId { get; }
        public Note Note { get; }
        public Vector2 Start { get; }
        public Vector2 Current { get; set; }
        public double StartBar { get; }
        public double StartCenter { get; }
        public bool Resize { get; }
        public bool MoveStartEdge { get; }
        public IReadOnlySet<int> GroupRuntimeIds { get; }
        public IReadOnlyList<string> MemberIds { get; }
        public double StartEdge { get; }
        public double EdgeVisualScale { get; }
        public V3Drag? V3 { get; }
    }

    private sealed class PanDrag
    {
        public PanDrag(Vector2 start)
        {
            Start = start;
            Last = start;
        }

        public Vector2 Start { get; }
        public Vector2 Last { get; set; }
    }
}
