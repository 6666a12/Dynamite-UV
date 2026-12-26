using Godot;
using DynamiteUniverse.Editor;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Ui;

namespace StoryboardIde.Stage;

internal sealed record Playback(int SceneId, string Mode, double Time, bool Playing, int Epoch, int Dim, int Speed, bool Mirror, bool Hud,
    bool Notes = true, bool Lines = true, bool Effects = true, bool Background = true,
    int[]? Excluded = null, string? Video = null, int VideoFrame = -1);

// Disposable Auto state. The IDE owns the media clock, recording, project and published versions.
internal sealed class GamePreview : IDisposable
{
    private static readonly StoryboardHudTarget[] Targets = Enum.GetValues<StoryboardHudTarget>();
    private readonly Node2D _root = new();
    private readonly GameplayStageRenderer _stage = new() { Position = new(0, 40) };
    private readonly Node2D _hudRoot = new() { ZIndex = 20 };
    private readonly ColorRect _dim = new()
    {
        Size = new(1920, 1080),
        ZIndex = GameplayStageRenderer.BackgroundDimZIndex,
        MouseFilter = Control.MouseFilterEnum.Ignore
    };
    private readonly V2RuntimeAdapterResult _chart;
    private readonly EditorAutoPreview _auto;
    private readonly GameplayHud _hud;
    private readonly JudgePlan.Plan _plan;
    private readonly JudgmentLineTimeline _lines;
    private readonly double _end, _displayEnd;
    private readonly Performance? _performance;
    private readonly Action<bool>? _show;
    private readonly JudgePreset _preset;
    private JudgeEngine _score;
    private int _cursor;
    private Playback? _previous;
    public int SceneId { get; }
    public bool Mirror { get; }
    public void Hide()
    {
        _root.Visible = false;
        _auto.SetPaused(true);
        _hudRoot.ProcessMode = Node.ProcessModeEnum.Disabled;
    }
    private readonly VideoLayer? _video;
    public string? VideoError => _video?.Error;
    public Dictionary<int, byte[]>? PickMasks()
    {
        if (_performance?.Canvas is not { } canvas || !canvas.IsVisibleInTree()) return null;
        Dictionary<int, byte[]>? masks = null;
        for (int i = 0; i < canvas.ActiveDrawItems; i++)
        {
            if (canvas.WorldTexture(i) is not { } texture) continue;
            using var image = texture.GetImage();
            image.Convert(Image.Format.Rgba8);
            var pixels = image.GetData();
            // One bit per rendered texel, packed into a binary mask.
            var data = new byte[8 + (pixels.Length / 4 + 7) / 8];
            BitConverter.TryWriteBytes(data.AsSpan(), image.GetWidth());
            BitConverter.TryWriteBytes(data.AsSpan(4), image.GetHeight());
            for (int p = 0; p < pixels.Length / 4; p++)
                if (pixels[4*p+3] > 0) data[8+p/8] |= (byte)(1 << (p % 8));
            (masks ??= [])[i] = data;
        }
        return masks;
    }
    public int VideoFrame => _video?.Shown ?? -1;
    public bool PollVideo() => _video?.Poll() ?? true;
    public int ActiveCount => NoteCount + (VideoFrame >= 0 ? 1 : 0) +
        (_performance?.Canvas.IsVisibleInTree() == true ? _performance.Canvas.ActiveDrawItems : 0);
    public int NoteCount => _previous?.Notes == false ? 0 : _auto.ActiveViews.Count(v => v.Visible && _stage.NoteLayer.Visible);
    public int Combo => _score.Combo;

    public GamePreview(Node owner, Snapshot input, bool mirror)
    {
        try
        {
            SceneId = input.SceneId;
            Mirror = mirror;
            var meta = input.Chart;
            var chart = V2JsonDecoder.DecodeChart(meta.Data);
            if (chart.ChartId != meta.Id) throw new InvalidDataException("Chart mismatch");
            var difficulty = Enum.Parse<V2Difficulty>(meta.Difficulty);
            _preset = difficulty switch { V2Difficulty.Casual => JudgePreset.Casual, V2Difficulty.Normal => JudgePreset.Normal, _ => JudgePreset.Hard };
            _chart = V2RuntimeAdapter.Adapt(chart, meta.Title, difficulty == V2Difficulty.Custom ? 0 : 1 + (int)difficulty);
            _plan = JudgePlan.Build(_chart.RuntimeChart, JudgeSettings.ForPreset(_preset));
            _lines = JudgmentLineTimeline.FromPlan(_plan);
            _score = new(_preset, _plan.HeadlineUnitCount);
            _displayEnd = input.DisplayEnd;
            _end = GameplayProgressState.EndSeconds(_plan.EndTime, input.Duration, 0, true, _displayEnd);
            owner.AddChild(_root);
            _root.AddChild(_stage);
            _root.AddChild(_dim);
            _root.AddChild(_hudRoot);
            _stage.MirrorEnabled = mirror;
            _stage.BuildCommunityStageChrome(40, gameplayHud: true);
            _auto = new(_stage.NoteLayer, mirror);
            _hud = new(_hudRoot, () => { }, 40, 8, () => UiMotionMode.Full, () => _previous?.Playing != true, () => false);
            _hud.RefreshTitleTag(new(meta.Title, (meta.DifficultyKey ?? meta.Difficulty).ToLowerInvariant(),
                meta.DifficultyKey ?? meta.Difficulty, meta.Level), true);
            if (input.Source != null)
            {
                _performance = new(input, _chart.Metadata.BpmTimeline);
                var content = new Node2D();
                if (input.Videos is { Count: > 0 })
                {
                    _video = new(input.Videos);
                    content.AddChild(_video.View);
                }
                content.AddChild(_performance.Canvas);
                _show = _stage.AttachStoryboard(content, 40, _performance.Replacement);
            }
        }
        catch { Dispose(); throw; }
    }

    public void Draw(Playback p)
    {
        if (p.SceneId != SceneId || p.Mirror != Mirror || p.Mode is not ("game" or "show" or "chart") ||
            !double.IsFinite(p.Time) || p.Time < 0 || p.Dim is < 0 or > 100 || !GameplayFallSpeed.IsValid(p.Speed))
            throw new InvalidDataException("Invalid playback state");
        bool showChart = p.Mode != "show", showPerformance = p.Mode != "chart" && p.Time < _displayEnd;
        _show?.Invoke(showPerformance);
        if (showPerformance) _performance?.Canvas.Sample(p.Time, p.Excluded);
        _video?.Request(showPerformance && p.Background ? p.Video : null, p.VideoFrame);
        _stage.GetNode<Node2D>("CommunityStageBackdrop").Visible =
            p.Background && (!showPerformance || _performance?.Replacement == null);
        if (_performance?.Replacement != null)
            _stage.GetNode<ColorRect>("StoryboardLayer/StoryboardBounds/OpaqueStoryboardBackdrop").Visible = p.Background;
        _dim.Color = new Color(0, 0, 0, showChart ? p.Dim / 100f : 0);
        _stage.NoteLayer.Visible = showChart;
        _stage.GetNode<Node2D>("CommunityStageChrome").Visible = showChart && p.Lines;
        _hudRoot.Visible = p.Hud && showChart;
        double delta = p.Time - (_previous?.Time ?? p.Time);
        bool seek = _previous == null || _previous.Epoch != p.Epoch || _previous.Speed != p.Speed ||
            _previous.Mode != p.Mode || delta < 0 || delta > .25 ||
            delta != 0 && (!_root.Visible || !p.Playing && !_previous.Playing);
        if (seek) _auto.Reset(_chart, p.Time, GameplayFallSpeed.Multiplier(p.Speed));
        else if (delta > 0) _auto.Advance(p.Time, delta);
        if (seek || !_root.Visible || _previous?.Playing != p.Playing)
        {
            _auto.SetPaused(!p.Playing || !showChart);
            _hudRoot.ProcessMode = p.Playing && showChart ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled;
        }
        if (_previous?.Notes != p.Notes || _previous.Effects != p.Effects || !p.Notes || !p.Effects)
            foreach (var child in _stage.NoteLayer.GetChildren())
                if (child is CanvasItem item)
                {
                    bool effect = child is GameplayHitBloom or GameplayHitParticles or GameplaySustainEffect or GameplaySustainParticles;
                    item.Modulate = (effect ? p.Effects : p.Notes) ? Colors.White : Colors.Transparent;
                }
        _root.Visible = true;
        if (delta < 0)
        {
            _score = new(_preset, _plan.HeadlineUnitCount);
            _cursor = 0;
        }
        int perfect = _score.CountPerfect;
        while (_cursor < _plan.Units.Count && _plan.Units[_cursor].Time <= p.Time)
        {
            var unit = _plan.Units[_cursor++];
            _score.Apply(unit.Category, JudgeGrade.Perfect, unit.AffectsCombo, unit.AffectsJudgeCounts);
        }
        if (!seek && _score.CountPerfect != perfect) _hud.FlashJudge("PERFECT", true);
        _previous = p;
        _hud.Update(new(_score.NormalizedScore(_plan.TheoreticalMax), 100, _score.CountPerfect, 0, 0, 0,
            _score.MaxCombo, _score.Combo, p.Time, _end, false, false, 100), seek ? 0 : delta);
        if (seek) _hud.ClearPreviewFlashes();
        foreach (var target in Targets)
        {
            var style = showPerformance && _performance != null && p.Hud ?
                _performance.Sampler.SampleHud(target, p.Time) : new StoryboardHudStyle(1, null);
            var track = target switch
            {
                StoryboardHudTarget.JudgmentLineLeft => Track.Left,
                StoryboardHudTarget.JudgmentLineCenter => Track.Center,
                StoryboardHudTarget.JudgmentLineRight => Track.Right,
                _ => (Track?)null
            };
            if (track is { } lane)
            {
                _stage.SetJudgmentLineBrightness(lane, (float)_lines.Sample(lane, p.Time, UiMotionMode.Full));
                _stage.ApplyStoryboardJudgmentLineStyle(lane, style);
            }
            else _hud.ApplyStoryboardStyle(target, style);
        }
    }

    public void Dispose()
    {
        _video?.Dispose();
        _root.Free();
        _performance?.Dispose();
    }
}
