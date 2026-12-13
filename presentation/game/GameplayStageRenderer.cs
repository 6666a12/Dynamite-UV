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
    private IReadOnlyList<Note> _notes = Array.Empty<Note>();
    private float _remainingScale = 1f;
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
    }

    public int RenderedNoteCount => _views.Count;
    public int RenderedLinkCount => _links.Count;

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
        var byId = _notes.ToDictionary(note => note.Id);
        foreach (var note in _notes)
        {
            if (!ShowControlNodes && note.Type is NoteType.HoldNode or NoteType.MixerNode) continue;
            if (NoteVisibilityFilter?.Invoke(note) == false) continue;
            var view = NoteView.Create(note, GameplayVisualMapper.SizeFor(note), GameplayVisualMapper.ColorFor(note), ghost: false);
            view.SetDepthAlpha(1f);
            view.Position = GameplayVisualMapper.PositionAt(note, Remaining(note), MirrorEnabled);
            _noteRoot.AddChild(view);
            _views[note.Id] = view;
        }

        if (!ShowLinks) return;
        foreach (var from in _notes)
        {
            if (from.SubNoteId < 0 || !byId.TryGetValue(from.SubNoteId, out var to)) continue;
            if (from.Type is not (NoteType.HoldHead or NoteType.HoldNode or NoteType.MixerHead or NoteType.MixerNode)) continue;
            var body = new Polygon2D { Color = GameplayVisualMapper.LinkColorFor(from), ZIndex = -1 };
            SustainOutline? frame = from.Type is NoteType.HoldHead or NoteType.HoldNode
                ? new SustainOutline { Width = 3f, DefaultColor = new Color(NoteVisualSpec.Hold, .9f), ZIndex = -1,
                    Track = from.Track, CapStart = from.V2Metadata?.IsShapeSample != true,
                    CapEnd = to.V2Metadata?.IsShapeSample != true }
                : null;
            _noteRoot.AddChild(body);
            if (frame is not null) _noteRoot.AddChild(frame);
            _links.Add((from, to, body, frame));
            UpdateLink(_links[^1]);
        }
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

    private float Remaining(Note note) =>
        GameplayStageGeometry.PreviewDistanceForBars(note.Track, note.BarTime) * _remainingScale;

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
