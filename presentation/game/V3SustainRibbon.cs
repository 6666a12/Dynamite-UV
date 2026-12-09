using Godot;
using DynamiteUniverse.Shared.Chart;

namespace DynamiteUniverse.Game;

/// <summary>Pooled ribbon mesh commands. A face has no end lines at tessellation or clipping cuts.</summary>
internal sealed partial class V3SustainRibbon : Node2D
{
    internal sealed class Face
    {
        internal readonly Vector2[] Polygon = new Vector2[4];
        internal Color Fill, Outline;
        internal double SourceStart, SourceEnd;
        internal bool CapStart, CapEnd;
    }

    private readonly List<Face> _faces = [];
    internal Track Track { get; private set; }
    internal int Count { get; private set; }
    internal Face At(int index) => _faces[index];

    internal void Begin(Track track)
    {
        Track = track;
        Count = 0;
    }

    internal Face Add()
    {
        if (Count == _faces.Count) _faces.Add(new());
        return _faces[Count++];
    }

    internal void Submit()
    {
        Visible = Count != 0;
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        for (var i = 0; i < Count; i++)
        {
            var face = _faces[i];
            var p = face.Polygon;
            if (face.Fill.A > 0f) DrawColoredPolygon(p, face.Fill);
            if (face.Outline.A <= 0f) continue;
            if (Track == Track.Center)
            {
                DrawLine(p[1], p[2], face.Outline, 3f, true);
                DrawLine(p[3], p[0], face.Outline, 3f, true);
                if (face.CapStart) DrawLine(p[0], p[1], face.Outline, 3f, true);
                if (face.CapEnd) DrawLine(p[2], p[3], face.Outline, 3f, true);
            }
            else
            {
                DrawLine(p[0], p[1], face.Outline, 3f, true);
                DrawLine(p[2], p[3], face.Outline, 3f, true);
                if (face.CapStart) DrawLine(p[3], p[0], face.Outline, 3f, true);
                if (face.CapEnd) DrawLine(p[1], p[2], face.Outline, 3f, true);
            }
        }
    }
}
