using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Shared.Chart.V2;

/// <summary>The disk's old role, not the caller's proposed name, authorizes replacing an existing
/// file. Newly referenced media can be adopted without modifying the author's bytes.</summary>
internal sealed class WriterRoles
{
    internal enum Kind { Metadata, Chart, Audio, Cover }
    internal Dictionary<string, Kind> Paths { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> ChartIds { get; } = new(StringComparer.Ordinal);
    internal IEnumerable<string> Media => Paths.Where(p => IsMedia(p.Value)).Select(p => p.Key);
    internal static bool IsMedia(Kind role) => role is Kind.Audio or Kind.Cover;
    internal WriterRoles(V2Pack pack)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var directories = new HashSet<string>(StringComparer.Ordinal);
        void Add(string path, Kind kind)
        {
            WriterFiles.ValidateRelative(path);
            if (path.Equals(StoryboardAttachmentIndex.SourceName, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(StoryboardAttachmentIndex.SourceName + "/", StringComparison.OrdinalIgnoreCase))
                throw new IOException("The Storyboard binding index is not a chart or media slot.");
            foreach (var name in WriterTree.Parents(path).Append(path))
            {
                if (names.TryGetValue(name, out var old) && old != name) throw new IOException($"Ambiguous package path: {name}");
                names[name] = name;
            }
            foreach (var dir in WriterTree.Parents(path))
            {
                if (Paths.ContainsKey(dir)) throw new IOException($"File occupies a directory role: {dir}");
                directories.Add(dir);
            }
            if (directories.Contains(path) || (Paths.TryGetValue(path, out var prior) && !(kind == Kind.Audio && prior == kind)))
                throw new IOException($"Package file has overlapping roles: {path}");
            Paths[path] = kind;
        }
        Add("meta.json", Kind.Metadata);
        if (pack.Audio is { } audio) Add(audio, Kind.Audio);
        if (pack.Cover is { } cover) Add(cover, Kind.Cover);
        foreach (var entry in pack.Charts)
        {
            Add(entry.File, Kind.Chart); ChartIds.Add(entry.File, entry.Id);
            if (entry.Audio is { } file) Add(file, Kind.Audio);
        }
    }
}

internal sealed record WriterChange(string Path, string? Before, string? After);

/// <summary>A verified sparse overlay on one captured source tree. Its delta is the complete
/// publication allowlist. Unchanged files (including noncanonical JSON) are never replaced.</summary>
internal sealed class WriterPlan
{
    internal const string Index = StoryboardAttachmentIndex.SourceName;
    internal WriterTree Before { get; }
    internal WriterTree After { get; }
    internal List<WriterChange> Changes { get; } = [];
    internal bool DestroysMedia { get; private set; }
    internal WriterRoles Roles { get; }
    private readonly string _source;
    private readonly WriterScratch _scratch;

    internal WriterPlan(string source, WriterTree tree, WriterScratch scratch, V2PackageWriteRequest request, CancellationToken cancellationToken)
    {
        _source = source; _scratch = scratch; Before = tree; After = tree.Copy();
        var oldPack = V2JsonDecoder.DecodePack(ReadPinned("meta.json"), "meta.json");
        if (oldPack.FormatVersion != request.Pack.FormatVersion)
            throw new V2DiagnosticException("meta.json", "/formatVersion", "writing a different major version is not supported");
        var old = new WriterRoles(oldPack);
        Roles = new WriterRoles(request.Pack);
        var diskNames = tree.Dirs.Concat(tree.Files.Keys).ToDictionary(s => s, StringComparer.OrdinalIgnoreCase);
        foreach (var path in old.Paths.Keys.Concat(Roles.Paths.Keys))
        {
            foreach (var name in WriterTree.Parents(path).Append(path))
                if (diskNames.TryGetValue(name, out var disk) && name != disk)
                    throw new IOException($"Package path '{name}' does not match disk spelling '{disk}'.");
            if (tree.Dirs.Contains(path) || WriterTree.Parents(path).Any(tree.Files.ContainsKey))
                throw new IOException($"Package file and directory collide: {path}");
        }
        foreach (var (path, kind) in Roles.Paths)
        {
            if (old.Paths.TryGetValue(path, out var prior) && prior != kind)
                throw new IOException($"Cannot change the role of occupied package path '{path}' from {prior} to {kind}.");
            if (kind != WriterRoles.Kind.Chart || !tree.Files.ContainsKey(path)) continue;
            if (!old.ChartIds.TryGetValue(path, out var oldId)) throw Occupied(path);
            var newId = Roles.ChartIds[path];
            if (oldId != newId && (oldPack.Charts.Any(c => c.Id == newId) || request.Pack.Charts.Any(c => c.Id == oldId)))
                throw Occupied(path); // A chart ID may be renamed in place, not moved on top of another chart.
        }

        var packBytes = V2JsonEncoder.EncodePack(request.Pack);
        if (!V2JsonEncoder.EncodePack(oldPack).AsSpan().SequenceEqual(packBytes)) WriteBytes("meta.json", packBytes);
        foreach (var entry in oldPack.Charts)
        {
            var chart = V2JsonDecoder.DecodeChart(ReadPinned(entry.File), entry.File, requireMainJudgement: false);
            if (chart.FormatVersion != oldPack.FormatVersion)
                throw new V2DiagnosticException(entry.File, "/formatVersion", "source chart major version must match the package");
            if (chart.ChartId != entry.Id) throw Occupied(entry.File);
            if (!Roles.ChartIds.TryGetValue(entry.File, out var id)) { Change(entry.File, null); continue; }
            var bytes = V2JsonEncoder.EncodeChart(request.Charts[id], !request.Editable);
            if (!V2JsonEncoder.EncodeChart(chart, false).AsSpan().SequenceEqual(bytes)) WriteBytes(entry.File, bytes);
        }
        foreach (var entry in request.Pack.Charts.Where(c => !old.ChartIds.ContainsKey(c.File)))
            WriteBytes(entry.File, V2JsonEncoder.EncodeChart(request.Charts[entry.Id], !request.Editable));

        var removable = request.RemovableMedia?.ToHashSet(StringComparer.Ordinal);
        foreach (var relative in old.Media)
        {
            if (Roles.Paths.ContainsKey(relative) || !tree.Files.ContainsKey(relative) ||
                (removable is not null && !removable.Contains(relative))) continue;
            Change(relative, null);
            DestroysMedia |= removable is not null;
        }
        var mapped = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mapping in request.ExternalResources)
        {
            if (mapping is null || !Roles.Paths.TryGetValue(mapping.PackageRelativePath, out var kind) ||
                !WriterRoles.IsMedia(kind) || !mapped.Add(mapping.PackageRelativePath))
                throw new V2DiagnosticException("save-request", "/externalResources", "resource replacement requires a unique declared media slot");
            var name = mapping.PackageRelativePath;
            var path = Path.GetFullPath(mapping.ExternalSourcePath);
            if (!WriterFiles.Regular(path)) throw new V2DiagnosticException("save-request", "/externalResources/externalSourcePath", "missing external resource");
            var sourceHash = WriterFiles.Fingerprint(path, cancellationToken)!;
            if (tree.Files.TryGetValue(name, out var diskHash))
            {
                if (sourceHash == diskHash) continue; // Re-adopting identical retained bytes is not an overwrite.
                if (!old.Paths.ContainsKey(name)) throw Occupied(name);
            }
            var stagedHash = scratch.Copy(name, path, cancellationToken);
            if (stagedHash != sourceHash) throw WriterFiles.Conflict(path);
            Change(name, stagedHash);
        }
        if (request.StoryboardIndexReplacement is { } replacement)
        {
            // The opener accepts an existing spelling alias on case-insensitive filesystems.
            // Journal the captured spelling, never manufacture a second file or rename the directory.
            var path = tree.Files.ContainsKey(Index) ? Index : tree.Files.Keys.FirstOrDefault(name => WriterFiles.Same(name, Index));
            if (request.ExpectedSourceGeneration is null || path is null)
                throw new V2PackageGenerationConflictException("Rebinding requires an existing Storyboard index and its source generation.");
            if (replacement.Length > StoryboardAttachmentIndex.MaxIndexBytes) throw new IOException("Storyboard index exceeds its size limit.");
            _ = StoryboardAttachmentIndex.Decode(ReadPinned(path, StoryboardAttachmentIndex.MaxIndexBytes));
            // Validate and stage the same detached bytes. In particular do not re-open an unpinned index.
            var bytes = replacement.ToArray();
            _ = StoryboardAttachmentIndex.Decode(bytes);
            if (WriterFiles.Hash(bytes) != tree.Files[path]) WriteBytes(path, bytes);
        }
        Changes.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
    }

    private static IOException Occupied(string path) => new($"'{path}' is occupied by a different chart, attachment or author file; choose an unused path.");
    private byte[] ReadPinned(string path, int max = int.MaxValue)
    {
        var bytes = WriterFiles.ReadBounded(WriterFiles.Resolve(_source, path), max);
        if (Before.Files.GetValueOrDefault(path) != WriterFiles.Hash(bytes)) throw WriterFiles.Conflict(path);
        return bytes;
    }
    private void WriteBytes(string path, byte[] bytes) => Change(path, _scratch.Put(path, bytes));
    private void Change(string path, string? after)
    {
        var before = Before.Files.GetValueOrDefault(path);
        if (before == after) return;
        Changes.Add(new(path, before, after));
        if (after is null) After.Files.Remove(path);
        else { After.Files[path] = after; After.Dirs.UnionWith(WriterTree.Parents(path)); }
    }

    internal string FilePath(string path) => WriterFiles.Resolve(_scratch.Has(path) ? _scratch.Root : _source, path);

    internal void MaterializeCopy(CancellationToken cancellationToken)
    {
        foreach (var dir in After.Dirs.Order(StringComparer.Ordinal)) _scratch.DirectoryAt(dir);
        foreach (var (path, hash) in After.Files)
            if (!_scratch.Has(path) && _scratch.Copy(path, WriterFiles.Resolve(_source, path), cancellationToken) != hash)
                throw WriterFiles.Conflict(path);
    }
}
