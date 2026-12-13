using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;

namespace DynamiteUniverse.Editor;

public partial class EditorStagePreview : Control
{
    private readonly GameplayStageRenderer _renderer;
    private readonly EditorStaticStageDisplay _staticDisplay;
    private readonly EditorPlacementOverlay _placementOverlay;
    private readonly EditorBarGuides _barGuides = new();
    public void SetBarGuides(int left, int center, int right)
    {
        _barGuides.SetLevels(left, center, right);
        _authored.SetGuides(left, center, right);
    }
    private readonly EditorAuthoredCanvas _authored;
    private readonly EditorStageClockReadout _clockReadout;
    internal StageViewMode? ViewMode { get; private set; }
    internal bool UsesAuthoredProjection => ViewMode is not null and not StageViewMode.Effects;
    internal EditorAuthoredCanvas AuthoredCanvas => _authored;
    internal EditorStageClockReadout ClockReadout => _clockReadout;
    private readonly Node2D _playbackRoot;
    private readonly EditorAutoPreview _autoPreview;
    private readonly Node2D _hudRoot;
    private EditorPreviewHud? _hud;
    private bool _gamePreview;
    public event Action? PauseRequested;
    public event Action? TransportRequested;
    private V2RuntimeAdapterResult? _adapted;
    private bool _playing;
    private bool _playbackVisible;
    private bool _scrubbing;
    private readonly Node2D _stageRoot;
    private readonly Control _selectionOverlay;
    private readonly EditorStageAuthoring _authoring = new();
    private readonly EditorMarqueeSelection _marquee = new();
    private bool _marqueeTimeValid = true;
    private EditorTrack _selectionTrack = EditorTrack.Center;
    private EditorMarqueeSelection.Candidate[] _marqueeCandidates = Array.Empty<EditorMarqueeSelection.Candidate>();
    internal IReadOnlySet<int> MarqueePreview => UsesAuthoredProjection ? _authored.MarqueePreview : _marquee.Preview;
    public event Action<IReadOnlySet<int>>? NotesBoxSelected;
    private IReadOnlyList<Note> _notes = Array.Empty<Note>();
    private IReadOnlySet<int> _selection = new HashSet<int>();
    private V2RuntimeChartMetadata? _metadata;
    private Rect2 _stageRect;
    private float _stageScale = 1f;
    private float _panOffsetX;
    private float _panOffsetY;
    private double _currentBar;
    private double _currentTime;
    private double _playerSpeed = 1.0;

    public event Action<int, bool>? NotePicked;
    public event Action<int, bool>? NotePressed;
    public event Action<int>? PathNotePicked;
    public event Action<StagePlacementIntent>? PlaceRequested;
    private readonly Dictionary<long, (EditorPlacementVisual Visual, long Context)> _pendingPlacements = [];
    private Vector2? _placementPointer;
    private (bool FreeTime, double PositionStep, double WidthStep) _placementModifiers;
    internal int PendingPlacementCount => ViewMode is null ? _pendingPlacements.Count : _authored.PendingCount;
    internal EditorPlacementVisual? PlacementPreview => ViewMode is null ? _authoring.PlacementPreview : _authored.Placement;
    internal void SetPlacementText(IReadOnlyDictionary<string, string> text)
    {
        _placementOverlay.SetText(text);
        _authored.SetText(text);
        _clockReadout.SetText(text);
    }
    internal void ReadClock(double second, double bar, double playerSpeed, double playbackRate) =>
        _clockReadout.Sample(second, bar, playerSpeed, playbackRate);

    internal void CompleteGeometry(long request, string? reason) => _authored.CompleteGeometry(request, reason);

    internal void RejectPlacement(long id, string reason)
    {
        if (ViewMode is not null) { _authored.RejectPlacement(id, reason); return; }
        if (!_pendingPlacements.Remove(id, out var placement)) return;
        _placementOverlay.RemovePending(id);
        _authoring.RestoreRejectedTail(placement.Visual, placement.Context);
        _placementOverlay.SetFailure(reason);
        RefreshPlacementPreview(resolvePointer: false);
    }
    public event Action<StagePathAddRequest>? PathAddRequested;
    public event Action<StagePathMoveRequest>? PathMoveRequested;
    public event Action<StageNoteMoveRequest>? NoteMoveRequested;
    public event Action<StageNoteResizeRequest>? NoteResizeRequested;
    public event Action? PanStarted;
    public event Action<double>? PanTimeDelta;
    public event Action? PanCanceled;
    public event Action? PanEnded;
    private Vector2? _panOrigin;
    public event Action<double>? WheelSteps;
    public bool WheelReversed { get; set; }
    public event Action<Vector2>? ContextRequested;

    public void CancelGesture()
    {
        if (ViewMode is not null) { _authored.CancelGesture(); return; }
        _marquee.Cancel();
        if (_panOrigin is { } start)
        {
            (_panOffsetX, _panOffsetY) = (start.X, start.Y);
            PanCanceled?.Invoke();
            LayoutStage();
        }
        _authoring.Cancel();
        _placementPointer = null;
        _placementOverlay.SetFailure(null);
        RefreshPlacementPreview(resolvePointer: false);
        _selectionOverlay.QueueRedraw();
    }

    public void SetEffectLevel(HitEffectLevel level)
    {
        if (_hud is not null) _hud.Motion = level switch
        {
            HitEffectLevel.Off => DynamiteUniverse.Ui.UiMotionMode.Off,
            HitEffectLevel.Reduced => DynamiteUniverse.Ui.UiMotionMode.Reduced,
            _ => DynamiteUniverse.Ui.UiMotionMode.Full,
        };
        _autoPreview.SetEffectLevel(level);
        if (_playbackVisible && _adapted is not null)
        {
            _autoPreview.Reset(_adapted, _currentTime, _playerSpeed);
            _autoPreview.SetPaused(!_playing && !_scrubbing);
        }
    }

    public bool HasActiveDrag => ViewMode is null ? _authoring.HasActiveDrag || _marquee.Active : _authored.HasActiveGesture;
    internal bool CapturesPointer => ViewMode is null ? _authoring.CapturesPointer || _marquee.Active : _authored.CapturesPointer;
    internal void LoseNativePointer() { if (ViewMode is not null) _authored.LoseCapture(); }
    internal void ClearNativeChartGestures() { if (ViewMode is not null) _authored.ClearChartGestures(); else CancelGesture(); }

    public EditorStagePreview()
    {
        ClipContents = true;
        _authoring.PathNotePicked += id => PathNotePicked?.Invoke(id);
        _authoring.PlaceRequested += SendPlacement;
        _authoring.PathAddRequested += request => PathAddRequested?.Invoke(request);
        _authoring.PathMoveRequested += request => PathMoveRequested?.Invoke(request);
        _authoring.NotePressed += (id, additive) => NotePressed?.Invoke(id, additive);
        _authoring.NoteMoveRequested += request => NoteMoveRequested?.Invoke(request);
        _authoring.NoteResizeRequested += request => NoteResizeRequested?.Invoke(request);
        _authoring.PanStarted += () =>
        {
            _panOrigin = new Vector2(_panOffsetX, _panOffsetY);
            PanStarted?.Invoke();
        };
        _authoring.PanDelta += OnPanDelta;
        _authoring.PanEnded += () =>
        {
            _panOrigin = null;
            PanEnded?.Invoke();
        };
        MouseFilter = MouseFilterEnum.Stop;
        _stageRoot = new Node2D { Name = "GameplayStage" };
        AddChild(_stageRoot);
        _renderer = new GameplayStageRenderer
        {
            Position = new Vector2(0f, 40f),
            ShowControlNodes = true,
        };
        _barGuides.Position = _renderer.Position;
        _stageRoot.AddChild(_barGuides);
        _stageRoot.AddChild(_renderer);
        _renderer.BuildCommunityStageChrome(40f, gameplayHud: true);
        _staticDisplay = new(_renderer);
        _playbackRoot = new Node2D { Name = "AutoPlayback", Position = new Vector2(0, 40), Visible = false };
        _stageRoot.AddChild(_playbackRoot);
        _autoPreview = new(_playbackRoot);
        _authoring.VisibleNoteCandidates = SelectableBodies;
        _authoring.VisibleNoteBounds = SelectableBounds;
        _placementOverlay = new EditorPlacementOverlay
        {
            Position = new Vector2(0f, 40f), Size = new Vector2(1920f, 1080f),
            MouseFilter = MouseFilterEnum.Ignore, ZIndex = 5,
        };
        _stageRoot.AddChild(_placementOverlay);
        _authoring.InvalidTimeDrag += () => _placementOverlay.ShowV3DragError();
        _authoring.InvalidPathInsert += () => _placementOverlay.ShowV3InsertError();
        _selectionOverlay = new Control { MouseFilter = MouseFilterEnum.Ignore, ZIndex = 10 };
        AddChild(_selectionOverlay);
        _selectionOverlay.Draw += DrawSelection;
        _authored = new() { Name = "AuthoredCanvas", Visible = false };
        AddChild(_authored);
        _authored.NotePicked += (id, additive) => NotePressed?.Invoke(id, additive);
        _authored.PathPicked += id => PathNotePicked?.Invoke(id);
        _authored.BoxSelected += ids => NotesBoxSelected?.Invoke(ids);
        _authored.PlaceRequested += intent => PlaceRequested?.Invoke(intent);
        _authored.PathAddRequested += request => PathAddRequested?.Invoke(request);
        _authored.PathMoveRequested += request => PathMoveRequested?.Invoke(request);
        _authored.NoteMoveRequested += request => NoteMoveRequested?.Invoke(request);
        _authored.NoteResizeRequested += request => NoteResizeRequested?.Invoke(request);
        _authored.PanStarted += () => PanStarted?.Invoke();
        _authored.PanCanceled += () => PanCanceled?.Invoke();
        _authored.PanEnded += () => PanEnded?.Invoke();
        _authored.PanTimeDelta += delta => PanTimeDelta?.Invoke(delta);
        _authored.ContextRequested += point => ContextRequested?.Invoke(point);
        _clockReadout = new() { Name = "StageClock", ZIndex = 25, Visible = false };
        AddChild(_clockReadout);
        _hudRoot = new Node2D { Name = "EditorHud", ZIndex = 15 };
        AddChild(_hudRoot);
        Resized += () => { LoseNativePointer(); LayoutStage(); };
        VisibilityChanged += () => { if (!IsVisibleInTree()) LoseNativePointer(); RefreshStaticDisplay(); };
        MouseExited += () =>
        {
            if (ViewMode is not null) { _authored.ClearPointer(); return; }
            if (CapturesPointer) return;
            _placementPointer = null;
            RefreshPlacementPreview();
        };
        GuiInput += input => HandlePointerInput(input);
    }

    private void SendPlacement(StagePlacementIntent intent, EditorPlacementVisual visual)
    {
        if (PlaceRequested is not { } send) return;
        _pendingPlacements.Add(intent.RequestId, (visual, _authoring.PlacementContext));
        _placementOverlay.AddPending(intent.RequestId, visual);
        send(intent);
    }

    public override void _Ready()
    {
        _hud = new EditorPreviewHud(_hudRoot, () => PauseRequested?.Invoke(), () => TransportRequested?.Invoke());
        _hud.SetGamePreview(_gamePreview, UsesAuthoredProjection);
        // Canvas stretch can change even without a logical Control resize.
        GetViewport().SizeChanged += OnViewportSizeChanged;
        LayoutStage();
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= OnViewportSizeChanged;

    private void OnViewportSizeChanged()
    {
        LoseNativePointer();
        RefreshStaticDisplay();
    }

    private (V2RuntimeAdapterResult Chart, string Title, string Difficulty, int? Level, double Duration)? _pendingHud;
    public void SetHudChart(V2RuntimeAdapterResult chart, string title, string difficulty, int? level, double audioLength)
    {
        if (UsesAuthoredProjection) _pendingHud = (chart, title, difficulty, level, audioLength);
        else
        {
            _pendingHud = null;
            _hud?.SetChart(chart, title, difficulty, level, audioLength);
        }
    }

    internal void SetStageView(StageViewMode mode)
    {
        if (ViewMode == mode) return;
        _authored.SetView(mode); // Ends an old capture while the old projection is still installed.
        ViewMode = mode;
        _gamePreview = mode == StageViewMode.Effects;
        _stageRoot.Visible = _gamePreview;
        _authored.Visible = !_gamePreview;
        _hudRoot.Visible = _gamePreview;
        _clockReadout.Authored = !_gamePreview;
        _clockReadout.QueueRedraw();
        _clockReadout.Visible = true;
        _barGuides.Hide(); _selectionOverlay.Hide(); _placementOverlay.Hide();
        if (_gamePreview && _pendingHud is { } pending)
            SetHudChart(pending.Chart, pending.Title, pending.Difficulty, pending.Level, pending.Duration);
        _hud?.SetGamePreview(_gamePreview, UsesAuthoredProjection);
        _scrubbing = false;
        if (_gamePreview && _adapted is not null)
            _autoPreview.Reset(_adapted, _currentTime, _playerSpeed);
        SetPlaybackVisible(_gamePreview && _adapted is not null);
        _autoPreview.SetPaused(!_gamePreview || !_playing);
        _authored.SetClock(_currentBar);
        LayoutStage();
    }

    internal void MaterializeEffects(V2RuntimeAdapterResult chart, double second)
    {
        if (_pendingHud is { } pending)
            SetHudChart(chart, pending.Title, pending.Difficulty, pending.Level, pending.Duration);
        SetChart(chart, preserveCurrentBar: true, second: second);
    }

    public void SetGamePreview(bool enabled)
    {
        if (ViewMode is not null || _gamePreview == enabled) return;
        CancelGesture();
        _gamePreview = enabled;
        _hud?.SetGamePreview(enabled);
        _barGuides.Visible = _selectionOverlay.Visible = _placementOverlay.Visible = !enabled;
        if (enabled && _adapted is not null)
        {
            _autoPreview.Reset(_adapted, _currentTime, _playerSpeed);
            SetPlaybackVisible(true);
            _autoPreview.SetPaused(!_playing);
        }
        else if (!_playing) SetPlaybackVisible(false);
        LayoutStage();
    }

    public void SetPlacementAnchor(ExactBarTime? anchor)
    {
        if (ViewMode is not null) _authored.SetAnchor(anchor);
        else _authoring.PlacementAnchor = anchor;
    }

    internal bool CyclePlacementCandidate(int direction)
    {
        if (ViewMode is not null || !_authoring.CyclePlacementCandidate(direction)) return false;
        RefreshPlacementPreview(resolvePointer: false);
        return true;
    }

    public double CurrentBar
    {
        get => _currentBar;
        set => SetCurrentClock(_metadata?.BpmTimeline.RuntimeSecondsAt(value) ?? value * 1.6, value);
    }

    internal void SetCurrentClock(double second, double bar)
    {
        _scrubbing = false;
        _currentBar = bar;
        _currentTime = second;
        if (UsesAuthoredProjection) { _authored.SetClock(bar); return; }
        // Assignments are discontinuities (seek/PAN/edit), never playback ticks.
        if ((_playing || _gamePreview) && _adapted is not null) _autoPreview.Reset(_adapted, second, _playerSpeed);
        SetPlaybackVisible(_playing || _gamePreview);
        if (_gamePreview) _autoPreview.SetPaused(!_playing);
        RefreshStaticDisplay();
        RefreshPlacementPreview();
        _selectionOverlay.QueueRedraw();
    }

    private bool _objectSnap;
    public void SetObjectSnap(bool enabled) { _objectSnap = enabled; RefreshMagnetViewport(); }
    private void RefreshMagnetViewport() => _authoring.SetMagnet(_objectSnap, _stageScale,
        new Rect2(-_panOffsetX, -40 - _panOffsetY, 1920, 1080));

    public void SetAuthoring(string tool, V2NoteType type, EditorTrack track, double width, int gridDivisor,
        bool positionSnap = true)
    {
        if (ViewMode is not null) { _authored.Configure(tool, type, width, gridDivisor, positionSnap); return; }
        _marquee.Cancel();
        _selectionTrack = track;
        _authoring.Configure(tool, type, track, width, gridDivisor, positionSnap);
        RefreshPlacementPreview();
        _selectionOverlay.QueueRedraw();
    }

    public void SetChart(V2RuntimeAdapterResult adapted, bool preserveCurrentBar = false, double? second = null,
        long appliedPlacementThrough = 0)
    {
        if (ViewMode is not null)
        {
            _adapted = adapted;
            _metadata = adapted.Metadata;
            _authored.SetChart(adapted, preserveCurrentBar, appliedPlacementThrough);
            var nativeBar = second is { } nativeTime ? _metadata.BpmTimeline.RuntimeBarAt(nativeTime) : preserveCurrentBar ? _currentBar : 0;
            SetCurrentClock(second ?? _metadata.BpmTimeline.RuntimeSecondsAt(nativeBar), nativeBar);
            return;
        }
        _marquee.Cancel();
        _authoring.Cancel(keepPlacement: preserveCurrentBar);
        _authoring.ObserveAppliedPlacements(appliedPlacementThrough);
        if (!preserveCurrentBar)
        {
            _pendingPlacements.Clear();
            _placementOverlay.ClearPending();
            _placementPointer = null;
        }
        else if (_pendingPlacements.Count > 0 && appliedPlacementThrough > 0)
        {
            foreach (var id in _pendingPlacements.Keys.Where(id => id <= appliedPlacementThrough).ToArray())
            {
                _pendingPlacements.Remove(id);
                _placementOverlay.RemovePending(id);
            }
        }
        _adapted = adapted;
        _metadata = adapted.Metadata;
        // Authoring, marquee, queries and playback always retain the complete adapted graph.
        _notes = adapted.RuntimeChart.AllNotes.ToArray();
        _staticDisplay.SetSource(_notes, adapted.Metadata);
        _selection = new HashSet<int>();
        if (!preserveCurrentBar)
        {
            _panOffsetX = 0;
            _panOffsetY = 0;
            LayoutStage(refreshStatic: false); // CurrentBar below publishes the final clock and mode.
        }
        var bar = second is { } time ? adapted.Metadata.BpmTimeline.RuntimeBarAt(time)
            : preserveCurrentBar ? _currentBar : 0;
        if (preserveCurrentBar && _playbackVisible && !_playing && _authoring.Tool == "PLACE")
        {
            // A placement receipt can arrive between wheel detents. Install silently at the
            // current clock without swapping the judged view for an unrelated unjudged picture.
            _currentBar = bar;
            _currentTime = second ?? adapted.Metadata.BpmTimeline.RuntimeSecondsAt(bar);
            _autoPreview.Reset(adapted, _currentTime, _playerSpeed);
            _autoPreview.SetPaused(!_scrubbing);
            RefreshPlacementPreview();
            _selectionOverlay.QueueRedraw();
        }
        else CurrentBar = bar;
    }

    public void SetPlayerSpeed(double multiplier)
    {
        _playerSpeed = multiplier;
        if (_playbackVisible) _autoPreview.SetSpeed(multiplier);
        RefreshStaticDisplay();
        RefreshPlacementPreview();
        _selectionOverlay.QueueRedraw();
    }

    public void SetPlaying(bool playing)
    {
        if (UsesAuthoredProjection) { _playing = playing; _scrubbing = false; return; }
        if (playing && !_playbackVisible && _adapted is not null)
        {
            _autoPreview.Reset(_adapted, _currentTime, _playerSpeed);
            SetPlaybackVisible(true);
        }
        _scrubbing = false;
        _playing = playing;
        _autoPreview.SetPaused(!playing);
        // Pause freezes the same judged frame regardless of the current authoring tool.
        RefreshPlacementPreview();
    }

    public void AdvancePlayback(double second, double delta)
    {
        if (!_playing || _adapted is null) return;
        _currentTime = second;
        _currentBar = _adapted.Metadata.BpmTimeline.RuntimeBarAt(second);
        if (UsesAuthoredProjection) { _authored.SetClock(_currentBar); return; }
        _autoPreview.Advance(second, delta);
        RefreshPlacementPreview();
        _selectionOverlay.QueueRedraw();
    }

    public void ScrubTo(double second)
    {
        if (_adapted is null || second == _currentTime) return;
        if (UsesAuthoredProjection) { SetCurrentClock(second, _adapted.Metadata.BpmTimeline.RuntimeBarAt(second)); return; }
        if (!_playbackVisible || second < _currentTime)
            _autoPreview.Reset(_adapted, Math.Min(second, _currentTime), _playerSpeed);
        if (second > _currentTime) _autoPreview.ScrubForward(second);
        _currentTime = second;
        _currentBar = _adapted.Metadata.BpmTimeline.RuntimeBarAt(second);
        _scrubbing = !_playing;
        SetPlaybackVisible(true);
        _autoPreview.SetPaused(false);
        RefreshPlacementPreview();
        _selectionOverlay.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (UsesAuthoredProjection) _authored.RefreshModifiers();
        if (ViewMode is null && !_gamePreview && _authoring.Tool == "PLACE")
        {
            var modifiers = (Input.IsKeyPressed(Key.Z), _authoring.PositionStep, _authoring.WidthStep);
            if (modifiers != _placementModifiers) RefreshPlacementPreview();
        }
        if (_hud is not null && !UsesAuthoredProjection)
        {
            _hud.Playing = _playing;
            _hud.Update(_currentTime, delta, _renderer);
        }
        // Wheel navigation moves chart time discretely; effects still decay in real time.
        if (!_scrubbing || _playbackRoot.ProcessMode == ProcessModeEnum.Disabled) return;
        _autoPreview.Advance(_currentTime, delta);
        _selectionOverlay.QueueRedraw();
    }

    public void SuspendPlayback(bool suspended) => _autoPreview.SetPaused(UsesAuthoredProjection || suspended || (!_playing && !_scrubbing));

    private void SetPlaybackVisible(bool visible)
    {
        _playbackVisible = visible;
        _playbackRoot.Visible = visible;
        _renderer.NoteLayer.Visible = !visible;
    }

    public void SetSelection(IReadOnlySet<int> selection)
    {
        _selection = selection;
        _authored.SetSelection(selection);
        _selectionOverlay.QueueRedraw();
    }

    private bool IsPointerInside(Vector2 point) => new Rect2(Vector2.Zero, Size).HasPoint(point);
    private Vector2 RailPoint(Vector2 point) => (point - _stageRect.Position) / _stageScale -
        new Vector2(_panOffsetX, 40 + _panOffsetY);

    private void RefreshPlacementPreview(bool resolvePointer = true)
    {
        if (ViewMode is not null) return;
        _barGuides.SetClock(_metadata, _currentTime, _playerSpeed);
        _authoring.PlacementUsesPlaybackProjection = _playbackVisible;
        if (!_gamePreview && _authoring.Tool == "PLACE" && _metadata is { } metadata)
        {
            _placementModifiers = (Input.IsKeyPressed(Key.Z), _authoring.PositionStep, _authoring.WidthStep);
            if (resolvePointer)
                _authoring.RefreshPlacementTarget(_placementPointer is { } local && _stageScale > 0 ? RailPoint(local) : null,
                    _notes, metadata, _currentTime, _playerSpeed, _selection);
        }
        _placementOverlay.SetPlacement(_authoring.PlacementPreview, _metadata, _currentTime, _playerSpeed,
            _playbackVisible ? null : _staticDisplay.VisibleBodies, playbackProjection: _playbackVisible);
        if (_marquee.Active) UpdateMarquee(_marquee.Pointer);
    }

    private double DistancePixels(Note note, double time) => _metadata is null ? 0 :
        V3MotionMap.For(_metadata) is { } motion ? V3EditorStageProjection.Distance(motion, note, note.Second, time, _playerSpeed) :
        VisualScrollMath.DistancePixels(note.Second, time, GameplayStageGeometry.BaseFallSpeedPx,
            _metadata.ScrollMap.RuntimeSpeedAt(note.BarTime), _playerSpeed,
            note.V2Metadata?.ScrollSpeedMultiplier ?? 1.0);

    private void RefreshStaticDisplay()
    {
        if (ViewMode is not null || _metadata is null) return;
        // ClipContents clips the entire Control, not the inner 16:9 design rectangle. Use
        // the actual renderer-to-Control transform including both PAN axes and the 40px rail offset.
        var visible = !_playbackVisible && IsVisibleInTree() && Size.X > 0 && Size.Y > 0;
        var view = EditorStaticViewport.Unbounded;
        if (visible)
        {
            var transform = _stageRoot.Transform * _renderer.Transform;
            var screen = GetScreenTransform();
            if (transform.X.Y == 0 && transform.Y.X == 0 && transform.X.X == transform.Y.Y &&
                screen.X.Y == 0 && screen.Y.X == 0)
                view = EditorStaticViewport.FromControl(Size.X, Size.Y, transform.Origin.X, transform.Origin.Y,
                    transform.X.X, Mathf.Min(screen.X.X, screen.Y.Y));
        }
        _staticDisplay.Refresh(visible, view, _currentTime, _playerSpeed);
    }

    private void LayoutStage() => LayoutStage(refreshStatic: true);
    private void LayoutStage(bool refreshStatic)
    {
        var scale = Mathf.Min(Size.X / 1920f, Size.Y / 1080f);
        _stageScale = scale;
        RefreshMagnetViewport();
        var stageSize = new Vector2(1920f, 1080f) * scale;
        _stageRect = new Rect2((Size - stageSize) * .5f, stageSize);
        _hudRoot.Position = _stageRect.Position;
        _hudRoot.Scale = Vector2.One * scale;
        _authored.Position = _stageRect.Position;
        _authored.Scale = Vector2.One * scale;
        _clockReadout.Position = _stageRect.Position;
        _clockReadout.Size = new Vector2(EditorAuthoredProjection.DesignWidth, EditorAuthoredProjection.DesignHeight);
        _clockReadout.Scale = Vector2.One * scale;
        _stageRoot.Position = _stageRect.Position + (_gamePreview ? Vector2.Zero : new Vector2(_panOffsetX * scale, _panOffsetY * scale));
        _stageRoot.Scale = Vector2.One * scale;
        var visibleStage = scale > 0 ? new Rect2(-_stageRoot.Position / scale - _renderer.Position, Size / scale) : default;
        _barGuides.SetViewport(visibleStage);
        _placementOverlay.SetVisibleStage(visibleStage);
        _selectionOverlay.Size = Size;
        if (refreshStatic)
        {
            RefreshStaticDisplay();
            RefreshPlacementPreview();
        }
        _selectionOverlay.QueueRedraw();
    }

    private void OnPanDelta(Vector2 designDelta)
    {
        _panOffsetX += designDelta.X;
        if (Input.IsKeyPressed(Key.Shift)) _panOffsetY += designDelta.Y;
        LayoutStage();
        if (!Input.IsKeyPressed(Key.Shift)) PanTimeDelta?.Invoke(designDelta.Y);
    }

    private IEnumerable<Note> SelectableBodies() => _playbackVisible
        ? _autoPreview.SelectableBodies : _staticDisplay.VisibleBodies.Select(point => point.Note);

    private Rect2? SelectableBounds(Note note)
    {
        if (_stageScale <= 0 || note.V2Metadata?.IsShapeSample == true) return null;
        var bounds = _playbackVisible ? _autoPreview.BodyBounds(note.Id) : _staticDisplay.BoundsOf(note.Id);
        var clip = new Rect2(RailPoint(Vector2.Zero), Size / _stageScale);
        return bounds is { } rect && clip.Intersects(rect) ? rect : null;
    }

    internal Rect2? SelectionBounds(Note note) => ViewMode is null ? SelectableBounds(note)?.Grow(10) :
        UsesAuthoredProjection ? _authored.BodyOf(note.Id) : null;

    private void DrawSelection()
    {
        DrawDragGhost();
        DrawPathGhost();
        if (_authoring.DragTimeInvalid) _placementOverlay.ShowV3DragError();
        if (_authoring.MagnetGuide is { } guide)
        {
            var offset = _stageRect.Position + new Vector2(_panOffsetX, 40 + _panOffsetY) * _stageScale;
            var from = offset + guide.From * _stageScale;
            var to = offset + guide.To * _stageScale;
            _selectionOverlay.DrawLine(from, to, new Color("35e0ff"), 1.5f, true);
            _selectionOverlay.DrawCircle(to, 4, new Color("35e0ff"), false, 1.5f);
            _selectionOverlay.DrawString(ThemeDB.FallbackFont, from + new Vector2(10, -10),
                guide.Feature == 0 ? "CENTER" : guide.Feature < 0 ? "START EDGE" : "END EDGE", fontSize: 14, modulate: new Color("35e0ff"));
        }
        if (_marquee.Active && _marquee.Moved && _marqueeTimeValid)
        {
            var start = MarqueeScreenPoint(_marquee.Start);
            var end = MarqueeScreenPoint(_marquee.End);
            var rect = new Rect2(start, end - start).Abs().Intersection(new Rect2(Vector2.Zero, Size));
            if (rect.HasArea())
            {
                _selectionOverlay.DrawRect(rect, new Color(.21f, .88f, 1f, .10f));
                _selectionOverlay.DrawRect(rect, new Color("35e0ff"), false, 1.5f);
            }
            _selectionOverlay.DrawString(ThemeDB.FallbackFont, _marquee.Pointer + new Vector2(12, -12),
                $"{_marquee.Preview.Count}", fontSize: 18, modulate: new Color("35e0ff"));
        }
        var selected = _marquee.Active && _marquee.Moved && _marqueeTimeValid ? _marquee.Preview : _selection;
        foreach (var note in SelectableBodies())
        {
            if (!selected.Contains(note.Id)) continue;
            if (SelectionBounds(note) is not { } rect) continue;
            rect.Position += new Vector2(0f, 40f);
            var scale = _stageRect.Size.X / 1920f;
            rect = new Rect2(_stageRect.Position + new Vector2(_panOffsetX * scale, _panOffsetY * scale) + rect.Position * scale,
                rect.Size * scale);
            var color = note.Type is NoteType.HoldNode or NoteType.MixerNode
                ? new Color("ff4d8f") : new Color("35e0ff");
            _selectionOverlay.DrawRect(rect, new Color(color, .12f));
            _selectionOverlay.DrawRect(rect, color, false, 2f);
            const float corner = 10f;
            _selectionOverlay.DrawLine(rect.Position, rect.Position + new Vector2(corner, 0f), Colors.White, 2f, true);
            _selectionOverlay.DrawLine(rect.Position, rect.Position + new Vector2(0f, corner), Colors.White, 2f, true);
        }
    }

    private void DrawDragGhost()
    {
        if (_metadata is not { } metadata ||
            !_authoring.TryGetSelectPreview(metadata, _currentTime, _playerSpeed,
                out var runtimeId, out var groupRuntimeIds, out var request, out var resize)) return;
        var members = _notes.Where(note => groupRuntimeIds.Contains(note.Id)).ToArray();
        // Only parent heads change position. MovePathNoteCommand shifts node times, not their
        // centers/widths, so only heads constrain the shared center delta.
        var heads = members.Where(note => note.V2Metadata?.IsPathNode != true).ToArray();
        var move = (Bar: ExactBarTime.Zero, Center: 0d);
        if (request is not null)
        {
            var anchor = heads.FirstOrDefault(note => note.V2Metadata?.ParentSourceId == request.NoteId);
            if (anchor is null) return;
            var delta = ExactTime(request.EndBar) - ExactTime(request.StartBar);
            delta = EditorStagePlacement.ResolveMoveDelta(anchor.V2Metadata!.ExactTime, delta,
                _authoring.GridDivisor, request.Snap);
            move = ClampedMove(heads, delta, EditorStagePlacement.ResolvePositionDelta(
                anchor.Position + anchor.Width / 2d, request.EndCenter - request.StartCenter, request.PositionStep));
        }
        var color = new Color("ffd166");
        foreach (var note in members)
        {
            if (resize is not null && note.Id != runtimeId) continue;
            var center = note.Position + note.Width * .5;
            var width = note.Width;
            if (resize is not null)
            {
                var span = EditorStagePlacement.ResizeSnappedFromEdge(center, width,
                    resize.Edge, resize.MoveStartEdge, resize.WidthStep);
                center = span.Center;
                width = span.Width;
            }
            else if (note.V2Metadata?.IsPathNode != true) center = EditorSpatialMath.Add(center, move.Center);
            var bar = (note.V2Metadata!.ExactTime + move.Bar).ToDouble();
            if (GhostRect(note, metadata, bar, center, width) is not { } rect) continue;
            rect = new Rect2(_stageRect.Position + new Vector2(_panOffsetX * _stageScale, _panOffsetY * _stageScale) +
                rect.Position * _stageScale, rect.Size * _stageScale);
            _selectionOverlay.DrawRect(rect, new Color(color, .18f));
            _selectionOverlay.DrawRect(rect, color, false, 2f);
        }
    }

    private void DrawPathGhost()
    {
        if (_metadata is not { } metadata ||
            _authoring.PathPreview(metadata, _currentTime, _playerSpeed) is not { } request) return;
        var note = _notes.FirstOrDefault(item => item.V2Metadata?.SourceId == (request.NodeId ?? request.NoteId));
        if (note?.V2Metadata is not { } source) return;
        var delta = EditorStagePlacement.ResolveMoveDelta(source.ExactTime,
            ExactTime(request.EndBar) - ExactTime(request.StartBar), _authoring.GridDivisor, request.Snap);
        var originalCenter = note.Position + note.Width / 2d;
        var center = EditorSpatialMath.Add(originalCenter, EditorStagePlacement.ResolvePositionDelta(originalCenter,
            request.EndCenter - request.StartCenter, request.PositionStep));
        if (GhostRect(note, metadata, (source.ExactTime + delta).ToDouble(), center, note.Width) is not { } rect) return;
        rect = new Rect2(_stageRect.Position + new Vector2(_panOffsetX * _stageScale, _panOffsetY * _stageScale) +
            rect.Position * _stageScale, rect.Size * _stageScale);
        _selectionOverlay.DrawRect(rect, new Color("ffd166"), false, 2f);
    }

    private static ExactBarTime ExactTime(double bar) => ExactBarTime.FromFraction(
        (long)Math.Round(Math.Max(0, bar) * 1_000_000d), 1_000_000);

    private static (ExactBarTime Bar, double Center) ClampedMove(IReadOnlyList<Note> heads,
        ExactBarTime delta, double centerDelta)
    {
        var earliest = heads.Min(note => note.V2Metadata!.ExactTime);
        if (earliest + delta < ExactBarTime.Zero) delta = ExactBarTime.Zero - earliest;
        return (delta, centerDelta);
    }

    private Rect2? GhostRect(Note note, V2RuntimeChartMetadata metadata,
        double bar, double center, double width)
    {
        var second = metadata.BpmTimeline.RuntimeSecondsAt(bar);
        var motion = V3MotionMap.For(metadata);
        var remaining = motion is null ? VisualScrollMath.DistancePixels(second, _currentTime,
            GameplayStageGeometry.BaseFallSpeedPx, metadata.ScrollMap.RuntimeSpeedAt(bar), _playerSpeed,
            note.V2Metadata?.ScrollSpeedMultiplier ?? 1d) :
            V3EditorStageProjection.Distance(motion, note, second, _currentTime, _playerSpeed);
        if (motion is not null)
        {
            if (remaining < 0 || second < _currentTime) return null;
            center += motion.PositionOffset(note, _currentTime);
        }
        if (remaining < -100f || remaining > GameplayStageGeometry.PreviewTravelPx(note.Track) + 100f)
            return null;
        var ghost = new Note
        {
            Id = note.Id,
            SubNoteId = note.SubNoteId,
            Type = note.Type,
            Track = note.Track,
            BarTime = bar,
            Position = center - width * .5,
            Width = width,
            Second = second,
            BakedSecond = second,
        };
        var rect = GameplayVisualMapper.BoundsAt(ghost, (float)remaining, grow: 10f);
        rect.Position += new Vector2(0f, 40f);
        return rect;
    }

    private EditorMarqueeSelection.Point? MarqueePoint(Vector2 pointer)
    {
        var point = (pointer - _stageRect.Position) / _stageScale - new Vector2(_panOffsetX, 40 + _panOffsetY);
        var face = _marquee.Active ? _marquee.Track : _selectionTrack;
        ExactBarTime time;
        if (_metadata!.SourceChart.FormatVersion == V2Format.MotionVersion)
        {
            if (!V3EditorStageProjection.TryPlace(_metadata, EditorStagePlacement.ToRuntimeTrack(face),
                EditorStagePlacement.LogicalRemainingPx(face, point.X, point.Y), _currentTime, _playerSpeed,
                _authoring.GridDivisor, snap: false, out time)) return null;
        }
        else time = EditorStagePlacement.BarTimeAt(face, point.X, point.Y, _metadata, _currentTime, _playerSpeed,
            _authoring.GridDivisor, snap: false);
        var center = EditorStagePlacement.CenterAt(face, point.X, point.Y);
        return new EditorMarqueeSelection.Point(time, center);
    }

    private void UpdateMarquee(Vector2 pointer)
    {
        if (MarqueePoint(pointer) is { } candidate)
        {
            if (!_marqueeTimeValid) _placementOverlay.SetFailure(null);
            _marqueeTimeValid = true;
            _marquee.Update(pointer, candidate, _marqueeCandidates);
        }
        else { _marqueeTimeValid = false; _placementOverlay.ShowV3DragError(); }
    }

    private Vector2 MarqueeScreenPoint(EditorMarqueeSelection.Point point)
    {
        var bar = point.Time.ToDouble();
        var second = _metadata!.BpmTimeline.RuntimeSecondsAt(bar);
        var remaining = V3MotionMap.For(_metadata) is { } motion
            ? V3EditorStageProjection.Distance(motion, null, second, _currentTime, _playerSpeed)
            : VisualScrollMath.DistancePixels(second, _currentTime,
                GameplayStageGeometry.BaseFallSpeedPx, _metadata.ScrollMap.RuntimeSpeedAt(bar), _playerSpeed);
        var design = GameplayStageGeometry.PositionAt(EditorStagePlacement.ToRuntimeTrack(_marquee.Track), point.Center, (float)remaining);
        return _stageRect.Position + (new Vector2(design.X, design.Y) + new Vector2(_panOffsetX, 40 + _panOffsetY)) * _stageScale;
    }

    private void BeginMarquee(Vector2 pointer, bool additive)
    {
        // Source heads retain exact time/center even after Auto has recycled all visual bodies.
        var source = _selectionTrack switch
        {
            EditorTrack.Left => _metadata!.SourceChart.NotesLeft,
            EditorTrack.Right => _metadata!.SourceChart.NotesRight,
            _ => _metadata!.SourceChart.NotesCenter,
        };
        _marqueeCandidates = source.Select(note => new EditorMarqueeSelection.Candidate(
            _metadata!.RuntimeIdsBySourceId[note.Id], note.Time, note.Center)).ToArray();
        if (MarqueePoint(pointer) is not { } start) { _placementOverlay.ShowV3DragError(); return; }
        _marqueeTimeValid = true;
        _marquee.Begin(_selectionTrack, pointer, start, _selection, additive);
    }

    public void HandlePointerInput(InputEvent input, bool viewportCoordinates = false)
    {
        if (_metadata is null || ViewMode is null && _gamePreview) return;
        if (input is InputEventMouseButton { Pressed: true } wheel &&
            wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (!CapturesPointer)
            {
                var localWheel = viewportCoordinates
                    ? GetGlobalTransformWithCanvas().AffineInverse() * wheel.Position : wheel.Position;
                if (ViewMode is null && _authoring.Tool == "PLACE") _placementPointer = localWheel;
                else if (UsesAuthoredProjection && _stageScale > 0 &&
                    _authored.ObserveWheel((localWheel - _stageRect.Position) / _stageScale, wheel))
                {
                    AcceptEvent();
                    return;
                }
                WheelSteps?.Invoke((wheel.ButtonIndex == MouseButton.WheelDown ? 1d : -1d) * wheel.Factor *
                    (WheelReversed ? -1d : 1d));
            }
            AcceptEvent();
            return;
        }
        Vector2? localPosition = input switch
        {
            InputEventMouseButton { ButtonIndex: MouseButton.Left } button => viewportCoordinates
                ? GetGlobalTransformWithCanvas().AffineInverse() * button.Position
                : button.Position,
            InputEventMouseMotion motion => viewportCoordinates
                ? GetGlobalTransformWithCanvas().AffineInverse() * motion.Position
                : motion.Position,
            InputEventMouseButton { ButtonIndex: MouseButton.Right } button => viewportCoordinates
                ? GetGlobalTransformWithCanvas().AffineInverse() * button.Position
                : button.Position,
            _ => null,
        };
        if (localPosition is not { } position || _stageScale <= 0) return;
        if (ViewMode is not null)
        {
            if (ViewMode == StageViewMode.Effects && input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
            {
                if (HasActiveDrag) CancelGesture();
                else ContextRequested?.Invoke(position);
                AcceptEvent();
            }
            else if (UsesAuthoredProjection && _authored.Handle(input, (position - _stageRect.Position) / _stageScale, position) && IsInsideTree())
                AcceptEvent();
            return;
        }
        if (input is InputEventMouseMotion or InputEventMouseButton { ButtonIndex: MouseButton.Left })
        {
            _placementPointer = IsPointerInside(position) ? position : null;
            if (input is InputEventMouseButton { Pressed: true }) _placementOverlay.SetFailure(null);
        }
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            if (HasActiveDrag) CancelGesture();
            else
            {
                var hitPoint = (position - _stageRect.Position) / _stageScale - new Vector2(_panOffsetX, 40 + _panOffsetY);
                if (_authoring.HitNote(hitPoint, _notes, _metadata, _currentTime, _playerSpeed) < 0)
                {
                    CancelGesture();
                    ContextRequested?.Invoke(position);
                }
            }
            AcceptEvent();
            return;
        }
        if (_marquee.Active && (input is InputEventMouseMotion ||
            input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }))
        {
            UpdateMarquee(position);
            if (input is InputEventMouseButton)
            {
                if (_marqueeTimeValid)
                {
                    var selected = _marquee.Finish();
                    SetSelection(selected);
                    NotesBoxSelected?.Invoke(selected);
                }
                else _marquee.Cancel();
            }
            _selectionOverlay.QueueRedraw();
            AcceptEvent();
            return;
        }
        var designPoint = (position - _stageRect.Position) / (_stageRect.Size.X / 1920f);
        // PAN uses an unshifted drag reference so changing the offset does not feed back into
        // the next delta; selection and resizing after a pan use the shifted chart coordinates.
        designPoint -= new Vector2(_authoring.Tool == "PAN" ? 0f : _panOffsetX,
            40f + (_authoring.Tool == "PAN" ? 0f : _panOffsetY));
        if (_authoring.Tool == "SELECT" && input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click &&
            _authoring.HitNote(designPoint, _notes, _metadata, _currentTime, _playerSpeed) < 0)
        {
            BeginMarquee(position, click.ShiftPressed || Input.IsKeyPressed(Key.Shift));
            AcceptEvent();
            return;
        }
        var pathBody = _authoring.Tool == "PATH" && IsPointerInside(position) &&
            input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true }
            ? (_playbackVisible ? _autoPreview.PickPathBody(designPoint) : _staticDisplay.PickPathBody(designPoint)) : null;
        if (_authoring.HandleInput(input, designPoint, _notes, _metadata, _currentTime,
                _playerSpeed, _selection, pathBody))
        {
            RefreshPlacementPreview(resolvePointer: false);
            _selectionOverlay.QueueRedraw();
            AcceptEvent();
            return;
        }
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            return;
        var best = _authoring.HitNote(designPoint, _notes, _metadata, _currentTime, _playerSpeed);
        if (best >= 0) NotePicked?.Invoke(best, Input.IsKeyPressed(Key.Shift));
        AcceptEvent();
    }
}
