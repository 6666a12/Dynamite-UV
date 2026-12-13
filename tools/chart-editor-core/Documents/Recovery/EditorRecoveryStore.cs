using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DynamiteUniverse.Shared.Chart.V2;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ChartEditorTests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DynaMakerUv.Editor.Shell")]

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>User-private session slots. A lease, not a PID, timestamp or stale-lock timeout, decides ownership.</summary>
public sealed class EditorRecoveryStore(string userDirectory)
{
    private readonly string _root = Path.Combine(RecoveryFiles.LocalPath(userDirectory), "author-recovery-v1");
    internal string Root => _root;

    /// <summary>Call before Open and every Save/Save As. Neither side may contain the other: a writer may copy unknown attachments.</summary>
    public void CheckPackagePath(string directory)
    {
        var package = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        static bool Contains(string parent, string child)
        {
            var relative = Path.GetRelativePath(parent, child);
            return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }
        if (Contains(package, _root) || Contains(_root, package))
            throw new InvalidOperationException("A package and the private recovery directory must not overlap. / 谱包不能与私有恢复目录重叠。");
    }

    public IReadOnlyList<Guid> Sessions()
    {
        RecoveryFiles.NoLinks(_root);
        if (!Directory.Exists(_root)) return [];
        RecoveryFiles.PrivateRoot(_root, create: false);
        return Directory.EnumerateDirectories(_root).Select(Path.GetFileName)
            .Select(n => Guid.TryParseExact(n, "N", out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).ToArray();
    }

    internal EditorRecoveryLease Create()
    {
        RecoveryFiles.PrivateRoot(_root, create: true);
        var key = Key(create: true);
        var id = Guid.NewGuid();
        var dir = Path.Combine(_root, id.ToString("N"));
        RecoveryFiles.NoLinks(dir);
        Directory.CreateDirectory(dir);
        var handle = File.Open(RecoveryFiles.DataFile(dir, "owner.lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var epoch = Guid.NewGuid();
            RecoveryFiles.AtomicWrite(dir, "scope", ScopeRecord(id, epoch, key!), replace: false);
            return new(id, dir, handle, key, epoch);
        }
        catch { handle.Dispose(); throw; }
    }

    public EditorRecoveryLease? TryClaim(Guid id)
    {
        RecoveryFiles.NoLinks(_root);
        if (!Directory.Exists(_root)) return null;
        RecoveryFiles.PrivateRoot(_root, create: false);
        var dir = Path.Combine(_root, id.ToString("N"));
        var path = RecoveryFiles.DataFile(dir, "owner.lock");
        FileStream handle;
        try { handle = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; } // Active (also in another process), removed, or creation has not finished.
        try
        {
            var key = Key(create: false);
            var scope = ReadScope(dir, id, key);
            var lease = new EditorRecoveryLease(id, dir, handle, key, scope);
            if (scope == Guid.Empty) { lease.Discard(); lease.Dispose(); return null; }
            return lease;
        }
        catch { handle.Dispose(); throw; }
    }

    internal static byte[] ScopeRecord(Guid id, Guid scope, byte[] key) => Encoding.ASCII.GetBytes(scope.ToString("N") + ":" +
        RecoveryFiles.Seal(key, Encoding.ASCII.GetBytes($"scope:{id:N}:{scope:N}")));

    private static Guid? ReadScope(string dir, Guid id, byte[]? key)
    {
        // A missing/corrupt scope must never allow an old epoch to become current through fallback.
        try
        {
            var bytes = RecoveryFiles.Read(RecoveryFiles.DataFile(dir, "scope"), 100);
            var data = Encoding.ASCII.GetString(bytes);
            if (data == Guid.Empty.ToString("N")) return Guid.Empty; // A tombstone confers no read capability.
            return data.Length == 97 && key is not null && Guid.TryParseExact(data[..32], "N", out var scope) &&
                bytes.AsSpan().SequenceEqual(ScopeRecord(id, scope, key)) ? scope : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { return null; }
    }

    private byte[]? Key(bool create)
    {
        const string main = "local-origin.key", spare = "local-origin-spare.key";
        byte[]? ReadKey(string name)
        {
            var path = RecoveryFiles.DataFile(_root, name);
            if (!File.Exists(path)) return null;
            try
            {
                var bytes = RecoveryFiles.Read(path, 64);
                return bytes.Length == 64 && SHA256.HashData(bytes.AsSpan(0, 32)).AsSpan().SequenceEqual(bytes.AsSpan(32)) ? bytes[..32] : null;
            }
            catch (InvalidDataException) { return null; }
        }
        var first = ReadKey(main); var second = ReadKey(spare);
        if (first is not null && second is not null && !first.AsSpan().SequenceEqual(second))
            throw new InvalidDataException("Recovery origin keys disagree; no external origin was trusted.");
        if (!create || (first is not null && second is not null)) return first ?? second;
        // Serialize only initial setup/repair; live editing slots stay locked independently. A racing creator retries on the next timer.
        using var setup = File.Open(RecoveryFiles.DataFile(_root, "key-setup.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        first = ReadKey(main); second = ReadKey(spare);
        var key = first ?? second;
        if (key is null && (File.Exists(Path.Combine(_root, main)) || File.Exists(Path.Combine(_root, spare))))
            throw new InvalidDataException("Both local origin keys are damaged; existing recovery data was not overwritten.");
        key ??= RandomNumberGenerator.GetBytes(32);
        byte[] record = [.. key, .. SHA256.HashData(key)];
        if (first is null) RecoveryFiles.AtomicWrite(_root, main, record, replace: true);
        if (second is null) RecoveryFiles.AtomicWrite(_root, spare, record, replace: true);
        return key;
    }
}

public sealed class EditorRecoveryLease : IDisposable
{
    internal static Action<string>? CheckpointForTest { get; set; } // Pure filesystem crash-boundary fixture; never set by the host.
    private readonly string _dir;
    private readonly FileStream _handle;
    private readonly byte[]? _key;
    private readonly object _publication = new(), _worker = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly RecoveryMediaCache _media;
    private readonly HashSet<string> _pins = new(StringComparer.Ordinal); // Restored media may still be needed by live undo/redo.
    private Guid? _epoch;
    private long _serial;
    private bool _disposed, _discarded;
    private (string Name, RecoveryMedia[] Media)? _previous;
    public Guid Id { get; }
    internal string DirectoryPath => _dir;
    internal EditorRecoveryLease(Guid id, string directory, FileStream handle, byte[]? key, Guid? epoch)
    {
        Id = id; _dir = directory; _handle = handle; _key = key; _epoch = epoch; _media = new(_dir);
        foreach (var name in Graphs())
            if (RecoveryFiles.GraphName(name, out _, out var serial, out _)) _serial = Math.Max(_serial, serial);
    }

    private string[] Graphs() => Directory.EnumerateFiles(_dir).Select(p => Path.GetFileName(p))
        .Where(n => RecoveryFiles.GraphName(n, out var epoch, out _, out _) && epoch == _epoch)
        .OrderDescending(StringComparer.Ordinal).ToArray(); // Fixed-width serial; ignores all unpublished parts, other scopes and foreign files.

    internal (Guid Epoch, long Serial) Reserve()
    {
        lock (_publication)
        {
            ObjectDisposedException.ThrowIf(_disposed || _discarded, this);
            return (_epoch ?? throw new InvalidDataException("Unreadable recovery scope."), checked(++_serial));
        }
    }

    internal bool Write(RecoveryCapture capture, (Guid Epoch, long Serial) reserved, CancellationToken token)
    {
        lock (_worker)
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
            token = cancellation.Token;
            token.ThrowIfCancellationRequested();
            lock (_publication) if (_disposed || _epoch != reserved.Epoch) return false;
            EnsureCurrentOrigin(capture.Origin);
            RecoveryPathRules.CheckPackPaths(capture.Pack);
            var newBlobs = new List<string>();
            var committed = false;
            var part = RecoveryFiles.DataFile(_dir, "part-" + Guid.NewGuid().ToString("N"));
            try
            {
                var media = _media.Freeze(capture, newBlobs, token);
                var bytes = RecoveryGraph.Encode(capture, Id, reserved.Epoch, reserved.Serial, media);
                var name = RecoveryFiles.GraphName(reserved.Epoch, reserved.Serial, RecoveryFiles.Seal(_key!, bytes));
                // Write/flush the sizable file outside the short publication lock. A discard/save can fence it during IO.
                using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { output.Write(bytes); output.Flush(flushToDisk: true); }
                token.ThrowIfCancellationRequested();
                CheckpointForTest?.Invoke("prepared");
                (string Name, RecoveryMedia[] Media)? previous;
                lock (_publication)
                {
                    if (_disposed || _discarded || _epoch != reserved.Epoch) return false;
                    File.Move(part, RecoveryFiles.DataFile(_dir, name)); // Single commit point; older graph still exists.
                    committed = true;
                    CheckpointForTest?.Invoke("published");
                    previous = _previous;
                    _previous = (name, media);
                }
                Prune(name, media, previous);
                return true;
            }
            finally
            {
                RecoveryFiles.TryDelete(part);
                if (!committed)
                    foreach (var path in newBlobs) if (!_pins.Contains(Path.GetFileName(path))) RecoveryFiles.TryDelete(path);
            }
        }
    }

    private void Prune(string current, RecoveryMedia[] media, (string Name, RecoveryMedia[] Media)? previous)
    {
        var keep = new HashSet<string>(_pins, StringComparer.Ordinal) { current };
        foreach (var m in media) keep.Add(RecoveryFiles.BlobName(m.Hash, m.Slot));
        if (previous is { } p)
        {
            keep.Add(p.Name);
            foreach (var m in p.Media) keep.Add(RecoveryFiles.BlobName(m.Hash, m.Slot));
        }
        try
        {
            foreach (var path in Directory.EnumerateFiles(_dir))
                if (Path.GetFileName(path) is { } name && RecoveryFiles.OwnedDataName(name) && !keep.Contains(name)) RecoveryFiles.TryDelete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // Already committed; try again later.
    }

    /// <summary>Call on a worker while holding this claim. No media outside the slot is resolved or opened.</summary>
    public EditorRecoveryCandidate? Inspect(CancellationToken token = default)
    {
        lock (_worker)
        {
            ObjectDisposedException.ThrowIf(_disposed || _discarded, this);
            if (_epoch is not Guid epoch || _key is null) return new(this, null, null, "Invalid recovery scope or local origin key.");
            var names = Graphs();
            if (names.Length == 0)
            {
                // Only explicitly committed names count. If one has a damaged name don't silently erase evidence.
                if (Directory.EnumerateFiles(_dir, $"g-{epoch:N}-*.draft").Any()) return new(this, null, null, "Unreadable recovery generation.");
                return null;
            }
            string? problem = null;
            var verified = new HashSet<string>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var graph = RecoveryGraph.Read(_dir, name, Id, epoch, _key);
                    // The foreign source path is never read from unsigned JSON. It can only identify a local writer epoch,
                    // never an input media file, an output target, an author executable, or a directory to copy/delete.
                    try { EnsureCurrentOrigin(graph.Origin); }
                    catch (Exception ex) when (IsDataError(ex)) { return new(this, null, graph, "Source deletion generation cannot be confirmed; this older draft cannot be restored."); }
                    var (pack, charts) = graph.Decode();
                    RecoveryPathRules.CheckPackPaths(pack);
                    foreach (var m in graph.Media)
                    {
                        var blob = RecoveryFiles.BlobName(m.Hash, m.Slot);
                        var path = RecoveryFiles.DataFile(_dir, blob);
                        if (new FileInfo(path).Length != m.Length || (!verified.Contains(blob) && !RecoveryMediaCache.Verify(path, m.Hash, m.Length, token)))
                            throw new InvalidDataException("Recovery media checksum mismatch.");
                        verified.Add(blob);
                    }
                    var draft = RecoveryDraftFactory.Create(graph, pack, charts, _dir);
                    _previous = (name, graph.Media); // On the next publication keep this complete fallback, not a damaged newer file.
                    foreach (var m in graph.Media)
                    {
                        _pins.Add(RecoveryFiles.BlobName(m.Hash, m.Slot));
                        _media.RegisterVerified(m, draft.Document.PendingResourceRevision(m.Slot));
                    }
                    return new(this, draft, graph, previous: problem is not null);
                }
                catch (Exception ex) when (IsDataError(ex)) { problem = "No intact recovery graph and media set is available."; }
            }
            return new(this, null, null, problem);
        }
    }

    internal void ConfirmRestore(EditorRecoveryCandidate candidate)
    {
        lock (_publication)
        {
            if (_disposed || _discarded || !ReferenceEquals(candidate.Lease, this) || !candidate.CanRestore || candidate.Graph?.Epoch != _epoch)
                throw new InvalidOperationException("The recovery choice is no longer current.");
            EnsureCurrentOrigin(candidate.Origin); // The prompt may have remained open while another window committed a deletion.
        }
    }

    internal static void EnsureCurrentOrigin(EditorRecoveryOrigin? origin)
    {
        if (origin is null) return;
        RecoveryFiles.NoLinks(origin.Directory);
        if (V2PackageWriter.GetDestructionEpoch(origin.Directory) != origin.DestructionEpoch)
            throw new InvalidDataException("A permanent deletion fence has superseded this draft. Save your current work as a new package if needed.");
    }

    private static bool IsDataError(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException or
        FormatException or JsonException or InvalidOperationException or ArgumentException or OverflowException or KeyNotFoundException;

    // Change one small mandatory scope pointer. Even if cleanup fails or the process dies, a scanner never
    // considers files from an earlier scope or a writer which reserved its serial before this operation.
    internal void Fence()
    {
        lock (_publication)
        {
            ObjectDisposedException.ThrowIf(_disposed || _discarded, this);
            var next = Guid.NewGuid();
            RecoveryFiles.AtomicWrite(_dir, "scope", EditorRecoveryStore.ScopeRecord(Id, next, _key!), replace: true);
            _epoch = next; _previous = null;
        }
        // Logical retirement already succeeded. Reclaim old graphs and unpinned bytes now if no worker owns them;
        // otherwise its next publication/clean close will collect leftovers without interfering with active IO.
        if (Monitor.TryEnter(_worker))
        {
            try { if (_previous is null) Prune("", [], null); }
            finally { Monitor.Exit(_worker); }
        }
    }

    /// <summary>Durable discard only of this exclusively leased slot. Dispose after discard; ordinary Dispose means keep for later.</summary>
    public void Discard()
    {
        lock (_publication)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_discarded) return;
            if (_epoch != Guid.Empty) RecoveryFiles.AtomicWrite(_dir, "scope", Encoding.ASCII.GetBytes(Guid.Empty.ToString("N")), replace: true);
            _epoch = Guid.Empty; _discarded = true; _lifetime.Cancel();
        }
    }

    public void Dispose()
    {
        lock (_publication)
        {
            if (_disposed) return;
            _disposed = true; _lifetime.Cancel();
        }
        lock (_worker)
        {
            try
            {
                if (_discarded) foreach (var path in Directory.EnumerateFiles(_dir))
                    if (RecoveryFiles.OwnedDataName(Path.GetFileName(path))) RecoveryFiles.TryDelete(path);
            }
            finally { _handle.Dispose(); }
            if (!_discarded) return;
            // The retired ID is never reused. A racing opener can only see a tombstone/missing handle, not an editable slot.
            try
            {
                File.Delete(RecoveryFiles.DataFile(_dir, "owner.lock"));
                File.Delete(RecoveryFiles.DataFile(_dir, "scope"));
                Directory.Delete(_dir, recursive: false); // Never recursively erase an injected tree.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
