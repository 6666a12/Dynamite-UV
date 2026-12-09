using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using Godot;

namespace DynamiteUniverse.Editor;

/// <summary>Only the editable static layer. Slots are compatible visuals, not document IDs:
/// sorted runtime IDs can shift across snapshots and never identify an old mesh or outline.</summary>
internal sealed class EditorStaticStageDisplay
{
    private readonly GameplayStageRenderer _renderer;
    private readonly EditorStaticStagePlan _plan = new();
    private readonly Node2D _bodies = new() { Name = "StaticBodies" };
    private readonly Node2D _links = new() { Name = "StaticLinks" };
    private readonly EditorStaticStageSlots<NoteView> _materials = new(), _bars = new();
    private readonly EditorStaticStageSlots<Polygon2D> _polygons = new();
    private readonly EditorStaticStageSlots<SustainOutline> _outlines = new();
    private bool _showPaths;
    private bool _v3;
    private readonly Control[] _noteClips = [NewClip(), NewClip(), NewClip()];

    private static Control NewClip() => new() { ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore,
        Visible = false, FocusMode = Control.FocusModeEnum.None };

    public EditorStaticStageDisplay(GameplayStageRenderer renderer)
    {
        _renderer = renderer;
        renderer.NoteLayer.AddChild(_bodies);
        renderer.NoteLayer.AddChild(_links);
        foreach (var clip in _noteClips) _bodies.AddChild(clip);
    }

    private readonly Dictionary<int, Rect2> _bodyBounds = new();
    internal IReadOnlyList<EditorStaticPoint> VisibleBodies => _plan.Bodies;
    internal Rect2? BoundsOf(int id) => _showPaths && _bodyBounds.TryGetValue(id, out var bounds) ? bounds : null;
    public void SetSource(IReadOnlyList<Note> notes, V2RuntimeChartMetadata metadata)
    {
        _showPaths = false;
        _v3 = metadata.SourceChart.FormatVersion == V2Format.MotionVersion;
        _plan.SetSource(notes, metadata);
    }

    public void Refresh(bool visible, EditorStaticViewport viewport, double second, double player)
    {
        _showPaths = visible;
        if (!_plan.Refresh(visible, viewport, second, player)) return;
        _bodyBounds.Clear();
        int order = 0;
        Span<int> v3Order = stackalloc int[3];
        v3Order.Clear();
        ConfigureClips(viewport);
        foreach (var p in _plan.Bodies)
        {
            var note = p.Note;
            var family = note.Type == NoteType.BarLine ? _bars : _materials;
            var view = family.Take(note, CreateBody);
            if (!ReferenceEquals(view.Model, note))
            {
                view.Reuse(note, GameplayVisualMapper.SizeFor(note), GameplayVisualMapper.ColorFor(note));
                view.SetDepthAlpha(1);
            }
            var bounds = GameplayVisualMapper.BoundsAt(note, p.Remaining);
            var clip = _v3 ? _noteClips[(int)note.Track] : null;
            Node owner = clip is null ? _bodies : clip;
            if (view.GetParent() != owner) view.Reparent(owner, keepGlobalTransform: false);
            var selectionBounds = clip is null ? bounds : bounds.Intersection(new Rect2(clip.Position, clip.Size));
            view.Visible = selectionBounds.HasArea();
            view.Position = bounds.GetCenter() - (clip?.Position ?? Vector2.Zero);
            if (view.Visible) _bodyBounds.Add(note.Id, selectionBounds);
            Order(owner, view, clip is null ? order++ : v3Order[(int)note.Track]++);
        }
        _bars.Finish(Hide, Release);
        _materials.Finish(Hide, Release);

        order = 0;
        foreach (var (from, to) in _plan.Links)
        {
            var body = _polygons.Take(_links, static root =>
            {
                var node = new Polygon2D { ZIndex = -1 };
                root.AddChild(node);
                return node;
            });
            body.Color = GameplayVisualMapper.LinkColorFor(from.Note);
            Order(_links, body, order++);
            SustainOutline? frame = null;
            if (from.Note.Type is NoteType.HoldHead or NoteType.HoldNode)
            {
                frame = _outlines.Take(_links, static root =>
                {
                    var node = new SustainOutline { ZIndex = -1, Width = 3 };
                    root.AddChild(node);
                    return node;
                });
                frame.Configure(from.Note, to.Note);
                frame.DefaultColor = new Color(NoteVisualSpec.Hold, .9f);
                Order(_links, frame, order++);
            }
            _renderer.PositionEditorPreviewLink(from.Note, to.Note, body, frame, from.Remaining, to.Remaining);
        }
        _polygons.Finish(Hide, Release);
        _outlines.Finish(Hide, Release);
    }

    private void ConfigureClips(EditorStaticViewport viewport)
    {
        float Finite(double value) => (float)Math.Clamp(value, -1e8, 1e8);
        var left = Finite(viewport.Left); var right = Finite(viewport.Right);
        var top = Finite(viewport.Top); var bottom = Finite(viewport.Bottom);
        for (var i = 0; i < _noteClips.Length; i++)
        {
            var node = _noteClips[i];
            node.Visible = _v3;
            if (!_v3) continue;
            var clip = (Track)i switch
            {
                Track.Center => new Rect2(left, top, right - left, MathF.Max(0, MathF.Min(bottom, GameplayStageGeometry.CenterLineY) - top)),
                Track.Left => new Rect2(MathF.Max(left, GameplayStageGeometry.LeftLineX), top,
                    MathF.Max(0, right - MathF.Max(left, GameplayStageGeometry.LeftLineX)), bottom - top),
                _ => new Rect2(left, top, MathF.Max(0, MathF.Min(right, GameplayStageGeometry.RightLineX) - left), bottom - top),
            };
            node.Position = clip.Position;
            node.Size = clip.Size;
        }
    }

    internal EditorPathBodyHit? PickPathBody(Vector2 railPoint)
    {
        if (!_showPaths) return null;
        // Each active polygon slot was painted from the corresponding SubNoteId plan entry.
        // Later entries are in front when two sustain faces overlap.
        for (var i = _plan.Links.Count - 1; i >= 0; --i)
        {
            var body = _polygons.ActiveAt(i);
            if (!body.Visible) continue;
            var (from, to) = _plan.Links[i];
            if (_v3)
            {
                if (EditorPathBodyHit.PickV3(railPoint, from.Note, to.Note, body.Polygon,
                    from.Note.Second, to.Note.Second) is { } clippedHit) return clippedHit;
                continue;
            }
            var offset = body.Position;
            var start = GameplayVisualMapper.PositionAt(from.Note, from.Remaining, _renderer.MirrorEnabled) + offset;
            if (EditorPathBodyHit.Pick(railPoint, from.Note, to.Note, body.Polygon, offset,
                    EditorPathBodyHit.TravelAxis(from.Note.Track, start)) is { } hit) return hit;
        }
        return null;
    }

    private NoteView CreateBody(Note note)
    {
        var view = NoteView.Create(note, GameplayVisualMapper.SizeFor(note), GameplayVisualMapper.ColorFor(note));
        view.SetDepthAlpha(1);
        _bodies.AddChild(view);
        return view;
    }

    // Preserve original painter order for overlapping notes, and polygon/frame interleaving for
    // overlapping sustains of equal Z. Unused slots end the frame hidden behind the active prefix.
    private static void Order(Node root, Node child, int index)
    {
        if (child.GetIndex() != index) root.MoveChild(child, index);
    }
    private static void Hide(CanvasItem node) => node.Hide();
    private static void Release(Node node) => node.Free();
}
