using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor;

public partial class EditorPreviewController : Control
{
    private readonly EditorStageIpc _ipc;
    public EditorPreviewController() : this(new EditorStageIpc()) { }
    internal EditorPreviewController(EditorStageIpc ipc) => _ipc = ipc;
    private readonly EditorPreviewChartLoader _charts = new();
    private readonly HashSet<int> _selection = new();
    private EditorStagePreview _stage = null!;
    private EditorContextMenu _menu = null!;
    private string _tool = "SELECT";
    private V2NoteType _type = V2NoteType.Tap;
    private EditorTrack _track = EditorTrack.Center;
    private DynamiteUniverse.Game.HitEffectLevel _effects = DynamiteUniverse.Game.HitEffectLevel.Full;
    private AudioStreamPlayer _audio = null!;
    private V2RuntimeAdapterResult? _adapted;
    private string? _title;
    private EditorAuthoredScene? Scene => _stage.UsesAuthoredProjection ? _stage.AuthoredCanvas.Scene : null;
    private readonly EditorPreviewRecording<AudioStream> _recording = new(EditorAudioLoader.Load);
    private EditorPreviewTransport _transport = null!;
    private bool _playing => _transport.Playing;
    private bool _panAudioSuspended => _transport.PanSuspended;
    private double _playbackRate => _transport.Rate;
    private double? AudioDuration => _audio.Stream?.GetLength();
    private double _second;
    private double _bar;
    private double _playerSpeed = 1.0;
    private long _clockRequest;
    private long _rateRequest;
    private EditorSelectionClock _selectionClock;
    private (long Request, double Bar)? _positionSeek;
    private bool _panClockMoved;
    private EditorPanClock? _panClock;
    private (double OriginBar, double Travel)? _authoredPan;
    private bool LegacyVerification => _ipc.InProcessOutput is not null && _stage.ViewMode is null;
    private long _revision = -1;

    public override void _EnterTree()
    {
        if (DisplayServer.GetName() != "headless") GetWindow().Visible = false;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _stage = new EditorStagePreview { Name = "StagePreview" };
        if (_ipc.InProcessOutput is null) _stage.SetStageView(StageViewMode.Center);
        AddChild(_stage);
        _stage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _stage.PauseRequested += () => SetPlaying(false);
        _stage.TransportRequested += () => SetPlaying(!_playing);
        _stage.NotePicked += OnNotePicked;
        _stage.NotesBoxSelected += ids =>
        {
            if (_adapted is not null) PublishSelection(StageSelection.Box(_adapted, _selection, ids, Scene));
        };
        _stage.NotePressed += OnNotePressed;
        _stage.PathNotePicked += OnPathNotePicked;
        _stage.PlaceRequested += _ipc.SendPlacement;
        _stage.PathAddRequested += _ipc.SendPathAdd;
        _stage.PathMoveRequested += _ipc.SendPathMove;
        _stage.NoteMoveRequested += _ipc.SendNoteMove;
        _stage.NoteResizeRequested += _ipc.SendNoteResize;
        _stage.PanStarted += OnPanStarted;
        _stage.PanTimeDelta += OnPanTimeDelta;
        _stage.PanCanceled += OnPanCanceled;
        _stage.PanEnded += OnPanEnded;
        _stage.WheelSteps += ScrubWheel;
        _audio = new AudioStreamPlayer { Name = "PreviewAudio" };
        AddChild(_audio);
        _transport = new(_audio.Stop, paused => _audio.StreamPaused = paused,
            second => _audio.Play((float)second), rate => _audio.PitchScale = (float)rate);
        _menu = new EditorContextMenu();
        AddChild(_menu);
        _stage.ContextRequested += async point =>
        {
            var request = _ipc.ViewRequest;
            _menu.OpenAt(point, _stage.Size);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_ipc.ViewRequest != request || !_menu.IsOpen) return;
            var first = _menu.FirstButtonPoint / _stage.Size;
            SendInput(FormattableString.Invariant($"context button={first.X},{first.Y}"));
        };
        _menu.Requested += ContextAction;
        Resized += () => _menu.Close();
        if (DisplayServer.GetName() != "headless")
        {
            GetWindow().Position = Vector2I.Zero;
            GetWindow().Visible = false;
        }
        _ipc.Start();
        _ipc.SendReady(NativeWindowHandle(), GetWindow().Size);
        SendTick();
    }

    private (long View, long Revision, double? Bar) _lastGuide;

    public override void _Process(double delta)
    {
        _ipc.Drain(HandleCommand);
        if (_ipc.Ended) GetTree().Quit();
        var guide = _stage.UsesAuthoredProjection && !_menu.IsOpen && !_workbenchBlocked
            ? _stage.AuthoredCanvas.GuideBar : null;
        if (_lastGuide != (_ipc.ViewRequest, _revision, guide))
        {
            if (guide.HasValue || _lastGuide.Bar.HasValue) _ipc.SendGuide(guide);
            _lastGuide = (_ipc.ViewRequest, _revision, guide);
        }
        if (_playing && !_panAudioSuspended && _adapted is not null)
        {
            var duration = AudioDuration;
            _second = _transport.Advance(_second, delta, duration);
            _bar = _adapted.Metadata.BpmTimeline.RuntimeBarAt(_second);
            _stage.AdvancePlayback(_second, delta);
            if (duration is { } end && _second >= end)
            {
                _second = end;
                SetPlaying(false); // Final position and pause are one boundary sample.
                return;
            }
        }
        if ((_playing && !_panAudioSuspended) || _panClockMoved)
        {
            _panClockMoved = false;
            _stage.ReadClock(_second, _bar, _playerSpeed, _playbackRate);
            _ipc.SendTick(_second, _bar, _playing, _playerSpeed, _playbackRate, _revision, _clockRequest, _rateRequest, frame: true);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) GetTree().Quit();
        if (what == NotificationWMWindowFocusOut && _stage is not null)
        {
            _menu?.Close();
            _stage.LoseNativePointer();
        }
    }

    private bool _workbenchBlocked;

    public override void _Input(InputEvent input)
    {
        if (_workbenchBlocked || !LegacyVerification && _ipc.ViewRequest == 0)
        { GetViewport().SetInputAsHandled(); return; }
        // Godot's --wid WM_MOUSEACTIVATE handler already sets keyboard focus to the child.
        // Window.GrabFocus would call SetForegroundWindow(child), divorcing activation from
        // the Avalonia top-level and breaking subsequent taskbar restore/Z-order.
        if (_menu.IsOpen)
        {
            // Use this event's position, not the later polled cursor (especially at a clamped edge).
            var point = input is InputEventMouse mouse ? _menu.GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position : Vector2.Zero;
            if (_menu.FilterInput(input, point)) GetViewport().SetInputAsHandled();
            return; // Opening, hover, and keyboard navigation never reach chart authoring.
        }
        if (input is InputEventKey { Pressed: true, Keycode: Key.Tab } tab &&
            _stage.CyclePlacementCandidate(tab.ShiftPressed ? -1 : 1))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape } && _stage.HasActiveDrag)
        {
            _stage.CancelGesture();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_stage.CapturesPointer && (input is InputEventMouseMotion or
            InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }))
            _stage.HandlePointerInput(input, viewportCoordinates: true);
        if (input is InputEventKey key && (key.Keycode is Key.O or Key.P || (key.Pressed && !key.Echo)))
        {
            // Letter nudges need key-up and OS repeat; a held Ctrl+O must never reopen the picker.
            if (key.Echo && (key.CtrlPressed || key.AltPressed || key.MetaPressed)) return;
            if (!AllowsNativeKey(_stage.ViewMode, key)) return;
            _ipc.SendKey(key.Keycode, key.CtrlPressed, key.ShiftPressed, key.AltPressed, key.Pressed, key.Echo);
        }
    }

    public override void _ExitTree() => _ipc.Dispose();

    internal static bool AllowsNativeKey(StageViewMode? mode, InputEventKey key)
    {
        if (mode is not (StageViewMode.Unfolded or StageViewMode.Effects)) return true;
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed) return false;
        return key.Keycode is Key.Space or Key.R or Key.A or Key.D or Key.Q or Key.E or Key.W or Key.S ||
            mode == StageViewMode.Unfolded && key.Keycode is Key.Up or Key.Left or Key.Down or Key.Right or Key.F1;
    }

    private void InstallStageView(System.Text.Json.JsonElement root)
    {
        var request = root.GetProperty("viewRequest").GetInt64();
        if (request <= 0) throw new ArgumentException("Expected a positive stage view request ID.");
        if (request < _ipc.ViewRequest) return;
        var text = root.GetProperty("mode").GetString();
        if (!Enum.TryParse<StageViewMode>(text, out var mode) || !Enum.IsDefined(mode) || mode.ToString() != text)
            throw new ArgumentException("Unknown stage view mode.");
        if (request == _ipc.ViewRequest && _stage.ViewMode != mode)
            throw new ArgumentException("A stage view request ID cannot select two modes.");
        if (request > _ipc.ViewRequest)
        {
            if (mode == StageViewMode.Effects && Scene is { Modified: true } scene && _adapted is not null)
            {
                var sources = SelectedSources();
                var full = V2RuntimeAdapter.Adapt(scene.Snapshot(), _title, requireMainJudgement: false);
                _stage.MaterializeEffects(full, _second);
                _adapted = full;
                BindSelection(sources, full.RuntimeIdsBySourceId);
            }
            if (!root.TryGetProperty("fromMenu", out var fromMenu) || !fromMenu.GetBoolean()) _menu.Close();
            if (_stage.ViewMode == mode) _stage.LoseNativePointer();
            else _stage.SetStageView(mode);
            _ipc.ViewRequest = request;
            SyncContext();
        }
        _ipc.SendStageViewReady(mode);
    }

    private void SyncContext() => _menu.Sync(_tool, _type, _stage.ViewMode ?? StageViewMode.Center, _effects.ToString());

    internal void HandleCommand(string command, System.Text.Json.JsonElement root)
    {
        switch (command)
        {
            case "workbenchModal":
                _workbenchBlocked = root.GetProperty("blocked").GetBoolean();
                _ipc.WorkbenchEpoch = root.GetProperty("epoch").GetInt64();
                if (_workbenchBlocked)
                {
                    _menu.Close();
                    _stage.CancelGesture();
                    // Owned read-only cover tools block authoring, not the running preview clock.
                    if (!root.TryGetProperty("pausePlayback", out var pausePlayback) || pausePlayback.GetBoolean()) SetPlaying(false);
                }
                break;
            case "stageView": InstallStageView(root); break;
            case "authoringScale":
                var scale = root.GetProperty("scale").GetDouble();
                if (!double.IsFinite(scale) || scale is < .25 or > 4) throw new ArgumentException("Invalid authored bar height.");
                _stage.AuthoredCanvas.SetVisibleBars(EditorAuthoredProjection.DefaultVisibleBars / scale);
                break;
            case "load": Load(root, false); break;
            case "update": Load(root, true); break;
            case "patch":
                var revision = root.GetProperty("revision").GetInt64();
                if (revision <= _revision) break;
                if (_adapted is null || root.GetProperty("baseRevision").GetInt64() != _revision ||
                    _ipc.DocumentTarget is not { } installed ||
                    !System.Text.Json.JsonElement.DeepEquals(installed, root.GetProperty("target")))
                {
                    _ipc.RequestSnapshot(revision);
                    break;
                }
                Load(root, true, patch: true);
                break;
            case "play": AcceptClockRequest(root); SetPlaying(root.GetProperty("playing").GetBoolean()); break;
            case "seek":
                AcceptClockRequest(root);
                var seekBar = root.GetProperty("bar").GetDouble();
                Seek(seekBar, positionSeek: _clockRequest,
                    exact: root.TryGetProperty("anchor", out var exactAnchor) && exactAnchor.ValueKind == System.Text.Json.JsonValueKind.String &&
                        ExactBarTimeText.TryParse(exactAnchor.GetString(), out var anchor) && anchor.ToDouble() == seekBar ? anchor : null);
                break;
            case "timelineWheel":
                if (!_workbenchBlocked && !_menu.IsOpen && root.GetProperty("revision").GetInt64() == _revision)
                    ScrubWheel(root.GetProperty("steps").GetDouble() * (_stage.WheelReversed ? -1 : 1));
                break;
            case "setSelection":
                if (_adapted is not null && root.GetProperty("revision").GetInt64() == _revision)
                    ApplySelection(root, SelectedSources(), incremental: true); // Highlight only; no reload, echo or seek.
                break;
            case "playerSpeed":
                SetPlayerSpeed(root.GetProperty("multiplier").GetDouble(), ReadRateRequest(root)); break;
            case "playbackRate":
                SetPlaybackRate(root.GetProperty("multiplier").GetDouble(), ReadRateRequest(root)); break;
            case "objectSnap": _stage.SetObjectSnap(root.GetProperty("enabled").GetBoolean()); break;
            case "barGuides":
                _stage.SetBarGuides(root.GetProperty("left").GetInt32(), root.GetProperty("center").GetInt32(), root.GetProperty("right").GetInt32());
                break;
            case "wheelDirection": _stage.WheelReversed = root.GetProperty("reversed").GetBoolean(); break;
            case "previewPreferences":
                var volume = root.GetProperty("volume").GetDouble();
                var effects = root.GetProperty("effects").GetString();
                if (!double.IsFinite(volume) || volume < 0 || volume > 100 ||
                    !Enum.TryParse<DynamiteUniverse.Game.HitEffectLevel>(effects, out var effectLevel) || !Enum.IsDefined(effectLevel))
                    throw new ArgumentException("Invalid preview preferences.");
                _audio.VolumeLinear = (float)(volume / 100);
                _effects = effectLevel;
                _stage.SetEffectLevel(effectLevel);
                _stage.SuspendPlayback(_panAudioSuspended);
                _menu.SetVolume(volume);
                SyncContext();
                break;
            case "contextText":
                var labels = root.GetProperty("labels").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? p.Name);
                _menu.SetText(labels);
                _stage.SetPlacementText(labels);
                break;
            case "geometryResult":
                if (_ipc.DocumentTarget is not null && root.GetProperty("loadRevision").GetInt64() == _ipc.LoadRevision)
                    _stage.CompleteGeometry(root.GetProperty("editRequest").GetInt64(), root.GetProperty("reason").GetString());
                break;
            case "placementRejected":
                if (_ipc.DocumentTarget is not null && root.GetProperty("loadRevision").GetInt64() == _ipc.LoadRevision)
                    _stage.RejectPlacement(root.GetProperty("requestId").GetInt64(), root.GetProperty("reason").GetString() ?? "Rejected");
                break;
            case "authoring":
                _tool = root.GetProperty("tool").GetString()!;
                _type = Enum.Parse<V2NoteType>(root.GetProperty("type").GetString()!);
                _track = Enum.Parse<EditorTrack>(root.GetProperty("track").GetString()!);
                SyncContext();
                _stage.SetAuthoring(_tool, _type, _track,
                    root.GetProperty("width").GetDouble(), root.GetProperty("grid").GetInt32(),
                    !root.TryGetProperty("positionSnap", out var positionSnap) || positionSnap.GetBoolean());
                break;
            case "gamePreview" when LegacyVerification:
                _menu.Close(); _stage.SetGamePreview(root.GetProperty("enabled").GetBoolean()); break;
            case "audioSnapshot":
                _ipc.SendAudioSnapshot(root.GetProperty("requestId").GetInt64(), _second,
                    _audio.GetPlaybackPosition(), _audio.Playing, _audio.StreamPaused,
                    _panAudioSuspended, _recording.Decodes, _transport.Starts, _recording.Sha256);
                break;
            case "capture": Capture(root.GetProperty("path").GetString()!); break;
            case "quit": GetTree().Quit(); break;
            default: _ipc.SendError($"unknown command {command}"); break;
        }
    }

    private void ContextAction(string kind, string value)
    {
        if (kind == "volume") _audio.VolumeLinear = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture) / 100f;
        else if (kind == "effects" && Enum.TryParse<DynamiteUniverse.Game.HitEffectLevel>(value, out var level))
        {
            _effects = level;
            _stage.SetEffectLevel(level);
            _stage.SuspendPlayback(_panAudioSuspended);
            SyncContext();
        }
        _ipc.SendContextAction(kind, value);
    }

    private void Load(System.Text.Json.JsonElement root, bool incremental, bool patch = false)
    {
        var revision = root.GetProperty("revision").GetInt64();
        if (revision <= _revision) return;
        if (!incremental)
        {
            // Revoke the old display/transport even if the incoming chart or recording fails.
            _ipc.DocumentTarget = null;
            _menu.Close();
            _positionSeek = null;
            _stage.SetPlacementAnchor(null);
            SetPlaying(false);
            _stage.ClearNativeChartGestures();
            _adapted = null;
            _second = 0;
        }
        var previous = incremental && _adapted is not null ? SelectedSources() : null;
        var json = root.GetProperty("chart").GetString()!;
        var title = root.GetProperty("title").GetString();
        var curveOwner = root.TryGetProperty("curveOwner", out var owner) ? owner.GetString() : null;
        var removed = patch ? root.GetProperty("removed").EnumerateArray().Select(id => id.GetString()!).ToArray() : null;
        var scene = Scene;
        // The installed runtime still owns the unchanged clock. Only authored projections
        // may defer rebuilding its judgement, motion, accents and Auto data.
        var local = patch && scene is not null && curveOwner == root.GetProperty("target").GetProperty("chartKey").GetString()
            && scene.TryPatch(new(V2JsonDecoder.DecodeChart(json, "editor-preview", requireMainJudgement: false), removed!));
        var adapted = local ? _adapted! : _charts.Load(json, title, curveOwner,
            patch ? scene is { Modified: true } ? scene.Snapshot() : _adapted!.Metadata.SourceChart : null, removed);
        var chart = adapted.Metadata.SourceChart;
        // Standalone native playback probes need no Shell target and cannot author into a bound
        // workbench. A bound update must follow a successfully installed full load, even on A/B/A.
        System.Text.Json.JsonElement? target = root.TryGetProperty("target", out var requested) ? requested : null;
        if (target is { } t && (t.GetProperty("chartId").GetString() != chart.ChartId ||
            t.GetProperty("chartKey").GetString() != owner.GetString() ||
            !incremental && t.GetProperty("loadRevision").GetInt64() != revision))
            throw new InvalidDataException("Chart and stage target do not match.");
        if (incremental && ((_ipc.DocumentTarget is null) != (target is null) ||
            target is { } update && !System.Text.Json.JsonElement.DeepEquals(update, _ipc.DocumentTarget!.Value)))
            throw new InvalidDataException("Stage update has no matching full load.");
        var audioPath = root.TryGetProperty("audioPath", out var audioElement) &&
            audioElement.ValueKind == System.Text.Json.JsonValueKind.String ? audioElement.GetString() : null;
        var expectedHash = root.TryGetProperty("audioSha256", out var hash) ? hash.GetString() : null;
        var media = _recording.RefreshForEditing(audioPath, expectedHash, fullLoad: !incremental);
        if (media.StreamChanged)
        {
            _audio.Stop();
            _audio.Stream = _recording.Stream; // null also clears the previous recording's duration.
            if (incremental) _transport.Seek(_second, AudioDuration);
        }
        _adapted = adapted;
        _title = title;
        _bar = adapted.Metadata.BpmTimeline.RuntimeBarAt(_second);
        _stage.SetHudChart(adapted, title ?? "",
            root.TryGetProperty("difficulty", out var difficulty) ? difficulty.GetString() ?? "" : "",
            root.TryGetProperty("level", out var level) && level.ValueKind == System.Text.Json.JsonValueKind.Number ? level.GetInt32() : null,
            _audio.Stream?.GetLength() ?? 0);
        var appliedPlacementThrough = root.TryGetProperty("appliedPlacementThrough", out var applied) ? applied.GetInt64() : 0;
        if (local)
        {
            _stage.AuthoredCanvas.Install(scene!, true, appliedPlacementThrough);
            _stage.SetCurrentClock(_second, _bar);
        }
        else _stage.SetChart(adapted, incremental, _second, appliedPlacementThrough);
        _stage.SetPlayerSpeed(_playerSpeed);
        _stage.SuspendPlayback(_panAudioSuspended);
        ApplySelection(root, previous, incremental);
        if (!incremental && root.TryGetProperty("bar", out var bar)) Seek(bar.GetDouble());
        _ipc.DocumentTarget = target?.Clone();
        _ipc.BaseRevision = _revision = revision;
        if (!incremental) _ipc.LoadRevision = revision;
        _ipc.SendTimelineDuration(revision, _audio.Stream?.GetLength() ?? 0);
        // stderr is surfaced by the Shell without invalidating this successfully installed chart.
        // Do not turn an audio-only diagnostic into a protocol error (which would force a full load).
        if (media.Warning is { } warning) Console.Error.WriteLine(warning);
        var count = local ? scene!.RuntimeCount : adapted.SourceIdsByRuntimeId.Count;
        SendInput($"{(incremental ? "updated" : "loaded")} chart={chart.ChartId} notes={count} audio={_audio.Stream is not null} revision={revision} playing={_playing} selection={_selection.Count}{AudioTelemetry()}");
        SendTick();
    }

    private string?[] SelectedSources() => Scene is { } scene ? _selection.Select(scene.Source).ToArray()
        : _selection.Select(id => _adapted!.SourceIdsByRuntimeId.GetValueOrDefault(id)).ToArray();

    private void ApplySelection(System.Text.Json.JsonElement root, string?[]? previous, bool incremental)
    {
        var hasClock = root.TryGetProperty("shellSelection", out var shell) && root.TryGetProperty("stageSelection", out _);
        var incoming = hasClock ? new EditorSelectionClock(shell.GetInt64(), root.GetProperty("stageSelection").GetInt64()) : default;
        var preserve = incremental && previous is not null && hasClock && !_selectionClock.AcceptShell(incoming);
        string?[] sources = preserve ? previous!
            : root.TryGetProperty("selection", out var selection) && selection.ValueKind == System.Text.Json.JsonValueKind.Array
                ? selection.EnumerateArray().Select(item => item.GetString()).ToArray() : [];
        if (!incremental) _selectionClock = incoming;
        else if (!preserve) _selectionClock = _selectionClock.Acknowledge(incoming);
        BindSelection(sources, Scene?.Ids ?? _adapted!.RuntimeIdsBySourceId);
    }

    private void BindSelection(string?[] sources, IReadOnlyDictionary<string, int> ids)
    {
        _selection.Clear();
        foreach (var source in sources)
            if (source is not null && ids.TryGetValue(source, out var runtime)) _selection.Add(runtime);
        _stage.SetSelection(_selection);
    }

    private void SetPlaying(bool playing)
    {
        var playable = _adapted is not null && (AudioDuration is not { } duration || _second < duration);
        _transport.SetPlaying(playing && playable, _second, AudioDuration);
        if (_playing) { _positionSeek = null; _stage.SetPlacementAnchor(null); }
        _stage.SetPlaying(_playing);
        _stage.SuspendPlayback(_panAudioSuspended);
        SendTick();
    }

    private void Seek(double bar, bool scrub = false, long? positionSeek = null, ExactBarTime? exact = null)
    {
        if (_adapted is null) return;
        var previousSecond = _second;
        _bar = Math.Max(0, bar);
        _positionSeek = !_playing && positionSeek is { } id && id > 0 ? (id, _bar) : null;
        _second = _adapted.Metadata.BpmTimeline.RuntimeSecondsAt(_bar);
        // Paused explicit locate can reach authored data beyond the recording without starting sound.
        // Keep ordinary in-recording wheel navigation bounded as before.
        if (AudioDuration is { } duration && (_playing || scrub && previousSecond <= duration))
            _second = Math.Min(_second, duration);
        _bar = _adapted.Metadata.BpmTimeline.RuntimeBarAt(_second);
        _panClock?.Rebase(_second, BrowseSpeed());
        if (_authoredPan is not null) _authoredPan = (_bar, 0);
        if (_playing) _transport.Seek(_second, AudioDuration); // Paused authoring does not touch the audio player.
        _stage.SetPlacementAnchor(_playing || scrub ? null : exact);
        if (scrub) _stage.ScrubTo(_second);
        else _stage.SetCurrentClock(_second, _bar);
        _stage.SuspendPlayback(_panAudioSuspended);
        SendTick();
    }

    private void ScrubWheel(double steps)
    {
        if (_adapted is null || _stage.CapturesPointer || !double.IsFinite(steps) || steps == 0) return;
        if (_stage.UsesAuthoredProjection)
        {
            Seek(_bar + steps * 100d / _stage.AuthoredCanvas.PixelsPerBar, scrub: true);
            return;
        }
        var speed = BrowseSpeed();
        if (speed > 0) Seek(_adapted.Metadata.BpmTimeline.RuntimeBarAt(_second + steps * 100d / speed), scrub: true);
    }

    private double BrowseSpeed() => _adapted is { } chart ? VisualScrollMath.SpeedPixelsPerSecond(
        GameplayStageGeometry.BaseFallSpeedPx, chart.Metadata.SourceChart.FormatVersion == V2Format.MotionVersion
            ? 1d : chart.Metadata.ScrollMap.RuntimeSpeedAt(_bar), _playerSpeed) : 0;

    private static long ReadRateRequest(System.Text.Json.JsonElement data) =>
        data.TryGetProperty("rateRequest", out var request) ? request.GetInt64() : 0;

    private void SetPlayerSpeed(double multiplier, long request)
    {
        _playerSpeed = Math.Clamp(multiplier, .1, 2.0);
        _stage.SetPlayerSpeed(_playerSpeed);
        _rateRequest = Math.Max(_rateRequest, request);
        SendInput($"playerSpeed={_playerSpeed:0.0}{AudioTelemetry()}");
        SendTick();
    }

    private void SetPlaybackRate(double multiplier, long request)
    {
        _transport.SetRate(multiplier);
        _rateRequest = Math.Max(_rateRequest, request);
        SendInput($"playbackRate={_playbackRate:0.0}{AudioTelemetry()}");
        SendTick();
    }

    private void OnNotePicked(int id, bool additive) => SelectNote(id, additive, false);
    private void OnNotePressed(int id, bool additive) => SelectNote(id, additive, false);
    private void OnPathNotePicked(int id) => SelectNote(id, false, true);

    // PAN seeks the preview clock only; it never touches the document. Grab-the-world
    // metaphor: dragging down pulls later content into view. While playing, audio is paused
    // for the duration of the drag and restarts at the panned position on release.
    private void OnPanStarted()
    {
        _panClock = new EditorPanClock(_second, BrowseSpeed());
        if (_stage.UsesAuthoredProjection) _authoredPan = (_bar, 0);
        _transport.BeginPan();
        _stage.SuspendPlayback(true);
    }

    private void OnPanTimeDelta(double designDy)
    {
        if (_panClock is not { } clock) return;
        if (_authoredPan is { } pan && _adapted is { } adapted)
        {
            pan.Travel += designDy;
            _authoredPan = pan;
            var time = adapted.Metadata.BpmTimeline.RuntimeSecondsAt(pan.OriginBar + pan.Travel / _stage.AuthoredCanvas.PixelsPerBar);
            SetPanPosition(Math.Clamp(time, Math.Min(0, clock.Origin), Math.Max(AudioDuration ?? double.PositiveInfinity, clock.Origin)));
        }
        else SetPanPosition(clock.Move(designDy, AudioDuration));
    }

    private void OnPanCanceled()
    {
        if (_panClock is { } clock) SetPanPosition(clock.Origin);
    }

    private void SetPanPosition(double second)
    {
        if (_adapted is null || Math.Abs(second - _second) < 1e-9) return;
        _positionSeek = null;
        _stage.SetPlacementAnchor(null);
        _second = second;
        _bar = _adapted.Metadata.BpmTimeline.RuntimeBarAt(second);
        _stage.SetCurrentClock(second, _bar);
        _stage.SuspendPlayback(_panAudioSuspended);
        _panClockMoved = true;
    }

    private void OnPanEnded()
    {
        var samePosition = _panClock is { } clock && Math.Abs(clock.Origin - _second) < 1e-9;
        _panClock = null;
        _authoredPan = null;
        if (!_panAudioSuspended) return;
        _transport.EndPan(_second, AudioDuration, samePosition);
        _stage.SuspendPlayback(false);
    }

    // Observed audio telemetry for shell verification: GetStreamPlayback reports the real
    // player position and the counters expose loads/restarts, so a test can tell continuous
    // playback apart from the stage clock advancing on frame delta alone.
    private string AudioTelemetry()
    {
        var second = !_audio.Playing ? -1d :
            _audio.GetStreamPlayback()?.GetPlaybackPosition() ?? -1d;
        return $" audioSecond={second.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}" +
               $" audioRestarts={_transport.Starts} audioLoads={_recording.Decodes}";
    }

    private void SelectNote(int id, bool additive, bool path)
    {
        if (_adapted is not null) PublishSelection(StageSelection.Pick(_adapted, _selection, id, additive, path, Scene));
    }

    private void PublishSelection(StageSelection choice)
    {
        _stage.SetSelection(_selection);
        _selectionClock = _selectionClock.StageChanged();
        _ipc.SendSelection(choice.Sources, choice.Primary, choice.Parent, choice.Parents, _selectionClock, choice.Node);
    }

    private void SendInput(string detail) => _ipc.SendInput(detail);

    private void AcceptClockRequest(System.Text.Json.JsonElement command)
    {
        if (command.TryGetProperty("clockRequest", out var request))
            _clockRequest = Math.Max(_clockRequest, request.GetInt64());
    }

    private void SendTick()
    {
        _panClockMoved = false;
        if (_adapted is { } adapted)
        {
            var timeline = adapted.Metadata.BpmTimeline;
            if (_positionSeek is { } seek && timeline.RuntimeSecondsAt(seek.Bar) != _second)
            {
                _positionSeek = null;
                _stage.SetPlacementAnchor(null);
            }
            _bar = timeline.RuntimeBarAt(_second);
        }
        _stage.ReadClock(_second, _bar, _playerSpeed, _playbackRate);
        _ipc.SendTick(_second, _bar, _playing, _playerSpeed, _playbackRate, _revision, _clockRequest,
            _rateRequest, frame: false, positionSeek: _positionSeek?.Request);
    }

    private async void Capture(string path)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var error = image.SavePng(path);
        if (error != Error.Ok) _ipc.SendError($"capture failed: {error}");
    }

    private static long NativeWindowHandle() => DisplayServer.GetName() == "headless" ? 0L :
        Convert.ToInt64(DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle));
}
