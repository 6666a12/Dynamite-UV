using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DynamiteUniverse.Shared.Chart.V2;

/// <summary>Durable undo journal. A package-side manifest is untrusted until its exact bytes match
/// the independently persisted local receipt for this absolute destination and random transaction.
/// Every live move is non-overwriting. Slot names are derived from an index, never from disk data.
/// The sole commit point is an atomic rename of the independent, user-private receipt. Moving,
/// copying or deleting a package-side journal cannot invent or undo that decision.</summary>
internal static class WriterTransaction
{
    private const int MaxManifest = 16 * 1024 * 1024;
    internal const string JournalSuffix = ".dynamite-universe-journal";
    private const string Prepared = "prepared.json", Retired = "retired.json";
    private sealed record Manifest(int Version, string Target, string Id, string Before, string After,
        WriterChange[] Changes, string[] AddedDirectories);
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    internal static string? TestRegistry { get; set; }
    internal static Action<string, string>? Checkpoint { get; set; }
    internal static string Store
    {
        get
        {
            if (TestRegistry is { } isolated) return Path.GetFullPath(isolated);
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            if (!Path.IsPathFullyQualified(profile)) throw new IOException("No private local application-data directory is available.");
            return Path.Combine(profile, "DynamiteUniverse", "PackageWriter-v1");
        }
    }
    private static string Journal(string root) => root + JournalSuffix;
    private static string Work(string root, string id) => root + ".dynamite-universe-tx-" + id;
    private static string Ticket(string root, string id, bool settled = false) =>
        Path.Combine(Store, WriterFiles.Key(root) + "." + id + (settled ? ".done" : ".ticket"));

    private static void Settle(string root, string id, string hash)
    {
        var pending = Ticket(root, id); var done = Ticket(root, id, settled: true);
        if (Encoding.ASCII.GetString(WriterFiles.ReadBounded(pending, 64)) != hash || WriterFiles.Attributes(done) is not null)
            throw new IOException("Invalid pending transaction receipt; not committing.");
        WriterAtomicMove.Move(pending, done); // COMMIT (or fully restored/never started). No package data move follows.
    }
    private static string SlotName(int i, bool original) => (original ? "old-" : "new-") + i.ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
    private static string Slot(string work, int i, bool original) => WriterFiles.Resolve(work, SlotName(i, original));

    internal static void CheckLocation(string root)
    {
        if (WriterFiles.Same(root, Store) || WriterFiles.Below(root, Store) || WriterFiles.Below(Store, root))
            throw new IOException("A package must not overlap the private writer receipt directory.");
        WriterFiles.CheckChain(Store);
        if (!OperatingSystem.IsWindows() && WriterFiles.Attributes(Store) is not null &&
            (File.GetUnixFileMode(Store) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
            throw new IOException("The local writer receipt directory must not be writable by other users.");
    }

    private static void EnsureStore()
    {
        WriterFiles.CheckChain(Store);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(Store);
        else Directory.CreateDirectory(Store, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        WriterFiles.RequireDirectory(Store);
    }

    private static void DurableControl(string path, string value, bool overwrite)
    {
        EnsureStore();
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        var bytes = Encoding.ASCII.GetBytes(value);
        WriterFiles.WriteNew(temp, bytes);
        try { WriterAtomicMove.Move(temp, path, replacePrivateControl: overwrite); }
        finally { WriterFiles.DeleteVerified(temp, WriterFiles.Hash(bytes)); }
    }

    internal static string? ReadEpoch(string root)
    {
        CheckLocation(root);
        var path = Path.Combine(Store, WriterFiles.Key(root) + ".epoch");
        if (!WriterFiles.Regular(path)) return null;
        var value = Encoding.ASCII.GetString(WriterFiles.ReadBounded(path, 32));
        if (!WriterFiles.IsId(value)) throw new IOException("Invalid private package destruction epoch.");
        return value;
    }

    internal static string? Publish(string root, WriterPlan plan, WriterScratch scratch, List<string> warnings, string? epoch, CancellationToken token, Action? beginPublication)
    {
        var before = plan.Before.Generation();
        var after = plan.After.Generation();
        if (plan.Changes.Count == 0)
        {
            Checkpoint?.Invoke("before-compare", "");
            if (WriterTree.Capture(root, cancellationToken: token).Generation() != before) throw WriterFiles.Conflict(root);
            token.ThrowIfCancellationRequested();
            beginPublication?.Invoke();
            return epoch;
        }
        var id = Guid.NewGuid().ToString("N");
        var manifest = new Manifest(1, WriterFiles.Key(root), id, before, after, [.. plan.Changes],
            [.. plan.After.Dirs.Except(plan.Before.Dirs).Order(StringComparer.Ordinal)]);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, Json);
        if (bytes.Length > MaxManifest) throw new IOException("Package change list exceeds the supported journal size.");
        var hash = WriterFiles.Hash(bytes);
        var work = Work(root, id);
        if (WriterFiles.Attributes(work) is not null) throw new IOException("Transaction directory is already occupied.");
        Directory.CreateDirectory(work);
        bool active = false, registered = false;
        try
        {
            for (var i = 0; i < manifest.Changes.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var change = manifest.Changes[i];
                if (change.After is null) continue;
                WriterFiles.MoveVerified(WriterFiles.Resolve(scratch.Root, change.Path), Slot(work, i, false), change.After);
                scratch.ForgetFile(change.Path);
            }
            scratch.Dispose(); // All published bytes are now in verified slots; leave no sparse staging tree across a crash.
            WriterFiles.WriteNew(WriterFiles.Resolve(work, Prepared), bytes);
            DurableControl(Ticket(root, id), hash, overwrite: false);
            registered = true;
            Checkpoint?.Invoke("before-compare", "");
            if (WriterTree.Capture(root, cancellationToken: token).Generation() != before) throw WriterFiles.Conflict(root);
            token.ThrowIfCancellationRequested();
            beginPublication?.Invoke();
            if (plan.DestroysMedia)
            {
                // A failure/crash after this point may conservatively invalidate older recovery
                // drafts. There must never be a committed destruction with the old epoch visible.
                DurableControl(Path.Combine(Store, WriterFiles.Key(root) + ".epoch"), id, overwrite: true);
                epoch = id;
            }
            WriterAtomicMove.Move(WriterFiles.Resolve(work, Prepared), Journal(root));
            active = true;
            Checkpoint?.Invoke("prepared", "");
            foreach (var dir in manifest.AddedDirectories)
            {
                var path = WriterFiles.Resolve(root, dir);
                if (WriterFiles.Attributes(path) is not null) throw WriterFiles.Conflict(path);
                Directory.CreateDirectory(path);
            }
            for (var i = 0; i < manifest.Changes.Length; i++)
            {
                var c = manifest.Changes[i];
                var live = WriterFiles.Resolve(root, c.Path);
                if (c.Before is not null) WriterFiles.MoveVerified(live, Slot(work, i, true), c.Before);
                Checkpoint?.Invoke("backed-up", c.Path);
                V2PackageWriter.PublicationInterceptor?.Invoke(c.Path);
                if (c.After is not null) WriterFiles.MoveVerified(Slot(work, i, false), live, c.After);
                Checkpoint?.Invoke("installed", c.Path);
            }
            Checkpoint?.Invoke("before-commit", "");
            if (WriterTree.Capture(root).Generation() != after) throw WriterFiles.Conflict(root);
            if (WriterFiles.Fingerprint(Journal(root)) != hash) throw new IOException("Active transaction manifest changed.");
            Settle(root, id, hash);
            active = false;
        }
        catch (Exception cause)
        {
            if (active)
            {
                try
                {
                    var live = ReadAuthorized(root, Journal(root), id);
                    if (live.Settled) throw new IOException("An already settled transaction cannot be rolled back.");
                    Rollback(root, live.Data, live.Hash);
                }
                catch (Exception rollback)
                { throw new AggregateException("Save interrupted; recovery refused or could not finish. Journal and backups preserved.", cause, rollback); }
            }
            else if (!registered)
            {
                // No durable journal was installed. Only clean our own known, hash-matched files.
                TryClean(() => Cleanup(root, manifest, hash, Prepared, registered: false), warnings);
            }
            else Settle(root, id, hash); // We never installed the journal or moved any live package file.
            if (registered) CleanTickets(root, warnings);
            throw;
        }
        TryClean(() => { Checkpoint?.Invoke("committed", ""); CleanSettled(root, id, hash); }, warnings);
        return epoch;
    }

    internal static void Recover(string root, List<string> warnings)
    {
        CheckLocation(root);
        if (WriterFiles.Regular(Journal(root)))
        {
            var live = ReadAuthorized(root, Journal(root));
            if (!live.Settled) Rollback(root, live.Data, live.Hash);
            // A settled receipt authorizes cleanup only, even if the journal is still at its
            // pre-commit name (e.g. termination immediately after the commit rename).
        }
        CleanTickets(root, warnings);
    }

    private static (Manifest Data, string Hash, bool Settled) ReadAuthorized(string root, string path, string? expectedId = null)
    {
        var bytes = WriterFiles.ReadBounded(path, MaxManifest);
        var hash = WriterFiles.Hash(bytes);
        Manifest data;
        try { data = JsonSerializer.Deserialize<Manifest>(bytes, Json) ?? throw new JsonException(); }
        catch (JsonException e) { throw new IOException("Invalid package transaction manifest. Nothing was restored.", e); }
        if (data.Version != 1 || data.Target != WriterFiles.Key(root) || !WriterFiles.IsId(data.Id) ||
            (expectedId is not null && data.Id != expectedId)) throw new IOException("Transaction identity does not match this package.");
        var pending = Ticket(root, data.Id); var done = Ticket(root, data.Id, settled: true);
        var settled = WriterFiles.Regular(done);
        if (WriterFiles.Regular(pending) == settled || Encoding.ASCII.GetString(WriterFiles.ReadBounded(settled ? done : pending, 64)) != hash)
            throw new IOException("Unregistered or modified package transaction. Nothing was restored.");
        if (!WriterFiles.IsHash(data.Before) || !WriterFiles.IsHash(data.After) || data.Before == data.After ||
            data.Changes is not { Length: > 0 } || data.AddedDirectories is null) throw new IOException("Invalid transaction generations.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var newParents = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in data.Changes)
        {
            if (c is null || c.Before == c.After || (c.Before is not null && !WriterFiles.IsHash(c.Before)) ||
                (c.After is not null && !WriterFiles.IsHash(c.After))) throw new IOException("Invalid transaction fingerprint.");
            WriterFiles.ValidateRelative(c.Path);
            if (!paths.Add(c.Path)) throw new IOException("Duplicate transaction path.");
            if (c.After is not null) newParents.UnionWith(WriterTree.Parents(c.Path));
        }
        foreach (var dir in data.AddedDirectories)
            if (!newParents.Contains(dir) || !paths.Add(dir)) throw new IOException("Invalid transaction directory.");
        return (data, hash, settled);
    }

    private static Dictionary<string, string> Slots(string root, Manifest m, string hash, string? marker)
    {
        var work = Work(root, m.Id);
        var allowed = new Dictionary<string, string>(StringComparer.Ordinal);
        if (marker is not null) allowed.Add(marker, hash);
        for (var i = 0; i < m.Changes.Length; i++)
        {
            if (m.Changes[i].Before is { } old) allowed.Add(SlotName(i, true), old);
            if (m.Changes[i].After is { } next) allowed.Add(SlotName(i, false), next);
        }
        var present = WriterTree.Capture(work);
        if (present.Dirs.Count != 0 || present.Files.Any(p => allowed.GetValueOrDefault(p.Key) != p.Value))
            throw new IOException("Transaction contains an unknown file or altered backup; refusing to use or clean it.");
        return present.Files;
    }

    private enum Progress { Original, BackedUp, Installed }
    private static void Rollback(string root, Manifest m, string hash)
    {
        var work = Work(root, m.Id);
        // Validate ALL artifacts and ALL live paths before modifying even one. A missing target
        // is only a valid backup window if the old *and* unpublished new bytes are in their slots.
        var slots = Slots(root, m, hash, marker: null);
        var current = WriterTree.Capture(root);
        var oldTree = current.Copy(); var newTree = current.Copy();
        var states = new Progress[m.Changes.Length];
        for (var i = 0; i < m.Changes.Length; i++)
        {
            var c = m.Changes[i];
            var live = current.Files.GetValueOrDefault(c.Path);
            var old = slots.GetValueOrDefault(SlotName(i, true));
            var next = slots.GetValueOrDefault(SlotName(i, false));
            if (live == c.Before && old is null && next == c.After) states[i] = Progress.Original;
            else if (c.Before is not null && live is null && old == c.Before && next == c.After) states[i] = Progress.BackedUp;
            else if (c.After is not null && live == c.After && old == c.Before && next is null) states[i] = Progress.Installed;
            else throw WriterFiles.Conflict(c.Path);
            if (c.Before is null) oldTree.Files.Remove(c.Path); else oldTree.Files[c.Path] = c.Before;
            if (c.After is null) newTree.Files.Remove(c.Path); else newTree.Files[c.Path] = c.After;
        }
        oldTree.Dirs.ExceptWith(m.AddedDirectories);
        newTree.Dirs.UnionWith(m.AddedDirectories);
        if (oldTree.Generation() != m.Before || newTree.Generation() != m.After) throw WriterFiles.Conflict(root);

        for (var i = m.Changes.Length - 1; i >= 0; i--)
        {
            if (states[i] == Progress.Original) continue;
            var c = m.Changes[i]; var live = WriterFiles.Resolve(root, c.Path);
            if (states[i] == Progress.Installed)
                WriterFiles.MoveVerified(live, Slot(work, i, false), c.After!);
            if (c.Before is not null) WriterFiles.MoveVerified(Slot(work, i, true), live, c.Before);
        }
        foreach (var dir in m.AddedDirectories.OrderByDescending(d => d.Length))
        {
            var path = WriterFiles.Resolve(root, dir);
            if (WriterFiles.Attributes(path) is not null) Directory.Delete(path, recursive: false);
        }
        if (WriterTree.Capture(root).Generation() != m.Before || WriterFiles.Fingerprint(Journal(root)) != hash)
            throw WriterFiles.Conflict(root);
        Settle(root, m.Id, hash); // Old generation has been durably restored. Cleanup is retryable.
    }

    private static void CleanTickets(string root, List<string> warnings)
    {
        if (WriterFiles.Attributes(Store) is null) return;
        WriterFiles.RequireDirectory(Store);
        var prefix = WriterFiles.Key(root) + ".";
        foreach (var suffix in new[] { ".ticket", ".done" })
        foreach (var ticket in Directory.GetFiles(Store, prefix + "*" + suffix))
        {
            var name = Path.GetFileName(ticket);
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(suffix, StringComparison.Ordinal))
                throw new IOException("Unrecognized local transaction receipt name.");
            var id = name[prefix.Length..^suffix.Length];
            if (!WriterFiles.IsId(id)) throw new IOException("Invalid local transaction receipt ID.");
            var hash = Encoding.ASCII.GetString(WriterFiles.ReadBounded(ticket, 64));
            if (!WriterFiles.IsHash(hash)) throw new IOException("Damaged local transaction receipt.");
            if (suffix == ".done") { TryClean(() => CleanSettled(root, id, hash), warnings); continue; }

            // Any live journal was handled above. A pending ticket without one can ONLY be a
            // prepared-but-not-started save. Prove that ALL original files and ALL staged slots
            // are intact before discarding anything. A forged retire/missing backup is NOT proof.
            var work = Work(root, id);
            var prepared = WriterFiles.Resolve(work, Prepared);
            if (!WriterFiles.Regular(prepared)) throw new IOException("Unsettled package transaction is missing its live journal. Evidence preserved.");
            var m = ReadAuthorized(root, prepared, id).Data;
            var slots = Slots(root, m, hash, Prepared);
            if (WriterTree.Capture(root).Generation() != m.Before || m.Changes.Where((c, i) =>
                slots.ContainsKey(SlotName(i, true)) || slots.GetValueOrDefault(SlotName(i, false)) != c.After).Any())
                throw WriterFiles.Conflict(root);
            Settle(root, id, hash);
        }
    }

    private static void CleanSettled(string root, string id, string hash)
    {
        var ticket = Ticket(root, id, settled: true);
        var work = Work(root, id);
        WriterFiles.CheckChain(work);
        if (WriterFiles.Regular(Journal(root)) && WriterFiles.Fingerprint(Journal(root)) == hash)
        {
            // Check once again that the decision is settled AND that this is really its journal.
            if (!ReadAuthorized(root, Journal(root), id).Settled) throw new IOException("Refusing cleanup of an unsettled journal.");
            WriterFiles.MoveVerified(Journal(root), WriterFiles.Resolve(work, Retired), hash);
        }
        if (WriterFiles.Attributes(work) is null) { DeleteTicket(ticket, hash); return; }
        WriterFiles.RequireDirectory(work);
        var marker = WriterFiles.Regular(WriterFiles.Resolve(work, Retired)) ? Retired : Prepared;
        var path = WriterFiles.Resolve(work, marker);
        if (WriterFiles.Regular(path))
        {
            var result = ReadAuthorized(root, path, id);
            if (!result.Settled || result.Hash != hash) throw new IOException("Unrecognized settled transaction artifacts.");
            Cleanup(root, result.Data, hash, marker, registered: true);
            return;
        }
        // Crash during the final two cleanup steps: the authenticated index was removed last.
        if (Directory.EnumerateFileSystemEntries(work).Any()) throw new IOException("Settled transaction is missing its cleanup index; private artifacts preserved.");
        Directory.Delete(work, recursive: false);
        DeleteTicket(ticket, hash);
    }

    private static void DeleteTicket(string ticket, string hash) =>
        WriterFiles.DeleteVerified(ticket, WriterFiles.Hash(Encoding.ASCII.GetBytes(hash)));

    private static void Cleanup(string root, Manifest m, string hash, string marker, bool registered)
    {
        var work = Work(root, m.Id);
        var slots = Slots(root, m, hash, marker);
        Checkpoint?.Invoke("cleanup", "");
        // Remove the index last: an interrupted cleanup still has an authenticated allowlist.
        foreach (var (path, expected) in slots.Where(p => p.Key != marker))
            WriterFiles.DeleteVerified(WriterFiles.Resolve(work, path), expected);
        WriterFiles.DeleteVerified(WriterFiles.Resolve(work, marker), hash);
        Directory.Delete(work, recursive: false);
        if (registered) DeleteTicket(Ticket(root, m.Id, settled: true), hash);
    }
    private static void TryClean(Action action, List<string> warnings)
    { try { action(); } catch (Exception e) { warnings.Add("Package transaction cleanup pending: " + e.Message); } }
}
