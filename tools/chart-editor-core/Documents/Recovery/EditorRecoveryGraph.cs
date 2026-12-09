using System.Text.Json;
using System.Text.Json.Serialization;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Provenance, not authority to write. A restored draft always starts without a package directory.</summary>
public sealed record EditorRecoveryOrigin(string Directory, string Generation, string? DestructionEpoch);

internal sealed record RecoveryInput(string Slot, string? ImportedPath, string? ExpectedHash, long ImportRevision);
internal sealed record RecoveryMedia(string Slot, string Hash, long Length);
internal sealed record RecoveryCapture(EditorRecoveryOrigin? Origin, long Version, string? PackageDirectory,
    string Selected, int Grid, bool Snap, V2Pack Pack, IReadOnlyDictionary<string, V2Chart> Charts, RecoveryInput[] Media);

// Only the authoring graph and its declared raw media are in scope. No control, command, assembly,
// serialized CLR type, executable, build instruction, undo history, or source-tree attachment is loaded.
internal sealed record RecoveryGraph(int Schema, Guid Session, Guid Epoch, long Serial, DateTimeOffset Captured,
    EditorRecoveryOrigin? Origin, long Version, string Selected, int Grid, bool Snap, byte[] Pack, byte[][] Charts, RecoveryMedia[] Media)
{
    private const int SchemaVersion = 1;
    private static readonly JsonSerializerOptions Json = new() { MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    internal static byte[] Encode(RecoveryCapture capture, Guid session, Guid epoch, long serial, RecoveryMedia[] media)
    {
        if (capture.Pack.Charts.Count > RecoveryFiles.MaxSlots) throw new InvalidDataException("Too many charts for recovery.");
        var pack = V2JsonEncoder.EncodePack(capture.Pack);
        var charts = new List<byte[]>();
        long size = pack.Length;
        foreach (var entry in capture.Pack.Charts)
        {
            // Authoring rules, not publication: no main judgement is required, even in a multi-chart package.
            var bytes = V2JsonEncoder.EncodeChart(capture.Charts[entry.Id], requireMainJudgement: false);
            size += bytes.Length;
            if (size > RecoveryFiles.MaxGraphBytes * 3L / 4) throw new InvalidDataException("Recovery graph exceeds its size limit.");
            charts.Add(bytes);
        }
        var graph = new RecoveryGraph(SchemaVersion, session, epoch, serial, DateTimeOffset.UtcNow, capture.Origin,
            capture.Version, capture.Selected, capture.Grid, capture.Snap, pack, charts.ToArray(), media);
        var result = JsonSerializer.SerializeToUtf8Bytes(graph, Json);
        if (result.Length > RecoveryFiles.MaxGraphBytes) throw new InvalidDataException("Recovery graph exceeds its size limit.");
        return result;
    }

    internal static RecoveryGraph Read(string directory, string name, Guid session, Guid epoch, byte[] key)
    {
        if (!RecoveryFiles.GraphName(name, out var encodedEpoch, out var serial, out var hash) || encodedEpoch != epoch)
            throw new InvalidDataException("Invalid recovery generation.");
        var bytes = RecoveryFiles.Read(RecoveryFiles.DataFile(directory, name), RecoveryFiles.MaxGraphBytes);
        if (RecoveryFiles.Seal(key, bytes) != hash) throw new InvalidDataException("Recovery graph checksum or local origin seal mismatch.");
        var graph = JsonSerializer.Deserialize<RecoveryGraph>(bytes, Json);
        if (graph is null || graph.Schema != SchemaVersion || graph.Session != session || graph.Epoch != epoch || graph.Serial != serial ||
            graph.Version < 0 || graph.Grid < 1 || string.IsNullOrEmpty(graph.Selected) || graph.Captured == default ||
            graph.Pack is null || graph.Charts is not { Length: > 0 and <= RecoveryFiles.MaxSlots } ||
            graph.Media is not { Length: > 0 and <= RecoveryFiles.MaxSlots + 2 }) throw new InvalidDataException("Invalid recovery header.");
        if (graph.Origin is { } o && (RecoveryFiles.LocalPath(o.Directory) != o.Directory || string.IsNullOrEmpty(o.Generation) ||
            o.Generation.Length > 512 || o.DestructionEpoch?.Length > 512)) throw new InvalidDataException("Invalid source baseline.");
        return graph;
    }

    internal (V2Pack Pack, Dictionary<string, V2Chart> Charts) Decode()
    {
        var pack = V2JsonDecoder.DecodePack(Pack, "draft metadata");
        if (pack.Charts.Count != Charts.Length || !pack.Charts.Any(c => c.Id == Selected)) throw new InvalidDataException("Recovery chart list differs from metadata.");
        var charts = new Dictionary<string, V2Chart>(StringComparer.Ordinal);
        for (var i = 0; i < Charts.Length; i++)
        {
            if (Charts[i] is null) throw new InvalidDataException("Missing recovery chart.");
            var entry = pack.Charts[i];
            var chart = V2JsonDecoder.DecodeChart(Charts[i], entry.Id, requireMainJudgement: false);
            if (entry.Id != chart.ChartId) throw new InvalidDataException("Recovery chart ID differs from metadata.");
            if (chart.FormatVersion != pack.FormatVersion || chart.FormatMinor > pack.FormatMinor) throw new InvalidDataException("Recovery metadata does not support its chart version.");
            charts.Add(chart.ChartId, chart);
        }
        var slots = Slots(pack).ToHashSet(StringComparer.Ordinal);
        long total = 0;
        foreach (var media in Media)
        {
            if (media is null || !slots.Remove(media.Slot) || !RecoveryFiles.Hash(media.Hash) || media.Length < 0 ||
                media.Length > RecoveryFiles.MaxMediaBytes - total) throw new InvalidDataException("Invalid recovery media inventory.");
            total += media.Length;
        }
        if (slots.Count != 0) throw new InvalidDataException("Incomplete recovery media inventory.");
        return (pack, charts);
    }

    internal static string[] Slots(V2Pack pack) => pack.Charts.Select(c => c.Audio).Prepend(pack.Cover).Prepend(pack.Audio)
        .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}

public sealed class EditorRecoveryCandidate
{
    internal EditorRecoveryCandidate(EditorRecoveryLease lease, EditorProjectDraft? draft, RecoveryGraph? graph,
        string? problem = null, bool previous = false)
    {
        Lease = lease; Draft = draft; Graph = graph; Problem = problem; UsedPrevious = previous;
    }
    internal EditorRecoveryLease Lease { get; }
    internal EditorProjectDraft? Draft { get; }
    internal RecoveryGraph? Graph { get; }
    public Guid SessionId => Lease.Id;
    public string? Title => Draft?.Document.Title;
    public DateTimeOffset? Captured => Graph?.Captured;
    public long? DocumentVersion => Graph?.Version;
    public EditorRecoveryOrigin? Origin => Graph?.Origin;
    public bool CanRestore => Draft is not null && Problem is null;
    public bool UsedPrevious { get; }
    public string? Problem { get; }
}

internal static class RecoveryDraftFactory
{
    internal static EditorProjectDraft Create(RecoveryGraph graph, V2Pack pack, Dictionary<string, V2Chart> charts, string directory)
    {
        var doc = EditorDocument.FromPackage(null, pack, charts); // Dirty, no overwrite target, fresh local IDs/history.
        doc.SelectChart(graph.Selected);
        doc.GridDivisor = graph.Grid;
        doc.SnapEnabled = graph.Snap;
        var mapped = graph.Media.ToDictionary(m => m.Slot,
            m => RecoveryFiles.DataFile(directory, RecoveryFiles.BlobName(m.Hash, m.Slot)), StringComparer.OrdinalIgnoreCase);
        foreach (var (slot, source) in mapped) doc.SetPendingResource(slot, source);
        var chart = doc.SelectedChart;
        var audio = pack.Audio ?? chart.Audio!;
        var cover = pack.Cover is null ? null : mapped[pack.Cover];
        var request = new EditorProjectDraftRequest(pack.Id, pack.Title, pack.Artist, chart.Id, chart.Difficulty, chart.DifficultyKey,
            chart.Level, chart.Unrated, chart.Charters[0], chart.Bpms[0].Bpm, chart.AudioOffsetSec, graph.Grid, mapped[audio], cover, pack.FormatVersion);
        return new EditorProjectDraft(request, doc, mapped[audio], cover, chart.File, audio, pack.Cover);
    }
}
