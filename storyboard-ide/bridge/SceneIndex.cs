using DynamiteUniverse.Shared.Storyboard;

namespace StoryboardIde.Bridge;

// Index the compiled placement, not a particular sampled frame. Each clip owns one
// subtree across its repeats. Two placements of one fragment have distinct keys.
internal sealed class SceneIndex
{
    internal sealed record Track(string Name, int Keys);
    internal sealed record Entry(string Id, string Kind, int Parent, int Order, int Line, int Column,
        double From, double Until, int Repeats, string? Fragment, string? Asset, List<Track> Tracks);

    private readonly Dictionary<(string? Clip, string Id), int> indices = [];
    public SortedSet<double> Keyframes { get; } = [];
    public List<Entry> Nodes { get; } = [];

    public int IndexOf(StoryboardDrawItem item) => indices[(item.Instance?.ClipId, item.Id)];

    public SceneIndex(StoryboardDocument document, StoryboardSampler sampler, double end)
    {
        foreach (var windows in sampler.InspectionHud)
            foreach (var cue in windows ?? [])
            {
                Collect(cue.Opacity, cue.Window.Moments);
                Collect(cue.Tint, cue.Window.Moments);
            }
        var roots = sampler.InspectionRoots;
        for (var i = 0; i < roots.Length; i++)
        {
            var root = roots[i];
            CollectNode(root.Node, root.Moments);
            Visit(document.Roots[i], root.Node, -1, null, root.Moments, root.Moments, 0, end, 1);
        }
    }

    private void Collect(SamplerKey[]? keys, SamplerTimeTable moments)
    {
        if (keys != null) foreach (var key in keys) Keyframes.Add(moments[key.Index].Seconds);
    }

    private void CollectNode(SamplerNode node, SamplerTimeTable moments)
    {
        if (node.Windows is { } windows)
        {
            foreach (var window in windows)
                foreach (var child in node.Children) CollectNode(child, window.Moments);
            return;
        }
        foreach (var track in node.Tracks) Collect(track, moments);
        if (node.Path is { } path) foreach (var key in path) Keyframes.Add(moments[key.Index].Seconds);
        if (node.ClipRect?.Tracks is { } clip) foreach (var track in clip) Collect(track, moments);
        if (node.Stage is { } stage)
            foreach (var curves in stage.Curves) foreach (var curve in curves) Collect(curve.Keys, moments);
        foreach (var child in node.Children) CollectNode(child, moments);
    }

    private void Visit(SceneNode source, SamplerNode node, int parent, string? placement,
        SamplerTimeTable first, SamplerTimeTable last, double from, double until, int repeats)
    {
        var index = Nodes.Count;
        if (node.Windows is { Length: > 0 } windows)
        {
            first = windows[0].Moments;
            last = windows[^1].Moments;
            from = Math.Max(from, windows[0].From);
            until = Math.Min(until, windows[^1].Until);
            repeats = windows.Length;
            if (node.PlacesFragment) placement = node.Id;
        }
        else if (node.Emitter is { } emitter)
        {
            from = Math.Max(from, emitter.ContinuousCount > 0 ? emitter.Origin.Seconds : emitter.Bursts[0].Origin.Seconds);
            until = Math.Min(until, emitter.PlaybackEndSeconds);
        }
        else if (node.First >= 0)
        {
            from = Math.Max(from, first[node.First].Seconds);
            until = Math.Min(until, last[node.Last].Seconds);
        }
        if (node.Stage != null || node.Kind is not (NodeKind.Group or NodeKind.Clip)) indices.Add((placement, node.Id), index);
        var tracks = new List<Track>();
        for (var i = 0; i < node.Tracks.Length; i++)
            if (node.Tracks[i] is { } keys) tracks.Add(new(((Property)i).ToString(), keys.Length));
        if (node.Path is { } path) tracks.Add(new("Path", path.Length));
        if (node.Frames is { } frames) tracks.Add(new("Sequence", frames.Frames.Length));
        if (node.ClipRect?.Tracks is { } clip)
            for (var i = 0; i < clip.Length; i++)
                if (clip[i] is { } keys) tracks.Add(new("Clip." + (ClipProperty)i, keys.Length));
        Nodes.Add(new(node.Id, node.Kind.ToString(), parent, source.Order, source.Point.Line, source.Point.Column,
            from, until, repeats, source.Fragment?.Id, source.ImageId, tracks));
        var children = source.Fragment?.Children ?? source.Children;
        for (var i = 0; i < children.Length; i++)
            Visit(children[i], node.Children[i], index, placement, first, last, from, until, repeats);
    }
}
