using System.Security.Cryptography;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

public sealed record EditorOwnedAudioFile(string RelativePath, long Length, string Sha256);

/// <summary>Proof of on-disk ownership comes from one persisted pack, not the name of a file or
/// orphan detection. Only an explicit audio override with a single owner and no other role qualifies.</summary>
internal static class EditorOwnedAudio
{
    internal static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    internal readonly record struct SourceOwner(string Id, EditorEntityKey Key);

    internal static Dictionary<string, SourceOwner> ExclusiveOwners(V2Pack pack, IEnumerable<EditableChart> live)
    {
        var keys = live.ToDictionary(c => c.Id, c => c.Key, StringComparer.Ordinal);
        return ExclusiveSlots(pack).Where(p => keys.ContainsKey(p.Value)).ToDictionary(p => p.Key,
            p => new SourceOwner(p.Value, keys[p.Value]), StringComparer.Ordinal);
    }

    internal static Dictionary<string, string> ExclusiveSlots(V2Pack pack)
    {
        // Shared/alias checks are case-insensitive. The whitelist supplied to the writer, however,
        // must use the exact spelling declared on disk; an uncommitted case-only alias is not proof.
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var reserved = new HashSet<string>(pack.Charts.Select(c => c.File), Paths) { "meta.json" };
        if (pack.Audio is not null) reserved.Add(pack.Audio);
        if (pack.Cover is not null) reserved.Add(pack.Cover);
        foreach (var slots in pack.Charts.Where(c => c.Audio is not null).GroupBy(c => c.Audio!, Paths))
        {
            var path = slots.Key;
            if (slots.Count() != 1 || reserved.Contains(path) || path.StartsWith("storyboard/", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(path).ToLowerInvariant() is not (".wav" or ".mp3" or ".flac" or ".ogg")) continue;
            result.Add(path, slots.First().Id);
        }
        return result;
    }

    internal static Dictionary<string, string> ReadDiskOwners(string root)
    {
        // A reviewer needs the actual persisting file role, not merely the metadata seen at Open.
        // No scratch area or journal is created for this check. The writer still compares the full
        // source generation under its publication lock to close changes after this review.
        using var stream = Resolve(root, "meta.json").OpenRead();
        if (stream.Length is <= 0 or > 4 * 1024 * 1024) throw new IOException("Cannot verify ownership in a missing or oversized package header.");
        var bytes = new byte[checked((int)stream.Length)]; stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Package header changed during media removal review.");
        return ExclusiveSlots(V2JsonDecoder.DecodePack(bytes, "meta.json"));
    }

    internal static bool Referenced(EditorDocument doc, string path, EditableChart? except = null)
    {
        if (Paths.Equals(path, doc.Audio) || Paths.Equals(path, doc.Cover) ||
            doc.Charts.Any(c => Paths.Equals(path, c.File) || c != except && Paths.Equals(path, c.Audio))) return true;
        var absolute = doc.PackageDirectory is { } root ? Path.GetFullPath(Path.Combine(root, path)) : null;
        return doc.PendingResourceReplacements.Any(m => Paths.Equals(path, m.PackageRelativePath) || Paths.Equals(absolute, m.ExternalSourcePath));
    }

    internal static FileInfo Resolve(string root, string relative)
    {
        var file = new FileInfo(V2PackageWriter.ResolveRegularFile(root, relative));
        // ResolveRegularFile protects the leaf; a directory could have become a junction since Open.
        var boundary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        for (var parent = file.Directory; parent is not null; parent = parent.Parent)
        {
            if (parent.LinkTarget is not null || parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"Media directory is a link: {relative}");
            if (Paths.Equals(parent.FullName, boundary)) return file;
        }
        throw new IOException($"Media path leaves the open package: {relative}");
    }

    internal static void Verify(string root, EditorOwnedAudioFile expected)
    {
        using var stream = Resolve(root, expected.RelativePath).OpenRead();
        if (stream.Length != expected.Length || !Paths.Equals(Convert.ToHexString(SHA256.HashData(stream)), expected.Sha256))
            throw new IOException($"Recording changed: {expected.RelativePath}. Reopen the package and review deletion again.");
    }
}
