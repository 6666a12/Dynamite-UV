namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Scene checks that do not require textures or a chart timeline.</summary>
internal static class StoryboardScenePreflight
{
    internal static HashSet<StoryboardFragment> CheckExpansion(StoryboardDocument document)
    {
        var used = new HashSet<StoryboardFragment>();
        long expandedNodes = 0;
        if (document.Fragments.Length > 0)
            foreach (var root in document.Roots) Visit(root, 1);
        return used;

        void Visit(SceneNode node, int depth)
        {
            if (node.Fragment is { } fragment)
            {
                used.Add(fragment);
                expandedNodes += (long)fragment.BodyNodeCount * node.Repeat!.Value.Count;
                var problem = depth + fragment.SceneDepth > StoryboardLimits.MaxDepth
                    ? "Placed fragment exceeds the combined scene depth limit."
                    : expandedNodes > StoryboardLimits.MaxExpandedFragmentNodes
                        ? "Expanded fragment body node limit exceeded." : null;
                if (problem is null) return;
                var error = new StoryboardError("UVSB002", node.Point, node.Id, problem);
                error.AddFragmentContext(fragment.Id, node.Id);
                throw error;
            }
            foreach (var child in node.Children) Visit(child, depth + 1);
        }
    }

    internal static void CheckAuthoredGeometry(StoryboardDocument document, HashSet<StoryboardFragment> placed)
    {
        foreach (var root in document.Roots) Visit(root, new(1, 0));
        foreach (var fragment in document.Fragments)
        {
            if (placed.Contains(fragment)) continue;
            VisitFragment(fragment, new(1, 0), null);
        }
    }

    private static void Visit(SceneNode node, StoryboardGeometryBounds parent)
    {
        if (node.Fragment is { } fragment)
        {
            VisitFragment(fragment, parent, node.Id);
            return;
        }
        if (node.Kind == NodeKind.Clip)
        {
            foreach (var child in node.Children) Visit(child, parent);
            return;
        }
        var world = parent.IncludeTransform(node);
        if (node.ClipRect is { } rect) world.CheckClip(node, rect);
        if (node.Kind is NodeKind.Rect or NodeKind.Ellipse) world.Check(node, node.Size.X, node.Size.Y);
        foreach (var child in node.Children) Visit(child, world);
    }

    private static void VisitFragment(StoryboardFragment fragment, StoryboardGeometryBounds parent, string? clipId)
    {
        try { foreach (var child in fragment.Children) Visit(child, parent); }
        catch (StoryboardError error)
        {
            error.AddFragmentContext(fragment.Id, clipId);
            throw;
        }
    }
}
