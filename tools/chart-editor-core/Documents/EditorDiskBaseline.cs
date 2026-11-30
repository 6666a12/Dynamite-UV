using System.Security.Cryptography;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Detached semantic input; no mutable EditorDocument travels to the I/O worker.</summary>
internal sealed record EditorPackageImage(V2Pack Pack, IReadOnlyDictionary<string, V2Chart> Charts)
{
    internal static EditorPackageImage Snapshot(EditorDocument doc) => new(doc.BuildPackSnapshot(), doc.BuildAllChartSnapshots());
    internal static IEnumerable<string> Media(V2Pack pack) => pack.Charts.Select(c => c.Audio)
        .Append(pack.Audio).Append(pack.Cover).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
}

/// <summary>What this session actually read or committed. Never reconstructed by treating today's disk as yesterday's.</summary>
internal sealed record EditorDiskBaseline(string Directory, string Generation, EditorPackageImage Image,
    IReadOnlyDictionary<string, string> MediaHashes, byte[]? StoryboardIndex, string? StoryboardError, string? DestructionEpoch)
{
    internal static Action<string, string?>? ReadCheckpointForTest { get; set; }

    internal static EditorDiskBaseline Capture(string directory) => V2PackageWriter.ReadRecovered(directory, Capture);

    private static EditorDiskBaseline Capture(V2PackageReadSnapshot snapshot)
    {
        var root = snapshot.Directory;
        ReadCheckpointForTest?.Invoke(root, null);
        var image = EditorPackageRepository.ReadImage(snapshot);
        // Open adopts recording/cover references, not media buffers. Use the streamed tree hashes
        // as their identities rather than fingerprinting the same paths in another disk version.
        var hashes = EditorPackageImage.Media(image.Pack).ToDictionary(p => p,
            p => snapshot.GetFileHash(p) ?? throw new FileNotFoundException("Missing package media.", p),
            StringComparer.OrdinalIgnoreCase);
        byte[]? index = null; string? error = null;
        const string binding = StoryboardAttachmentIndex.SourceName;
        // Only absence in the captured tree is an empty index. A directory, an unreadable
        // file or an oversized index is not permission to replace it.
        if (snapshot.HasDirectory(binding)) error = "Storyboard index is not a regular file";
        else if (snapshot.GetFileHash(binding) is not null)
        {
            try
            {
                byte[] bytes;
                using (var stream = File.OpenRead(V2PackageWriter.ResolveRegularFile(root, binding)))
                {
                    var length = stream.Length;
                    if (length > StoryboardAttachmentIndex.MaxIndexBytes) throw new IOException("Storyboard index exceeds 64 KiB");
                    bytes = new byte[(int)length]; stream.ReadExactly(bytes);
                    if (stream.ReadByte() != -1) throw Changed(binding);
                }
                VerifyBytes(snapshot, binding, bytes);
                index = bytes;
            }
            catch (Exception e) when (e is not V2PackageGenerationConflictException && (e is IOException or UnauthorizedAccessException))
            { error = e.Message; }
        }
        return new(root, snapshot.Generation, image, hashes, index, error, snapshot.DestructionEpoch);
    }

    internal static void VerifyBytes(V2PackageReadSnapshot snapshot, string relative, byte[] bytes)
    {
        ReadCheckpointForTest?.Invoke(snapshot.Directory, relative);
        if (!string.Equals(snapshot.GetFileHash(relative), Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.OrdinalIgnoreCase))
            throw Changed(relative);
    }

    internal static V2PackageGenerationConflictException Changed(string relative) =>
        new($"读取期间谱面包发生变化，请重试。 / The package changed while reading; retry: {relative}");

    internal EditorDocument OpenDocument(EditorPackageImage? live = null)
    {
        var data = live ?? Image;
        var doc = EditorDocument.FromPackage(Directory, data.Pack, data.Charts, Image.Pack.FormatMinor);
        doc.LoadStoryboardIndex(StoryboardIndex, StoryboardError);
        doc.LoadAuthorMediaBaseline(MediaHashes, Image.Pack);
        return doc;
    }

    internal static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal IReadOnlyList<string> ChangesSince(EditorDiskBaseline earlier)
    {
        var changes = new List<string>();
        if (!V2JsonEncoder.EncodePack(Image.Pack).AsSpan().SequenceEqual(V2JsonEncoder.EncodePack(earlier.Image.Pack))) changes.Add("meta.json");
        foreach (var id in Image.Charts.Keys.Union(earlier.Image.Charts.Keys, StringComparer.Ordinal))
            if (!Image.Charts.TryGetValue(id, out var now) || !earlier.Image.Charts.TryGetValue(id, out var old) ||
                !V2JsonEncoder.EncodeChart(now, false).AsSpan().SequenceEqual(V2JsonEncoder.EncodeChart(old, false))) changes.Add("chart: " + id);
        foreach (var path in MediaHashes.Keys.Union(earlier.MediaHashes.Keys, StringComparer.OrdinalIgnoreCase))
            if (!MediaHashes.TryGetValue(path, out var now) || !earlier.MediaHashes.TryGetValue(path, out var old) ||
                !string.Equals(now, old, StringComparison.OrdinalIgnoreCase)) changes.Add(path);
        if (!(StoryboardIndex ?? []).AsSpan().SequenceEqual(earlier.StoryboardIndex ?? []) ||
            (StoryboardIndex is null) != (earlier.StoryboardIndex is null) || StoryboardError != earlier.StoryboardError) changes.Add("storyboard/index.json");
        if (DestructionEpoch != earlier.DestructionEpoch) changes.Add("永久删除 / permanent removal");
        return changes;
    }
}
