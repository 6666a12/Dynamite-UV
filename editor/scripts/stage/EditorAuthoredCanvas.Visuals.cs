using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor;

internal sealed partial class EditorAuthoredCanvas
{
    private readonly Dictionary<EditorTrack, Control> _visualClips = [];
    private readonly Dictionary<(EditorTrack Track, bool BarLine), VisualPool> _visualPools = [];
    private sealed class VisualPool
    {
        internal readonly List<VisualSlot> Slots = [];
        internal int Used;
    }
    private sealed class VisualSlot(NoteView view)
    {
        internal readonly NoteView View = view;
        internal (NoteType Type, Vector2 Size, Color Color)? Applied;
    }
    private readonly record struct VisualBody(EditorTrack Track, V2NoteType Type, bool Node, Rect2 Bounds);
    internal int VisibleMaterialBodies => _visualPools.Values.Sum(pool => pool.Used);

    private void RefreshVisuals()
    {
        var projection = Projection;
        foreach (var pool in _visualPools.Values) pool.Used = 0;
        foreach (var (track, clip) in _visualClips)
        {
            var surface = projection.Surface(track);
            clip.Position = surface.Position;
            clip.Size = surface.Size;
            clip.Visible = _mode != StageViewMode.Effects && projection.Shows(track) && surface.HasArea();
        }
        if (_scene is { } scene && _mode != StageViewMode.Effects)
        {
            foreach (var body in scene.Bodies)
                MaterialBody(new(body.Parent.Track, body.Parent.Note.Type, body.Index > 0, body.Bounds),
                    NoteVisualSpec.BaseColor(body.Parent.Note.Type), PreviewDrag is { Origin: not null } held && held.Hit.Parent == body.Parent ? .18f : 1);
            if (VisibleGeometry is { } geometry)
                MaterialDrag(geometry.Drag, geometry.Intent, geometry.Reason is not null);
            if (PreviewDrag is { } drag && _intent is { } intent) MaterialDrag(drag, intent, false);
            foreach (var (visual, _) in _pending.Values)
                if (projection.Shows((EditorTrack)visual.Track) && !projection.Combined) MaterialPlacement(visual, true);
            if (_placement is { } placement) MaterialPlacement(placement, false);
        }
        foreach (var pool in _visualPools.Values)
            for (var i = pool.Used; i < pool.Slots.Count; i++) pool.Slots[i].View.Visible = false;

        void MaterialDrag(Drag drag, DragIntent intent, bool rejected)
        {
            var color = !rejected && intent.Error is null ? DragInk : InvalidInk;
            foreach (var body in DragBodies(projection, drag, intent)) MaterialBody(body, color, .65f);
        }
        void MaterialPlacement(EditorPlacementVisual place, bool pending)
        {
            var invalid = !place.TailValid || place.TargetPastLine;
            var color = pending ? DragInk : NoteVisualSpec.BaseColor(place.NoteType);
            foreach (var body in PlacementBodies(projection, place))
                MaterialBody(body, body.Node && invalid ? InvalidInk : color, pending ? .82f : .7f);
        }
    }

    private void MaterialBody(VisualBody body, Color color, float alpha)
    {
        var surface = Projection.Surface(body.Track);
        if (!body.Bounds.IsFinite() || !body.Bounds.Intersects(surface)) return;
        if (!_visualClips.TryGetValue(body.Track, out var clip))
        {
            clip = new Control { MouseFilter = MouseFilterEnum.Ignore, ClipContents = true,
                Position = surface.Position, Size = surface.Size };
            _visualClips.Add(body.Track, clip);
            AddChild(clip);
        }
        var runtimeType = EditorAuthoredProjection.RuntimeType(body.Type, body.Node);
        var key = (body.Track, runtimeType == NoteType.BarLine);
        if (!_visualPools.TryGetValue(key, out var pool)) _visualPools.Add(key, pool = new());
        Note Model() => new()
        {
            Id = 0, SubNoteId = -1, Type = runtimeType, Track = Track.Center,
            BarTime = 0, Position = 0, Width = 1, Second = 0, BakedSecond = 0,
        };
        VisualSlot slot;
        if (pool.Used == pool.Slots.Count)
        {
            slot = new(NoteView.Create(Model(), body.Bounds.Size, color));
            slot.View.ZIndex = 0;
            pool.Slots.Add(slot);
            clip.AddChild(slot.View);
        }
        else slot = pool.Slots[pool.Used];
        pool.Used++;
        var inputs = (runtimeType, body.Bounds.Size, color);
        if (slot.Applied != inputs)
        {
            slot.View.Reuse(Model(), body.Bounds.Size, color);
            slot.Applied = inputs;
        }
        slot.View.Position = body.Bounds.GetCenter() - surface.Position;
        slot.View.Modulate = new(1, 1, 1, alpha);
        slot.View.Visible = true;
    }

    private static IEnumerable<VisualBody> DragBodies(EditorAuthoredProjection projection, Drag drag, DragIntent intent)
    {
        if (intent.Error is not null && intent.BarDelta == ExactBarTime.Zero && intent.CenterDelta == 0 && intent.Span is null) yield break;
        foreach (var parent in drag.Members)
        {
            if (!projection.Shows(parent.Track)) continue;
            for (var i = 0; i < parent.Points.Length; i++)
            {
                var point = parent.Points[i];
                if (intent.Span is not null && i != drag.Hit.Index || drag.Hit.Index != 0 && i != drag.Hit.Index) continue;
                var bar = (point.Time + intent.BarDelta).ToDouble();
                if (!projection.ShowsBar(bar)) continue;
                var center = intent.Span?.Center ?? (i == drag.Hit.Index || drag.Origin.HasValue ? EditorSpatialMath.Add(point.Center, intent.CenterDelta) : point.Center);
                yield return new(parent.Track, parent.Note.Type, i > 0,
                    projection.Bounds(parent.Track, parent.Note.Type, i > 0, bar, center, intent.Span?.Width ?? point.Width));
            }
        }
    }

    private static IEnumerable<VisualBody> PlacementBodies(EditorAuthoredProjection projection, EditorPlacementVisual place)
    {
        if (!place.IsWritable) yield break;
        var rail = (EditorTrack)place.Track;
        if (place.HasTail && !place.Resizing && place.TailValid && projection.ShowsBar(place.TailTime.ToDouble()))
            yield return new(rail, place.NoteType, true, projection.Bounds(rail, place.NoteType, true,
                place.TailTime.ToDouble(), place.Center, place.Width));
        if (projection.ShowsBar(place.Time.ToDouble()))
            yield return new(rail, place.NoteType, false, projection.Bounds(rail, place.NoteType, false,
                place.Time.ToDouble(), place.Center, place.Width));
    }
}
