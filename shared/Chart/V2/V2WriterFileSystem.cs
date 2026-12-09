using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace DynamiteUniverse.Shared.Chart.V2;

/// <summary>The on-disk source no longer matches a baseline or a reachable transaction state.</summary>
public sealed class V2PackageGenerationConflictException(string message) : IOException(message);

/// <summary>Only ordinary, unaliased local paths can be targets. Never interpret a path from a
/// package/journal as an OS path until every component has been checked.</summary>
internal static class WriterFiles
{
    internal static string Root(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new IOException("Device paths are not supported by the package writer.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetDirectoryName(root) is null) throw new IOException("A filesystem root cannot be a package.");
        CheckChain(root);
        return root;
    }

    internal static StringComparison PathComparison => OperatingSystem.IsLinux()
        ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
    internal static bool Same(string a, string b) => a.Equals(b, PathComparison);
    internal static bool Below(string path, string root) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, PathComparison);
    internal static string Key(string root) => Hash(Encoding.UTF8.GetBytes(
        OperatingSystem.IsLinux() ? root : root.ToUpperInvariant()));
    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static bool IsHash(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= 'a' and <= 'f' or >= '0' and <= '9');
    internal static bool IsId(string? value) => value is { Length: 32 } &&
        Guid.TryParseExact(value, "N", out var id) && value == id.ToString("N");

    internal static void ValidateRelative(string relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Length > 4096 || relative.Contains('\\') ||
            relative.Split('/').Any(UnsafeComponent))
            throw new IOException($"Unsafe package-relative path: '{relative}'.");
    }

    private static bool UnsafeComponent(string s)
    {
        if (s.Length == 0 || s is "." or ".." || s.EndsWith('.') || s.EndsWith(' ') ||
            s.Any(c => c < 32 || "<>:\"|?*".Contains(c))) return true;
        var stem = s.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
             stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[3])) ||
            // DOS short-name spellings can identify an entirely different long filename.
            (OperatingSystem.IsWindows() && stem.LastIndexOf('~') is var t && t >= 0 &&
             t + 1 < stem.Length && stem[(t + 1)..].All(char.IsAsciiDigit));
    }

    internal static FileAttributes? Attributes(string path)
    {
        try
        {
            var attr = File.GetAttributes(path);
            if ((attr & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                throw new IOException($"Links, devices and reparse points are not allowed: {path}");
            return attr;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal static void CheckChain(string full)
    {
        var parent = Path.GetDirectoryName(full);
        if (parent is not null)
        {
            CheckChain(parent);
            if (OperatingSystem.IsWindows() && UnsafeComponent(Path.GetFileName(full)))
                throw new IOException($"Ambiguous Windows path component: {full}");
        }
        _ = Attributes(full);
    }

    internal static string Resolve(string root, string relative)
    {
        ValidateRelative(relative);
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        CheckChain(path);
        return path;
    }

    internal static void RequireDirectory(string path)
    {
        CheckChain(path);
        if (Attributes(path) is not { } a || !a.HasFlag(FileAttributes.Directory))
            throw new DirectoryNotFoundException($"Directory does not exist: {path}");
    }

    internal static bool Regular(string path)
    {
        CheckChain(path);
        return Attributes(path) switch
        {
            null => false,
            var a when a.Value.HasFlag(FileAttributes.Directory) => throw new IOException($"Expected a file, found a directory: {path}"),
            _ => true,
        };
    }

    internal static string? Fingerprint(string path, CancellationToken cancellationToken = default)
    {
        if (!Regular(path)) return null;
        using var input = File.OpenRead(path);
        if (!cancellationToken.CanBeCanceled) return Convert.ToHexStringLower(SHA256.HashData(input));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            int count;
            while ((count = input.Read(buffer)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                hash.AppendData(buffer.AsSpan(0, count));
            }
            cancellationToken.ThrowIfCancellationRequested();
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    internal static byte[] ReadBounded(string path, int max)
    {
        if (!Regular(path)) throw new FileNotFoundException("Expected a regular file.", path);
        using var input = File.OpenRead(path);
        if (input.Length > max) throw new IOException($"File exceeds writer limit: {path}");
        var bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw Conflict(path);
        return bytes;
    }

    internal static void WriteNew(string path, ReadOnlySpan<byte> bytes)
    {
        CheckChain(path);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    internal static V2PackageGenerationConflictException Conflict(string path) =>
        new($"Package changed outside this save. No conflicting file will be overwritten: {path}");

    // Move, don't unlink or overwrite. If an uncooperative writer swapped the source since its
    // hash check, the moved bytes still exist and we put them back without clobbering a successor.
    internal static void MoveVerified(string from, string to, string expected)
    {
        if (Fingerprint(from) != expected || Attributes(to) is not null) throw Conflict(from);
        CheckChain(to);
        WriterAtomicMove.Move(from, to);
        if (Fingerprint(to) == expected) return;
        CheckChain(from);
        if (Attributes(from) is null) WriterAtomicMove.Move(to, from);
        throw Conflict(from);
    }

    internal static void DeleteVerified(string path, string expected)
    {
        var actual = Fingerprint(path);
        if (actual is null) return;
        if (actual != expected) throw Conflict(path);
        File.Delete(path);
    }
}

/// <summary>Names and streaming file-content hashes; no timestamps or producer formatting in the identity.</summary>
internal sealed class WriterTree
{
    internal Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
    internal HashSet<string> Dirs { get; } = new(StringComparer.Ordinal);

    internal static WriterTree Capture(string root, bool hashFiles = true, CancellationToken cancellationToken = default)
    {
        WriterFiles.RequireDirectory(root);
        var tree = new WriterTree();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Visit(string path, string prefix)
        {
            WriterFiles.RequireDirectory(path);
            foreach (var entry in Directory.EnumerateFileSystemEntries(path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = prefix + Path.GetFileName(entry);
                WriterFiles.ValidateRelative(name);
                if (!names.Add(name)) throw new IOException($"Package has a case-insensitive path collision: {name}");
                var attr = WriterFiles.Attributes(entry) ?? throw WriterFiles.Conflict(entry);
                if (attr.HasFlag(FileAttributes.Directory)) { tree.Dirs.Add(name); Visit(entry, name + "/"); }
                else tree.Files.Add(name, hashFiles ? WriterFiles.Fingerprint(entry, cancellationToken) ?? throw WriterFiles.Conflict(entry) : "");
            }
        }
        Visit(root, "");
        return tree;
    }

    internal WriterTree Copy()
    {
        var copy = new WriterTree();
        foreach (var (key, value) in Files) copy.Files.Add(key, value);
        copy.Dirs.UnionWith(Dirs);
        return copy;
    }

    internal static IEnumerable<string> Parents(string relative)
    {
        for (var i = relative.IndexOf('/'); i >= 0; i = relative.IndexOf('/', i + 1)) yield return relative[..i];
    }

    internal string Generation()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Field(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            Span<byte> size = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(size, bytes.Length);
            hash.AppendData(size); hash.AppendData(bytes);
        }
        Field("DU writer tree v1");
        foreach (var dir in Dirs.Order(StringComparer.Ordinal)) { Field("d"); Field(dir); }
        foreach (var (name, value) in Files.OrderBy(x => x.Key, StringComparer.Ordinal))
        { Field("f"); Field(name); Field(value); }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}

/// <summary>OS-owned, cross-process lifetime. No persistent lock file to accidentally unlink while
/// another process has it open. All entrypoints are synchronous and own the mutex on one thread.</summary>
internal sealed class WriterLock : IDisposable
{
    [ThreadStatic] private static HashSet<string>? _owned;
    private readonly List<(string Key, Mutex Mutex)> _locks = [];
    internal static WriterLock Acquire(params string[] roots)
    {
        var lease = new WriterLock();
        try
        {
            foreach (var key in roots.Select(WriterFiles.Key).Distinct().Order(StringComparer.Ordinal))
            {
                _owned ??= new(StringComparer.Ordinal);
                if (_owned.Contains(key)) throw new IOException("Package writer/recovery callback cannot reenter its active transaction.");
                var mutex = new Mutex(false, (OperatingSystem.IsWindows() ? @"Global\" : "") + "DU.PackageWriter.v1." + key);
                try
                {
                    try { if (!mutex.WaitOne(0)) throw new IOException("Another process is reading or saving this package. Retry after it finishes."); }
                    catch (AbandonedMutexException) { /* Acquired; the persisted intent, not the dead owner, determines recovery. */ }
                    lease._locks.Add((key, mutex)); _owned.Add(key);
                }
                catch { mutex.Dispose(); throw; }
            }
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }
    public void Dispose()
    {
        for (var i = _locks.Count - 1; i >= 0; i--)
        {
            var (key, mutex) = _locks[i];
            _owned!.Remove(key); mutex.ReleaseMutex(); mutex.Dispose();
        }
        _locks.Clear();
    }
}

/// <summary>Short-lived sparse overlay. Cleanup only visits paths allocated by this instance;
/// an unexpected file in its directory is never a reason for a recursive delete.</summary>
internal sealed class WriterScratch : IDisposable
{
    internal string Root { get; }
    private readonly List<string> _warnings;
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dirs = new(StringComparer.Ordinal);
    private bool _published, _disposed;

    internal WriterScratch(string destination, List<string> warnings)
    {
        _warnings = warnings;
        Root = destination + ".dynamite-universe-staging-" + Guid.NewGuid().ToString("N");
        if (WriterFiles.Attributes(Root) is not null) throw new IOException("Staging directory already exists.");
        Directory.CreateDirectory(Root);
    }

    internal void DirectoryAt(string relative)
    {
        var path = WriterFiles.Resolve(Root, relative);
        Directory.CreateDirectory(path);
        _dirs.UnionWith(WriterTree.Parents(relative)); _dirs.Add(relative);
    }

    internal string Put(string relative, Action<FileStream> write)
    {
        foreach (var dir in WriterTree.Parents(relative)) DirectoryAt(dir);
        var path = WriterFiles.Resolve(Root, relative);
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            try { write(output); output.Flush(true); }
            finally { output.Position = 0; _files[relative] = Convert.ToHexStringLower(SHA256.HashData(output)); }
        }
        return _files[relative];
    }

    internal string Put(string relative, byte[] bytes) => Put(relative, stream => stream.Write(bytes));
    internal string Copy(string relative, string source, CancellationToken ct = default, Action<int>? guard = null) =>
        Put(relative, output =>
        {
            if (!WriterFiles.Regular(source)) throw new FileNotFoundException("Resource does not exist.", source);
            using var input = File.OpenRead(source);
            var buffer = new byte[128 * 1024];
            int n;
            while ((n = input.Read(buffer)) > 0)
            { ct.ThrowIfCancellationRequested(); guard?.Invoke(n); ct.ThrowIfCancellationRequested(); output.Write(buffer.AsSpan(0, n)); }
        });

    internal void ForgetFile(string relative) => _files.Remove(relative);
    internal bool Has(string relative) => _files.ContainsKey(relative);
    internal void Published() => _published = true;
    public void Dispose()
    {
        if (_published || _disposed) return;
        _disposed = true;
        foreach (var (name, hash) in _files)
            Try(() => WriterFiles.DeleteVerified(WriterFiles.Resolve(Root, name), hash));
        foreach (var name in _dirs.OrderByDescending(x => x.Length))
            Try(() => Directory.Delete(WriterFiles.Resolve(Root, name), recursive: false));
        Try(() => { WriterFiles.RequireDirectory(Root); Directory.Delete(Root, recursive: false); });
        void Try(Action action) { try { action(); } catch (Exception e) { _warnings.Add(e.Message); } }
    }
}
