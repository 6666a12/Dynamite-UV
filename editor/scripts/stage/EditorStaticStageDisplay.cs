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

    public EditorStaticStageDisplay(GameplayStageRenderer renderer)
    {
        _renderer = renderer;
        renderer.NoteLayer.AddChild(_bodies);
        renderer.NoteLayer.AddChild(_links);
    }

    public void SetSource(IReadOnlyList<Note> notes, V2RuntimeChartMetadata metadata) => _plan.SetSource(notes, metadata);

    public void Refresh(bool visible, EditorStaticViewport viewport, double second, double player)
    {
        if (!_plan.Refresh(visible, viewport, second, player)) return;
        int order = 0;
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
            view.Visible = true;
            view.Position = GameplayVisualMapper.PositionAt(note, p.Remaining);
            Order(_bodies, view, order++);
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
