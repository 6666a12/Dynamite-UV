using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Game;

/// <summary>Visual-only stage used by gameplay and the chart editor. It has no judgement or input state.</summary>
public partial class GameplayStageRenderer : Node2D
{
    // Leave a dedicated layer between the full background composite and the judgment lines (-3).
    public const int BackgroundDimZIndex = -4;
    private const int StoryboardZIndex = BackgroundDimZIndex - 1;
    private const int BackdropZIndex = StoryboardZIndex - 1;

    private readonly Dictionary<int, NoteView> _views = new();
    private readonly List<(Note From, Note To, Polygon2D Body, SustainOutline? Frame)> _links = new();
    private int _curvedLinkCount;
    private IReadOnlyList<Note> _notes = Array.Empty<Note>();
    private IReadOnlySet<int> _ghostNoteIds = new HashSet<int>();
    private float _remainingScale = 1f;
    private double _previewBar;
    private double _previewTime;
    private Func<Note, double, float>? _previewDistanceProvider;
    private static readonly Color IdleLineColor = new(.35f, .35f, .4f);
    private static readonly Color ActiveLineColor = new(.82f, .85f, .91f);
    private readonly ColorRect?[] _judgmentLines = new ColorRect?[3];
    private readonly StoryboardHudVisualStyle[] _judgmentLineStyles = [new(), new(), new()];
    private readonly float?[] _judgmentLineActivity = new float?[3];
    private Node2D? _chromeRoot;
    private Node2D? _backdropRoot;
    private Node2D? _noteRoot;
    public bool ShowControlNodes { get; set; } = true;
    /// <summary>Optional editor view filter; hidden tessellation points still form path links.</summary>
    public Func<Note, bool>? NoteVisibilityFilter { get; set; }
    public bool ShowLinks { get; set; } = true;
    /// <summary>Chart mirroring, injected by gameplay from GameplayMirror.Enabled; editor previews keep it false.</summary>
    public bool MirrorEnabled { get; set; }
    /// <summary>Dynamic gameplay views can live in the same visual layer as editor previews.</summary>
    public Node2D NoteLayer
    {
        get { EnsureLayers(); return _noteRoot!; }
    }

    public void SetNotes(IReadOnlyList<Note> notes, float remainingScale = 1f)
    {
        _notes = notes;
        _remainingScale = remainingScale;
        Rebuild();
        SetPreviewBar(_previewBar);
    }

    /// <summary>Marks editor-only preview notes so they use the original ghost alpha.</summary>
    public void SetGhostNoteIds(IReadOnlySet<int>? ids)
    {
        _ghostNoteIds = ids ?? new HashSet<int>();
        Rebuild();
        SetPreviewTime(_previewTime);
    }

    /// <summary>Uses the runtime visual-distance equation for previews that have an audio timeline.</summary>
    public void SetPreviewDistanceProvider(Func<Note, double, float>? provider)
    {
        _previewDistanceProvider = provider;
        UpdatePreviewPositions();
    }

    public void SetPreviewBar(double currentBar)
    {
        _previewBar = currentBar;
        UpdatePreviewPositions();
    }

    public void SetPreviewTime(double currentTime)
    {
        _previewTime = currentTime;
        UpdatePreviewPositions();
    }

    private void UpdatePreviewPositions()
    {
        foreach (var note in _notes)
            if (_views.TryGetValue(note.Id, out var view))
                view.Position = GameplayVisualMapper.PositionAt(note, Remaining(note), MirrorEnabled);
        foreach (var link in _links)
            UpdateLink(link);
    }

    public int RenderedNoteCount => _views.Count;
    public int RenderedLinkCount => _links.Count;
    public int RenderedCurvedLinkCount => _curvedLinkCount;

    public Vector2I StaticBackdropPixels => _backdropRoot?.GetChildOrNull<GameplayBackdrop>(0)?.StaticCachePixelSize ?? Vector2I.Zero;

    public void BuildCommunityStageChrome(float backdropTopPadding = 0f, bool gameplayHud = false,
        GameplayBackdropMode backdropMode = GameplayBackdropMode.Procedural)
    {
        EnsureLayers();
        foreach (var child in _chromeRoot!.GetChildren()) child.Free();
        _backdropRoot ??= CreateBackdropLayer();
        foreach (var child in _backdropRoot.GetChildren()) child.Free();
        _backdropRoot.AddChild(new GameplayBackdrop { TopPadding = backdropTopPadding, RenderMode = backdropMode });
        Array.Clear(_judgmentLineActivity);
        _judgmentLines[(int)Track.Center] = AddChromeLine(new Vector2(gameplayHud ? 0f : 60f, GameplayStageGeometry.CenterLineY - 2f), new Vector2(gameplayHud ? 1920f : 1800f, 4f), JudgmentLineColor((int)Track.Center));
        var sideTop = gameplayHud ? 72f - backdropTopPadding : 70f;
        _judgmentLines[(int)Track.Left] = AddChromeLine(new Vector2(GameplayStageGeometry.LeftLineX - 2f, sideTop), new Vector2(4f, GameplayStageGeometry.CenterLineY - sideTop), JudgmentLineColor((int)Track.Left));
        _judgmentLines[(int)Track.Right] = AddChromeLine(new Vector2(GameplayStageGeometry.RightLineX - 2f, sideTop), new Vector2(4f, GameplayStageGeometry.CenterLineY - sideTop), JudgmentLineColor((int)Track.Right));
        if (gameplayHud) return; // Client HUD replaces the old inert Mixer decoration; editor unchanged.
        AddChromeLine(new Vector2(GameplayStageGeometry.CenterTrackX - 4f, 618f),
            new Vector2(8f, 28f), new Color(.5f, .5f, 1f));
        _chromeRoot.AddChild(new ColorRect
        {
            Position = new Vector2(675f, 620f), Size = new Vector2(569f, 24f),
            Color = new Color(NoteVisualSpec.MixerBar, .15f), MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = -1,
        });
        _chromeRoot.AddChild(new ColorRect
        {
            Position = new Vector2(675f, 620f), Size = new Vector2(569f, 2f),
            Color = new Color(NoteVisualSpec.MixerBar, .68f), MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = -1,
        });
        _chromeRoot.AddChild(new ColorRect
        {
            Position = new Vector2(675f, 642f), Size = new Vector2(569f, 2f),
            Color = new Color(NoteVisualSpec.MixerBar, .68f), MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = -1,
        });
    }

    private Node2D CreateBackdropLayer()
    {
        var layer = new Node2D { Name = "CommunityStageBackdrop", ZIndex = BackdropZIndex };
        AddChild(layer);
        return layer;
    }

    /// <summary>Mount one validated performance between the backdrop and the gameplay chrome.</summary>
    public Action<bool> AttachStoryboard(Node2D performance, float stageOffsetY, Color? replacement, float brightness = 1f)
    {
        var gray = Math.Clamp(brightness, 0f, 1f);
        var slot = new Node2D
        {
            Name = "StoryboardLayer", ZIndex = StoryboardZIndex, Position = new(0, -stageOffsetY),
            // Modulate the RGB of children, without exposing the hidden or retained background through alpha.
            Modulate = new Color(gray, gray, gray, 1f),
        };
        AddChild(slot);
        var canvas = new Control
        {
            Name = "StoryboardBounds", ClipContents = true,
            Size = new(GameplayStageGeometry.DesignWidth, GameplayStageGeometry.DesignHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        slot.AddChild(canvas);
        if (replacement is { } color)
        {
            canvas.AddChild(new ColorRect
            {
                Name = "OpaqueStoryboardBackdrop", Color = color, Size = canvas.Size,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            if (_backdropRoot is not null) _backdropRoot.Visible = false;
        }
        canvas.AddChild(performance);
        return visible =>
        {
            if (IsInstanceValid(slot)) slot.Visible = visible;
            if (replacement is not null && IsInstanceValid(_backdropRoot)) _backdropRoot!.Visible = !visible;
        };
    }

    public void Rebuild()
    {
        EnsureLayers();
        foreach (var child in _noteRoot!.GetChildren()) child.Free();
        _views.Clear();
        _links.Clear();
        _curvedLinkCount = 0;
        var byId = _notes.ToDictionary(note => note.Id);
        foreach (var note in _notes)
        {
            if (!ShowControlNodes && note.Type is NoteType.HoldNode or NoteType.MixerNode) continue;
            if (NoteVisibilityFilter?.Invoke(note) == false) continue;
            var ghost = _ghostNoteIds.Contains(note.Id);
            var remaining = Remaining(note);
            if (ghost && !ShouldRenderGhost(note, remaining, byId)) continue;
            var view = NoteView.Create(note, GameplayVisualMapper.SizeFor(note), GameplayVisualMapper.ColorFor(note), ghost: ghost);
            view.SetDepthAlpha(ghost ? 0.6f : 1f);
            var drawRemaining = ghost && note.Type == NoteType.HoldHead ? Mathf.Max(0f, remaining) : remaining;
            view.Position = GameplayVisualMapper.PositionAt(note, drawRemaining, MirrorEnabled);
            _noteRoot.AddChild(view);
            _views[note.Id] = view;
        }

        if (!ShowLinks) return;
        foreach (var from in _notes)
        {
            if (from.SubNoteId < 0 || !byId.TryGetValue(from.SubNoteId, out var to)) continue;
            if (from.Type is not (NoteType.HoldHead or NoteType.HoldNode or NoteType.MixerHead or NoteType.MixerNode)) continue;
            var body = new Polygon2D { Color = GameplayVisualMapper.LinkColorFor(from), ZIndex = -1 };
            var ghostLink = _ghostNoteIds.Contains(from.Id) || _ghostNoteIds.Contains(to.Id);
            body.Modulate = new Color(1f, 1f, 1f, ghostLink ? 0.6f : 1f);
            SustainOutline? frame = from.Type is NoteType.HoldHead or NoteType.HoldNode
                ? new SustainOutline { Width = 3f, DefaultColor = new Color(NoteVisualSpec.Hold, .9f), ZIndex = -1,
                    Track = from.Track, CapStart = from.V2Metadata?.IsShapeSample != true,
                    CapEnd = to.V2Metadata?.IsShapeSample != true }
                : null;
            if (frame is not null) frame.Modulate = new Color(1f, 1f, 1f, ghostLink ? 0.6f : 1f);
            _noteRoot.AddChild(body);
            if (frame is not null) _noteRoot.AddChild(frame);
            _links.Add((from, to, body, frame));
            if (from.V2Metadata?.CurveToNext is { } pathCurve && pathCurve != V2PathCurve.Linear)
                _curvedLinkCount++;
            UpdateLink(_links[^1]);
        }
    }

    private bool ShouldRenderGhost(Note note, float remaining, IReadOnlyDictionary<int, Note> byId)
    {
        var travel = GameplayStageGeometry.PreviewTravelPx(note.Track);
        if (note.Type is NoteType.Tap or NoteType.Drag or NoteType.ExTap or NoteType.Mine or NoteType.BarLine)
            return remaining >= 0f && remaining <= travel;
        if (note.Type == NoteType.HoldHead)
        {
            if (note.SubNoteId < 0 || !byId.TryGetValue(note.SubNoteId, out var tail))
                return false;
            return remaining <= travel + 100f && Remaining(tail) >= 0f;
        }
        return remaining >= 0f && remaining <= travel;
    }

    private void EnsureLayers()
    {
        if (IsInstanceValid(_chromeRoot) && IsInstanceValid(_noteRoot)) return;
        _chromeRoot = new Node2D { Name = "CommunityStageChrome", ZIndex = -2 };
        _noteRoot = new Node2D { Name = "CommunityStageNotes", ZIndex = 1 };
        AddChild(_chromeRoot);
        AddChild(_noteRoot);
    }

    /// <summary>Caller supplies activity brightness in chart-track space; editor defaults remain untouched.</summary>
    public void SetJudgmentLineBrightness(Track track, float brightness)
    {
        var index = (int)GameplayStageGeometry.MirroredTrack(track, MirrorEnabled);
        if (_judgmentLineActivity[index] == brightness) return;
        _judgmentLineActivity[index] = brightness;
        RefreshJudgmentLine(index);
    }

    /// <summary>Style one physical screen line, independent of chart mirroring and line activity.</summary>
    public void ApplyStoryboardJudgmentLineStyle(Track screenTrack, StoryboardHudStyle style)
    {
        var index = (int)screenTrack;
        var changed = _judgmentLineStyles[index].Update(style);
        if (changed.Opacity || changed.Tint) RefreshJudgmentLine(index);
    }

    private Color JudgmentLineColor(int index)
    {
        var activity = _judgmentLineActivity[index];
        var style = _judgmentLineStyles[index];
        var color = style.TintOr(activity.HasValue ? ActiveLineColor : IdleLineColor);
        var brightness = activity ?? 1f;
        return color * new Color(brightness, brightness, brightness, style.Opacity);
    }

    private void RefreshJudgmentLine(int index)
    {
        var line = _judgmentLines[index];
        if (line is null || !IsInstanceValid(line)) return;
        var color = JudgmentLineColor(index);
        if (line.Color != color) line.Color = color;
    }

    private ColorRect AddChromeLine(Vector2 position, Vector2 size, Color color)
    {
        var line = new ColorRect
        {
            Position = position, Size = size, Color = color,
            MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = -1,
        };
        _chromeRoot!.AddChild(line);
        return line;
    }

    private float Remaining(Note note)
    {
        if (_previewDistanceProvider is not null)
            return _previewDistanceProvider(note, _previewTime);
        return GameplayStageGeometry.PreviewDistanceForBars(note.Track,
            note.BarTime - _previewBar) * _remainingScale;
    }

    /// <summary>The editor owns visible slots, but uses the same clipping, caps and tessellated geometry.</summary>
    public void PositionEditorPreviewLink(Note from, Note to, Polygon2D body, SustainOutline? frame,
        float fromRemaining, float toRemaining) => ApplyLinkGeometry((from, to, body, frame),
            GameplayVisualMapper.PositionAt(from, fromRemaining, MirrorEnabled),
            GameplayVisualMapper.PositionAt(to, toRemaining, MirrorEnabled));

    private void UpdateLink((Note From, Note To, Polygon2D Body, SustainOutline? Frame) link)
    {
        var a = GameplayVisualMapper.PositionAt(link.From, Remaining(link.From), MirrorEnabled);
        var b = GameplayVisualMapper.PositionAt(link.To, Remaining(link.To), MirrorEnabled);
        ApplyLinkGeometry(link, a, b);
    }

    private void ApplyLinkGeometry((Note From, Note To, Polygon2D Body, SustainOutline? Frame) link,
        Vector2 a, Vector2 b)
    {
        var wa = GameplayVisualMapper.LinkHalfFor(link.From);
        var wb = GameplayVisualMapper.LinkHalfFor(link.To);
        var ghostLink = _ghostNoteIds.Contains(link.From.Id) || _ghostNoteIds.Contains(link.To.Id);
        if (ghostLink && link.From.Type == NoteType.HoldHead && a.DistanceSquaredTo(b) < 1f)
        {
            // stub 方向按显示轨道选：a/b 已镜像映射，原始 Left 镜像后显示在右侧，
            // 若仍向右伸会越过右判定线，被下方 ClipToJudgeLine（内部自己镜像）判 Beyond 而整条消失。
            var displayTrack = GameplayStageGeometry.MirroredTrack(link.From.Track, MirrorEnabled);
            b = displayTrack switch
            {
                Track.Center => a + Vector2.Up * 66f,
                Track.Left => a + Vector2.Right * 66f,
                _ => a + Vector2.Left * 66f,
            };
        }
        if (!GameplayVisualMapper.ClipToJudgeLine(link.From.Track, ref a, ref b, ref wa, ref wb,
            MirrorEnabled))
        {
            link.Body.Visible = false;
            if (link.Frame is not null) link.Frame.Visible = false;
            return;
        }
        // RuntimeAdapter already flattened the exact curve. Re-easing each small
        // segment would distort it and manufacture another set of render samples.
        link.Body.Polygon = GameplayVisualMapper.LinkPolygon(link.From.Track, a, b, wa, wb);
        if (link.Frame is not null) link.Frame.Points = GameplayVisualMapper.LinkFrame(link.From.Track, a, b, wa, wb);
        link.Body.Visible = link.From.Second != link.To.Second || link.From.V2Metadata?.IsShapeSample != true;
        if (link.Frame is not null)
        {
            link.Frame.Visible = true;
        }
    }
}
