using System.Buffers;
using System.Security.Cryptography;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>One session's immutable content-addressed raw media. No external path is serialized in the media inventory.</summary>
internal sealed class RecoveryMediaCache(string directory)
{
    private sealed record Copy(string Hash, long Length, DateTime BlobTime, long ImportRevision);
    private readonly Dictionary<(string Path, string Slot), Copy> _sources = [];

    internal void RegisterVerified(RecoveryMedia media, long revision)
    {
        var file = new FileInfo(RecoveryFiles.DataFile(directory, RecoveryFiles.BlobName(media.Hash, media.Slot)));
        _sources[(file.FullName, media.Slot)] = new(media.Hash, media.Length, file.LastWriteTimeUtc, revision);
    }

    internal RecoveryMedia[] Freeze(RecoveryCapture capture, List<string> newBlobs, CancellationToken token)
    {
        var media = new List<RecoveryMedia>();
        long used = 0;
        foreach (var item in capture.Media)
        {
            token.ThrowIfCancellationRequested();
            var source = item.ImportedPath ?? (capture.PackageDirectory is { } root
                ? Path.Combine(root, item.Slot.Replace('/', Path.DirectorySeparatorChar))
                : throw new InvalidDataException($"Missing recovery media: {item.Slot}"));
            // Only live owner mappings can name an external file. Validate package references before combining.
            if (item.ImportedPath is null && !RecoveryPathRules.SafeSlot(item.Slot)) throw new InvalidDataException("Unsafe recovery media slot.");
            try
            {
                var result = Store(item, source, RecoveryFiles.MaxMediaBytes - used, newBlobs, token);
                used += result.Length;
                media.Add(result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Media not protected: {item.Slot}. Previous complete draft kept.", ex);
            }
        }
        return media.ToArray();
    }

    private RecoveryMedia Store(RecoveryInput item, string path, long remaining, List<string> newBlobs, CancellationToken token)
    {
        var source = RecoveryFiles.LocalPath(path);
        var cacheKey = (source, item.Slot);
        _sources.TryGetValue(cacheKey, out var old);
        var privateRelative = Path.GetRelativePath(Path.GetDirectoryName(directory)!, source);
        if (!Path.IsPathRooted(privateRelative) && privateRelative != ".." && !privateRelative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            (old is null || !RecoveryFiles.Paths.Equals(Path.GetDirectoryName(source), directory) ||
                !RecoveryFiles.Paths.Equals(Path.GetFileName(source), RecoveryFiles.BlobName(old.Hash, item.Slot))))
            throw new IOException("A picker path cannot access another recovery slot or its control files.");
        // Once an explicit selection has reached a completed capture, graph edits must not re-import a changed
        // source behind the author's back. The original can disappear, be replaced or become inaccessible.
        var expected = item.ExpectedHash ?? (old?.ImportRevision == item.ImportRevision ? old.Hash : null);
        if (old is not null && old.ImportRevision == item.ImportRevision && old.Length <= remaining && SameHash(old.Hash, expected!))
        {
            var cached = new FileInfo(RecoveryFiles.DataFile(directory, RecoveryFiles.BlobName(old.Hash, item.Slot)));
            if (cached.Exists && cached.Length == old.Length && cached.LastWriteTimeUtc == old.BlobTime)
                return new(item.Slot, old.Hash, old.Length);
        }
        RecoveryFiles.NoLinks(source);
        if (!File.Exists(source)) throw new FileNotFoundException("Missing raw recovery media.");
        var part = RecoveryFiles.DataFile(directory, "part-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
            var length = input.Length;
            if (length > remaining) throw new InvalidDataException("Recovery media size limit exceeded.");
            string hash;
            using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.SequentialScan))
            {
                hash = CopyAndHash(input, output, length, token);
                output.Flush(flushToDisk: true);
            }
            if (expected is not null && !SameHash(expected, hash))
                throw new IOException("Source bytes differ from this recording selection or the document's open/save baseline.");
            var target = RecoveryFiles.DataFile(directory, RecoveryFiles.BlobName(hash, item.Slot));
            // Existing blobs may have been corrupted. Never trust just the name/length on a cache miss.
            // Do not replace an intact blob: the restored live document may hold it open for playback.
            if (!File.Exists(target)) { File.Move(part, target); newBlobs.Add(target); }
            else if (!Verify(target, hash, length, token)) File.Move(part, target, overwrite: true);
            _sources[cacheKey] = new(hash, length, File.GetLastWriteTimeUtc(target), item.ImportRevision);
            return new(item.Slot, hash, length);
        }
        finally { RecoveryFiles.TryDelete(part); }
    }

    internal static bool Verify(string path, string expected, long length, CancellationToken token)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        return input.Length == length && SameHash(expected, CopyAndHash(input, null, length, token));
    }

    private static string CopyAndHash(Stream input, Stream? output, long length, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            while (length > 0)
            {
                token.ThrowIfCancellationRequested();
                var read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
                if (read == 0) throw new EndOfStreamException();
                output?.Write(buffer, 0, read);
                hash.AppendData(buffer, 0, read);
                length -= read;
            }
            if (input.ReadByte() >= 0) throw new IOException("Media changed during capture.");
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static bool SameHash(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}

internal static class RecoveryPathRules
{
    internal static bool SafeSlot(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 4096 || path.Contains('\\') || path.Contains(':') || path.Any(char.IsControl)) return false;
        foreach (var component in path.Split('/'))
        {
            if (component is "" or "." or ".." || component.EndsWith('.') || component.EndsWith(' ') ||
                component.IndexOfAny(['<', '>', '"', '|', '?', '*']) >= 0) return false;
            var stem = component.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            var alias = stem.LastIndexOf('~');
            if ((OperatingSystem.IsWindows() && alias >= 0 && alias + 1 < stem.Length && stem[(alias + 1)..].All(char.IsAsciiDigit)) ||
                stem is "CON" or "NUL" or "PRN" or "AUX" or "CONIN$" or "CONOUT$" ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                    (char.IsAsciiDigit(stem[3]) || stem[3] is '¹' or '²' or '³'))) return false;
        }
        return true;
    }

    internal static void CheckPackPaths(V2Pack pack)
    {
        if (!pack.Charts.All(c => SafeSlot(c.File)) || !RecoveryGraph.Slots(pack).All(SafeSlot))
            throw new InvalidDataException("Recovery graph contains an unsafe relative path.");
    }
}
