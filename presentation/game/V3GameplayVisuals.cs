using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V3;
using DynamiteUniverse.Shared.Judge;
using static DynamiteUniverse.Game.GameplayRenderGeometry;

namespace DynamiteUniverse.Game;

/// <summary>v3 source-time strip lifetime and signed half-plane projection. It reads chart motion;
/// it neither changes score-time nor infers contact from which ribbon faces intersect the rail.</summary>
internal sealed class V3GameplayVisuals
{
    private sealed class Edge(SustainPath path, Note from, Note to, double minTravel, double maxTravel)
    {
        public readonly SustainPath Path = path;
        public readonly Note From = from, To = to;
        public readonly double MinTravel = minTravel, MaxTravel = maxTravel;
        public V3SustainRibbon? Ribbon;
        public bool Failed;
    }

    private readonly Node2D _root;
    private readonly Node2D[] _bodyLayers;
    private readonly V3MotionMap _motion;
    private readonly GameplayRenderGeometry _geometry;
    private readonly Edge[] _byEnd;
    private readonly Dictionary<int, List<Edge>> _byPath = [];
    private readonly Stack<V3SustainRibbon> _pool = new();
    private readonly List<Edge> _drawOrder = [];
    private readonly List<double> _cuts = [];
    private int _firstEdge;

    public V3GameplayVisuals(Node2D root, V3MotionMap motion, GameplayRenderGeometry geometry,
        IReadOnlyDictionary<int, SustainPath> paths)
    {
        _root = root;
        _motion = motion;
        _geometry = geometry;
        _bodyLayers = [BuildBodyLayer(Track.Left), BuildBodyLayer(Track.Center), BuildBodyLayer(Track.Right)];
        var byEnd = new List<Edge>();
        foreach (var path in paths.Values)
        {
            var edges = new List<Edge>(path.Nodes.Count - 1);
            for (var i = 1; i < path.Nodes.Count; i++)
            {
                var from = path.Nodes[i - 1];
                var to = path.Nodes[i];
                if (to.Second <= from.Second) continue; // Authored step: use each endpoint's own left/right limit.
                if (path.Kind == SustainKind.Hold)
                {
                    edges.Add(new(path, from, to, 0, 0));
                    continue;
                }
                _cuts.Clear();
                motion.AddTravelCuts(from, from.Second, to.Second, _cuts, extremaOnly: true);
                var end = motion.Travel(from, from.Second, to.Second);
                var min = Math.Min(0.0, end);
                var max = Math.Max(0.0, end);
                foreach (var cut in _cuts)
                {
                    var travel = motion.Travel(from, from.Second, cut);
                    min = Math.Min(min, travel);
                    max = Math.Max(max, travel);
                }
                edges.Add(new(path, from, to, min, max));
            }
            _byPath.Add(path.HeadId, edges);
            byEnd.AddRange(edges);
        }
        _byEnd = byEnd.OrderBy(edge => edge.To.Second).ThenBy(edge => edge.From.Id).ToArray();
    }

    private static Rect2 ClipRect(Track displayTrack)
    {
        const float w = GameplayStageGeometry.DesignWidth, h = GameplayStageGeometry.DesignHeight;
        return displayTrack switch
        {
            Track.Left => new Rect2(LeftLineX, -h, w - LeftLineX, h * 3f),
            Track.Center => new Rect2(0f, -h, w, h + CenterLineY),
            _ => new Rect2(0f, -h, RightLineX, h * 3f),
        };
    }

    public Rect2? ClipBodyBounds(Track track, Rect2 body)
    {
        var clip = ClipRect(_geometry.DisplayTrack(track));
        return body.Intersects(clip) ? body.Intersection(clip) : null;
    }

    private Node2D BuildBodyLayer(Track displayTrack)
    {
        // Control clips the actual NoteView pixels and the ribbon outlines. Cancel the
        // parent's local translation so FindBody and editor hit tests still use stage coordinates.
        var rect = ClipRect(displayTrack);
        var clip = new Control
        {
            Name = $"V3{displayTrack}NoteClip",
            Position = rect.Position, Size = rect.Size, ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _root.AddChild(clip);
        var layer = new Node2D { Position = -rect.Position };
        clip.AddChild(layer);
        return layer;
    }

    public void Attach(NoteView view)
    {
        var parent = _bodyLayers[(int)_geometry.DisplayTrack(view.Model.Track)];
        if (view.GetParent() != parent) view.Reparent(parent, keepGlobalTransform: false);
    }

    public void StopPath(int headId)
    {
        if (!_byPath.TryGetValue(headId, out var edges)) return;
        foreach (var edge in edges)
        {
            edge.Failed = true;
            Release(edge);
        }
    }

    public void Reset(double time)
    {
        foreach (var edge in _byEnd)
        {
            Release(edge);
            edge.Failed = false;
        }
        _firstEdge = 0;
        AdvanceConsumed(time);
    }

    private void AdvanceConsumed(double time)
    {
        while (_firstEdge < _byEnd.Length && _byEnd[_firstEdge].To.Second <= time)
            Release(_byEnd[_firstEdge++]);
    }

    public void Update(double time, double pixelsPerSpeedSecond)
    {
        AdvanceConsumed(time);
        for (var i = _firstEdge; i < _byEnd.Length; i++)
        {
            var edge = _byEnd[i];
            if (edge.Failed) continue;
            var hold = _motion.HoldProjection(edge.Path.Head, time);
            var reach = (edge.From.Track == Track.Center ? TravelPx : SideLeadPx) / pixelsPerSpeedSecond;
            var min = hold?.DistanceAt(edge.From.Second);
            var max = hold?.DistanceAt(edge.To.Second);
            if (hold is null)
            {
                var origin = _motion.Travel(edge.From, time, edge.From.Second);
                min = origin + edge.MinTravel;
                max = origin + edge.MaxTravel;
            }
            if (hold is { Length: <= 0 } || max <= 0 || min > reach)
            {
                Release(edge);
                continue;
            }

            var ribbon = edge.Ribbon ?? Take(edge);
            ribbon.Begin(edge.From.Track);
            BuildFaces(edge, ribbon, time, pixelsPerSpeedSecond, hold);
            if (ribbon.Count > 0) ribbon.Submit();
            else Release(edge);
        }
    }

    private V3SustainRibbon Take(Edge edge)
    {
        var ribbon = _pool.TryPop(out var pooled) ? pooled : new V3SustainRibbon { Visible = false };
        var layer = _bodyLayers[(int)_geometry.DisplayTrack(edge.From.Track)];
        if (ribbon.GetParent() is null) layer.AddChild(ribbon);
        else
        {
            if (ribbon.GetParent() != layer) ribbon.Reparent(layer, keepGlobalTransform: false);
            layer.MoveChild(ribbon, -1);
        }
        edge.Ribbon = ribbon;
        _drawOrder.Add(edge);
        return ribbon;
    }

    private void Release(Edge edge)
    {
        if (edge.Ribbon is not { } ribbon) return;
        ribbon.Visible = false;
        edge.Ribbon = null;
        _drawOrder.Remove(edge);
        _pool.Push(ribbon);
    }

    public void VisitVisible(GameplayNoteRenderer.VisibleSustainBodyVisitor visit) =>
        VisitVisible((Note from, Note to, ReadOnlySpan<Vector2> polygon, double _, double _) =>
            visit(from, to, polygon, Vector2.Zero,
            from.Track == Track.Center ? polygon[0].Y : polygon[0].X));

    public void VisitVisible(GameplayNoteRenderer.VisibleV3SustainFaceVisitor visit)
    {
        for (var displayTrack = (int)Track.Right; displayTrack >= (int)Track.Left; --displayTrack)
            for (var i = _drawOrder.Count - 1; i >= 0; --i)
            {
                var edge = _drawOrder[i];
                if ((int)_geometry.DisplayTrack(edge.From.Track) != displayTrack) continue;
                var ribbon = edge.Ribbon!;
                for (var f = ribbon.Count - 1; f >= 0; --f)
                {
                    var face = ribbon.At(f);
                    if (face.Fill.A > 0f && visit(edge.From, edge.To, face.Polygon,
                        face.SourceStart, face.SourceEnd)) return;
                }
            }
    }

    private readonly record struct Point(Vector2 Center, float Half, double Remaining);

    private void BuildFaces(Edge edge, V3SustainRibbon ribbon, double now, double scale, V3HoldProjection? hold)
    {
        // Hold keeps a single forward ribbon; Mixer retains its signed source-time geometry.
        var start = Math.Max(edge.From.Second, hold?.SourceStart ?? now);
        var end = edge.To.Second;
        _cuts.Clear();
        if (hold is null) _motion.AddTravelCuts(edge.From, start, end, _cuts);
        _cuts.Sort();
        _cuts.Add(end);
        var left = start;
        var leftDistance = Distance(left);
        foreach (var right in _cuts)
        {
            if (right <= left) continue;
            var rightDistance = Distance(right);
            if (leftDistance > 0 || rightDistance > 0)
            {
                // Each span is monotone in signed travel after splitting at speed zeroes.
                // Find a genuine source-space edge at the rail; do not linearly guess lateral position.
                var a = left;
                var b = right;
                var ra = leftDistance;
                var rb = rightDistance;
                if (ra < 0) { a = Cross(left, right, false); ra = 0; }
                if (rb < 0) { b = Cross(left, right, true); rb = 0; }
                if (a < b) Tessellate(a, Sample(a, ra), b, Sample(b, rb), 0);
            }
            left = right;
            leftDistance = rightDistance;
        }

        double Distance(double source) => (hold?.DistanceAt(source) ?? _motion.Travel(edge.From, now, source)) * scale;

        double Cross(double lo, double hi, bool loInside)
        {
            for (var step = 0; step < 40; step++)
            {
                var mid = lo + (hi - lo) * .5;
                if (mid <= lo || mid >= hi) break;
                var r = Distance(mid);
                if (r == 0) return mid;
                if ((r > 0) == loInside) lo = mid;
                else hi = mid;
            }
            return lo + (hi - lo) * .5;
        }

        Point Sample(double source, double remaining)
        {
            var authored = source == edge.From.Second ? edge.From : source == end ? edge.To : null;
            double center, width;
            if (authored is not null)
            {
                center = authored.Position + authored.Width * .5 + _motion.PositionOffset(authored, now);
                width = authored.Width;
            }
            else
            {
                var path = edge.Path.V2Evaluator!.EvaluateRuntime(edge.Path.V2BpmTimeline!.RuntimeBarAt(source));
                center = path.Center + _motion.PositionOffset(edge.From, now, source);
                width = path.Width;
            }
            return new(_geometry.PositionAt(edge.From.Track, center, (float)remaining),
                GameplayVisualMapper.LinkHalfFor(edge.From.Type, edge.From.Track, width), remaining);
        }

        void Tessellate(double a, Point pa, double b, Point pb, int depth)
        {
            if (depth < 5)
            {
                var middle = a + (b - a) * .5;
                if (middle > a && middle < b)
                {
                    var pm = Sample(middle, Math.Max(0, Distance(middle)));
                    if (((pa.Center + pb.Center) * .5f).DistanceSquaredTo(pm.Center) > 4f ||
                        Math.Abs((pa.Half + pb.Half) * .5f - pm.Half) > 1f)
                    {
                        Tessellate(a, pa, middle, pm, depth + 1);
                        Tessellate(middle, pm, b, pb, depth + 1);
                        return;
                    }
                }
            }
            var isCenter = edge.From.Track == Track.Center;
            var depthA = isCenter ? pa.Center.Y : pa.Center.X;
            var depthB = isCenter ? pb.Center.Y : pb.Center.X;
            if (depthA == depthB || !pa.Center.IsFinite() || !pb.Center.IsFinite() ||
                !float.IsFinite(pa.Half) || !float.IsFinite(pb.Half)) return;
            var isHold = edge.Path.Kind == SustainKind.Hold;
            var nearest = (float)Math.Min(pa.Remaining, pb.Remaining);
            var proximity = 1f - Mathf.Clamp(nearest / SideLeadPx, 0f, 1f);
            var fade = isCenter ? TopFadeAlpha(Math.Max(depthA, depthB)) : 1f;
            var fillColor = LinkColorFor(edge.From);
            var fillAlpha = !isCenter && isHold ? Mathf.Lerp(0.08f, 0.28f, proximity) : fillColor.A * fade;
            var outlineAlpha = !isHold ? 0f : isCenter ? 0.9f * fade : Mathf.Lerp(0.25f, 0.9f, proximity);
            if (fillAlpha <= 0f && outlineAlpha <= 0f) return;
            var face = ribbon.Add();
            GameplayVisualMapper.WriteLinkPolygon(edge.From.Track, pa.Center, pb.Center, pa.Half, pb.Half, face.Polygon);
            face.SourceStart = a;
            face.SourceEnd = b;
            face.Fill = new(fillColor, fillAlpha);
            face.Outline = new(NoteVisualSpec.Hold, outlineAlpha);
            face.CapStart = a == edge.From.Second && edge.From.V2Metadata?.IsShapeSample != true;
            face.CapEnd = b == end && edge.To.V2Metadata?.IsShapeSample != true;
        }
    }
}
