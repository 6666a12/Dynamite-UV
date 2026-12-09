using System.Text.Json.Nodes;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

public enum EditorConflictResolution { Merge, ReloadDisk }
public enum EditorReviewedSave { Overwrite, SaveCopy }

/// <summary>Opaque one-generation consent token. Cannot be applied to another window or a newer edit.</summary>
public sealed class EditorDiskReview
{
    internal EditorDiskReview(EditorDocument document, long version, EditorDiskBaseline before, EditorDiskBaseline disk,
        IReadOnlyList<string> changes) => (Document, Version, Before, Disk, ChangedPaths) = (document, version, before, disk, changes);
    internal EditorDocument Document { get; }
    internal long Version { get; }
    internal EditorDiskBaseline Before { get; }
    internal EditorDiskBaseline Disk { get; }
    public IReadOnlyList<string> ChangedPaths { get; }
}

public sealed class EditorDiskChangedException(EditorDiskReview review) : IOException(
    "磁盘内容已变更；未覆盖。 / The package changed on disk; nothing was overwritten.")
{ public EditorDiskReview Review { get; } = review; }

/// <summary>Three-way merge of canonical v2 values, never line-merging JSON, audio or author files.</summary>
internal static class EditorPackageMerge
{
    internal static EditorPackageImage Resolve(EditorPackageImage before, EditorPackageImage mine, EditorPackageImage disk, bool overwrite)
    {
        if (before.Pack.FormatVersion != mine.Pack.FormatVersion || mine.Pack.FormatVersion != disk.Pack.FormatVersion)
            throw Conflict("谱包主版本已更改，请重新打开 / Major chart format changed; reopen the package");
        var b = Tree(before); var m = Tree(mine); var d = Tree(disk);
        JsonObject merged;
        if (overwrite)
        {
            // Only this window's original authoring scope can be overwritten. A difficulty first discovered on disk
            // is not an implicit deletion (nor an available destination for a different local difficulty).
            merged = m;
            var entries = merged["meta"]!["charts"]!.AsArray();
            foreach (var row in d["meta"]!["charts"]!.AsArray())
            {
                var id = row!["id"]!.GetValue<string>();
                if (before.Charts.ContainsKey(id)) continue;
                if (mine.Charts.ContainsKey(id)) throw Conflict("charts/" + id + " (both added)");
                entries.Add(row.DeepClone()); merged["data"]![id] = d["data"]![id]!.DeepClone();
            }
        }
        else merged = Combine(b, m, d, "")!.AsObject();
        // A new difficulty from either side must keep its resolved recording/preview, not just its chart JSON.
        // Pin an inherited value if the merged package default differs. v2 cannot express an explicit null preview.
        var meta = merged["meta"]!;
        foreach (var node in meta["charts"]!.AsArray())
        {
            var row = node!.AsObject(); var id = row["id"]!.GetValue<string>();
            var ours = mine.Charts.ContainsKey(id); var theirs = disk.Charts.ContainsKey(id);
            if (before.Charts.ContainsKey(id) || ours == theirs) continue;
            var owner = ours ? mine : disk; var sourceMeta = ours ? m["meta"]! : d["meta"]!;
            var original = owner.Pack.Charts.Single(e => e.Id == id);
            if (original.Audio is null && !JsonNode.DeepEquals(meta["audio"], sourceMeta["audio"])) row["audio"] = owner.Pack.ResolveAudio(original);
            if (original.Preview is null && !JsonNode.DeepEquals(meta["preview"], sourceMeta["preview"]))
                row["preview"] = sourceMeta["preview"]?.DeepClone() ?? throw Conflict("charts/" + id + "/preview");
        }
        // Re-decode: independently legal edits can introduce a duplicate ID/slot, invalid curve, missing reference, etc.
        var pack = V2JsonDecoder.DecodePack(meta.ToJsonString());
        var knownFiles = before.Pack.Charts.Select(e => e.File).ToHashSet(StringComparer.Ordinal);
        var retained = pack.Charts.ToDictionary(e => e.File, e => e.Id, StringComparer.Ordinal);
        foreach (var e in disk.Pack.Charts)
            if (!knownFiles.Contains(e.File) && (!retained.TryGetValue(e.File, out var id) || id != e.Id))
                throw Conflict(e.File + " (new disk path; merge or reload before moving this chart)");
        var charts = pack.Charts.ToDictionary(e => e.Id, e => V2JsonDecoder.DecodeChart(
            merged["data"]![e.Id]?.ToJsonString() ?? throw Conflict("charts/" + e.Id), e.File, false), StringComparer.Ordinal);
        V2PackageValidator.Validate(pack, new() { Editable = true, LoadChart = e => charts[e.Id] });
        return new(pack, charts);
    }

    private static JsonObject Tree(EditorPackageImage image)
    {
        var data = new JsonObject();
        foreach (var (id, chart) in image.Charts) data.Add(id, JsonNode.Parse(V2JsonEncoder.EncodeChart(chart, false)));
        return new JsonObject { ["meta"] = JsonNode.Parse(V2JsonEncoder.EncodePack(image.Pack)), ["data"] = data };
    }

    private static JsonNode? Combine(JsonNode? b, JsonNode? m, JsonNode? d, string path)
    {
        if (JsonNode.DeepEquals(m, d) || JsonNode.DeepEquals(d, b)) return m?.DeepClone();
        if (JsonNode.DeepEquals(m, b)) return d?.DeepClone();
        // Different additions to the same identity, deletion vs edit and competing changes to an atomic value need a human.
        if (b is JsonObject bo && m is JsonObject mo && d is JsonObject od && !path.EndsWith("/time", StringComparison.Ordinal))
        {
            var obj = new JsonObject();
            foreach (var key in bo.Select(x => x.Key).Union(mo.Select(x => x.Key)).Union(od.Select(x => x.Key)))
                if (Combine(bo[key], mo[key], od[key], path + "/" + key) is { } value) obj.Add(key, value);
            return obj;
        }
        if (b is JsonArray ba && m is JsonArray ma && d is JsonArray da)
        {
            var field = path[(path.LastIndexOf('/') + 1)..];
            if (field is "charts" or "notesLeft" or "notesCenter" or "notesRight" or "bpms" or "scrollSpeeds" or "nodes")
                return MergeList(ba, ma, da, path, field);
        }
        throw Conflict(path);
    }

    private static JsonArray MergeList(JsonArray b, JsonArray m, JsonArray d, string path, string field)
    {
        string Key(JsonNode? n) => field is "bpms" or "scrollSpeeds" ? n!["time"]!.ToJsonString() : n!["id"]!.GetValue<string>();
        var before = b.ToDictionary(Key); var mine = m.ToDictionary(Key); var disk = d.ToDictionary(Key);
        var result = new Dictionary<string,JsonNode>(StringComparer.Ordinal);
        foreach (var key in before.Keys.Union(mine.Keys).Union(disk.Keys))
            if (Combine(before.GetValueOrDefault(key), mine.GetValueOrDefault(key), disk.GetValueOrDefault(key), path + "/" + key) is { } item)
                result.Add(key, item);
        if (field != "charts")
        {
            static ExactBarTime Time(JsonNode n) => new(n["time"]!["bar"]!.GetValue<long>(),
                n["time"]!["numerator"]!.GetValue<long>(), n["time"]!["denominator"]!.GetValue<long>());
            return new JsonArray(result.OrderBy(kv => Time(kv.Value)).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).ToArray());
        }
        // Preserve difficulty order, including insertion positions. Contradictory reorders are not a tie to break silently.
        var common = before.Keys.Intersect(mine.Keys).Intersect(disk.Keys).ToHashSet();
        var mineOrder = mine.Keys.Where(common.Contains); var diskOrder = disk.Keys.Where(common.Contains);
        var baseOrder = before.Keys.Where(common.Contains); var reordered = !mineOrder.SequenceEqual(baseOrder);
        if (reordered && !diskOrder.SequenceEqual(baseOrder) && !diskOrder.SequenceEqual(mineOrder)) throw Conflict(path + "/@order");
        var order = (reordered ? mine : disk).Keys.Where(result.ContainsKey).ToList();
        var previous = -1;
        foreach (var key in (reordered ? disk : mine).Keys.Where(result.ContainsKey))
        {
            var at = order.IndexOf(key);
            if (at < 0) order.Insert(++previous, key); else previous = at;
        }
        return new JsonArray(order.Select(key => result[key]).ToArray());
    }

    internal static IOException Conflict(string path) => new($"不能自动合并 / Merge conflict: {path}");
}
