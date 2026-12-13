using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor;

/// <summary>Converts real stage hits to one canonical authoring target. A group contains
/// parent notes only; a single path handle keeps its own source ID as well as its parent.</summary>
internal sealed record StageSelection(string[] Sources, string Primary, string[] Parents, string? Node)
{
    public string Parent => Parents.Length == 0 ? "" : Node is null ? Primary : Parents[0];

    public static StageSelection Pick(V2RuntimeAdapterResult chart, HashSet<int> selected,
        int hit, bool toggle, bool path, EditorAuthoredScene? scene = null)
    {
        if (scene is not null)
        {
            var source = scene.Source(hit)!;
            var head = scene.Find(hit)!;
            if (!toggle && path && head.Note.Id != source)
            {
                selected.Clear();
                selected.Add(hit);
                return new([source], source, [head.Note.Id], source);
            }
            return PickParent(chart, selected, head.Points[0].RuntimeId, toggle, scene);
        }
        var target = chart.RuntimeChart.AllNotes.Single(n => n.Id == hit).V2Metadata!;
        if (!toggle && path && target.IsPathNode && !target.IsShapeSample)
        {
            selected.Clear();
            selected.Add(hit);
            return new([target.SourceId], target.SourceId, [target.ParentSourceId], target.SourceId);
        }
        return PickParent(chart, selected, chart.RuntimeIdsBySourceId[target.ParentSourceId], toggle, null);
    }

    private static StageSelection PickParent(V2RuntimeAdapterResult chart, HashSet<int> selected, int parent,
        bool toggle, EditorAuthoredScene? scene)
    {
        if (toggle) NormalizeParents(chart, selected, scene);
        else selected.Clear();
        if (!toggle || !selected.Remove(parent)) selected.Add(parent);
        return Snapshot(chart, selected, parent, scene);
    }

    public static StageSelection Box(V2RuntimeAdapterResult chart, HashSet<int> selected, IReadOnlySet<int> ids,
        EditorAuthoredScene? scene = null)
    {
        selected.Clear();
        selected.UnionWith(ids);
        NormalizeParents(chart, selected, scene);
        return Snapshot(chart, selected, -1, scene);
    }

    private static void NormalizeParents(V2RuntimeAdapterResult chart, HashSet<int> selected, EditorAuthoredScene? scene)
    {
        var parents = scene is not null ? selected.Select(id => scene.Find(id)!.Points[0].RuntimeId).ToArray()
            : chart.RuntimeChart.AllNotes.Where(n => selected.Contains(n.Id))
            .Select(n => chart.RuntimeIdsBySourceId[n.V2Metadata!.ParentSourceId]).ToArray();
        selected.Clear();
        selected.UnionWith(parents);
    }

    private static StageSelection Snapshot(V2RuntimeAdapterResult chart, HashSet<int> selected, int preferred,
        EditorAuthoredScene? scene)
    {
        string Source(int id) => scene is null ? chart.SourceIdsByRuntimeId[id] : scene.Source(id)!;
        var ids = selected.Select(Source).Order(StringComparer.Ordinal).ToArray();
        var primary = selected.Contains(preferred) ? Source(preferred) : ids.FirstOrDefault() ?? "";
        return new(ids, primary, ids, null);
    }
}
