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
    internal static EditorDiskBaseline Capture(string directory)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        V2PackageWriter.Recover(root);
        var generation = V2PackageWriter.GetGeneration(root);
        var epoch = V2PackageWriter.GetDestructionEpoch(root);
        var image = EditorPackageRepository.ReadImage(root);
        var hashes = EditorPackageImage.Media(image.Pack).ToDictionary(p => p,
            p => HashFile(V2PackageWriter.ResolveRegularFile(root, p)), StringComparer.OrdinalIgnoreCase);
        byte[]? index = null; string? error = null;
        const string binding = StoryboardAttachmentIndex.SourceName;
        try
        {
            // Only absence is an empty index. Directories, denied reads and oversized indexes are not permission to replace it.
            var attributes = File.GetAttributes(Path.Combine(root, binding));
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("Storyboard index is not a regular file");
            using var stream = File.OpenRead(V2PackageWriter.ResolveRegularFile(root, binding));
            if (stream.Length > StoryboardAttachmentIndex.MaxIndexBytes) throw new IOException("Storyboard index exceeds 64 KiB");
            index = new byte[checked((int)stream.Length)]; stream.ReadExactly(index);
            if (stream.ReadByte() != -1) throw new IOException("Storyboard index changed while reading");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error = e.Message; }
        if (generation != V2PackageWriter.GetGeneration(root) || epoch != V2PackageWriter.GetDestructionEpoch(root))
            throw new IOException("读取期间谱面包发生变化，请重试。 / The package changed while reading; retry.");
        return new(root, generation, image, hashes, index, error, epoch);
    }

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
