namespace DynamiteUniverse.Shared.Chart.V2;

/// <summary>Input for writing a fully resolved local v2 package. Strict publication is the default.</summary>
public sealed record V2PackageWriteRequest
{
    public required string SourceDirectory { get; init; }
    public required string DestinationDirectory { get; init; }
    public required V2Pack Pack { get; init; }
    public required IReadOnlyDictionary<string, V2Chart> Charts { get; init; }
    public IReadOnlyList<V2ExternalResourceMapping> ExternalResources { get; init; } = [];
    public IV2PackageAudioProbe? AudioProbe { get; init; }
    public bool AllowEmptyDestination { get; init; }
    /// <summary>Null retains legacy collection of obsolete declared media. An explicit set grants
    /// removal only for those old media paths with no remaining role in the new package.</summary>
    public IReadOnlySet<string>? RemovableMedia { get; init; }
    /// <summary>Replace only the existing, validated storyboard/index.json at the expected generation.</summary>
    public byte[]? StoryboardIndexReplacement { get; init; }
    /// <summary>When supplied, compare this source baseline for both Save and Save As. Required for index replacement.</summary>
    public string? ExpectedSourceGeneration { get; init; }
    /// <summary>Permit editable work-in-progress; does not certify gameplay or publish a gameplay digest.</summary>
    public bool Editable { get; init; }
}

public sealed record V2ExternalResourceMapping(string ExternalSourcePath, string PackageRelativePath);

public sealed record V2PackageCreateRequest
{
    public required string DestinationDirectory { get; init; }
    public required V2Pack Pack { get; init; }
    public required IReadOnlyDictionary<string, V2Chart> Charts { get; init; }
    public required IReadOnlyList<V2ExternalResourceMapping> ExternalResources { get; init; }
    public IV2PackageAudioProbe? AudioProbe { get; init; }
    public bool AllowEmptyDestination { get; init; }
    public bool Editable { get; init; }
}

public sealed record V2PackageAudioInfo(double DurationSeconds);

/// <summary>Host-supplied staged-audio validator. Return a finite, nonnegative duration or reject.</summary>
public interface IV2PackageAudioProbe
{
    V2PackageAudioInfo Probe(string absolutePath, string packageRelativePath);
}

/// <summary>A successful return always means committed, including when private cleanup needs a retry.</summary>
public sealed record V2PackageWriteResult(string DestinationDirectory, IReadOnlyDictionary<string, V2GameplayDigestResult> Digests)
{
    public string? SourceGeneration { get; init; }
    public IReadOnlyList<string> CleanupWarnings { get; init; } = [];
    public IReadOnlyDictionary<string, string> MediaHashes { get; init; } = new Dictionary<string, string>();
    public string? DestructionEpoch { get; init; }
}

/// <summary>Names and streaming file hashes observed in a recovered package under the writer lease.
/// File contents are not kept here; readers that reopen a file must verify the bytes they adopt.</summary>
public sealed class V2PackageReadSnapshot
{
    private readonly WriterTree _tree;
    public string Directory { get; }
    public string Generation { get; }
    public string? DestructionEpoch { get; }

    internal V2PackageReadSnapshot(string directory, WriterTree tree, string? destructionEpoch)
    {
        Directory = directory;
        _tree = tree;
        Generation = tree.Generation();
        DestructionEpoch = destructionEpoch;
    }

    public string? GetFileHash(string relative)
    {
        if (_tree.Files.TryGetValue(relative, out var hash)) return hash;
        // Ordinary Windows directories resolve case aliases. The captured tree already excludes collisions.
        if (WriterFiles.PathComparison == StringComparison.Ordinal) return null;
        return _tree.Files.FirstOrDefault(item => WriterFiles.Same(item.Key, relative)).Value;
    }

    public bool HasDirectory(string relative) => _tree.Dirs.Contains(relative) ||
        (WriterFiles.PathComparison != StringComparison.Ordinal && _tree.Dirs.Any(name => WriterFiles.Same(name, relative)));
}

/// <summary>Verifies a sparse candidate and publishes only its authorized changes. Save As and Create
/// publish an entire adjacent, verified directory by rename, never by merging into another package.</summary>
public static class V2PackageWriter
{
    internal static Action<string>? PublicationInterceptor { get; set; }

    /// <summary>Recovers an interrupted in-place writer before reading. Malformed journals or
    /// externally changed files fail closed; warnings describe private cleanup only.</summary>
    public static IReadOnlyList<string> Recover(string directory)
    {
        var root = WriterFiles.Root(directory);
        using var lease = WriterLock.Acquire(root);
        WriterFiles.RequireDirectory(root);
        var warnings = new List<string>();
        WriterTransaction.Recover(root, warnings);
        return warnings;
    }

    /// <summary>Recover, fingerprint and read under one lease against cooperating package writers.
    /// The callback runs synchronously and must not call transaction entrypoints for this package.</summary>
    public static T ReadRecovered<T>(string directory, Func<V2PackageReadSnapshot, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var root = WriterFiles.Root(directory);
        using var lease = WriterLock.Acquire(root);
        WriterFiles.RequireDirectory(root);
        WriterTransaction.Recover(root, []);
        var snapshot = new V2PackageReadSnapshot(root, WriterTree.Capture(root), WriterTransaction.ReadEpoch(root));
        var result = read(snapshot);
        // The lease cannot stop unrelated programs. Reject persistent tree changes as well as
        // mismatched consumed bytes (which the reader verifies against this snapshot).
        if (WriterTree.Capture(root).Generation() != snapshot.Generation ||
            WriterTransaction.ReadEpoch(root) != snapshot.DestructionEpoch)
            throw WriterFiles.Conflict(root);
        return result;
    }

    /// <summary>Streaming SHA-256 tree identity of the recovered directory, including author attachments.</summary>
    public static string GetGeneration(string directory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = WriterFiles.Root(directory);
        using var lease = WriterLock.Acquire(root);
        WriterFiles.RequireDirectory(root);
        WriterTransaction.Recover(root, []);
        return WriterTree.Capture(root, cancellationToken: cancellationToken).Generation();
    }

    /// <summary>Local invalidation token for recovery drafts predating an explicit permanent media removal.</summary>
    public static string? GetDestructionEpoch(string directory)
    {
        var root = WriterFiles.Root(directory);
        using var lease = WriterLock.Acquire(root);
        return WriterTransaction.ReadEpoch(root);
    }

    public static V2PackageWriteResult Write(V2PackageWriteRequest request,
        CancellationToken cancellationToken = default, Action? beginPublication = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var source = WriterFiles.Root(request.SourceDirectory);
        var destination = WriterFiles.Root(request.DestinationDirectory);
        var inPlace = WriterFiles.Same(source, destination);
        // Before recovery, sidecars, staging or ANY directory creation. Compare components, not prefixes.
        if (WriterFiles.Below(destination, source)) throw new IOException("Save As cannot target a descendant of the source package.");
        WriterTransaction.CheckLocation(source); WriterTransaction.CheckLocation(destination);
        using var lease = WriterLock.Acquire(source, destination);
        WriterFiles.RequireDirectory(source);
        var existedEmpty = !inPlace && CheckNewDestination(destination, request.AllowEmptyDestination);
        var warnings = new List<string>();
        WriterTransaction.Recover(source, warnings);
        if (!inPlace) WriterTransaction.Recover(destination, warnings);
        var epoch = WriterTransaction.ReadEpoch(destination);
        var before = WriterTree.Capture(source, cancellationToken: cancellationToken);
        var baseline = before.Generation();
        if (request.ExpectedSourceGeneration is { } expected && expected != baseline) throw WriterFiles.Conflict(source);
        ValidateRequest(request.Pack, request.Charts, request.Editable);
        using var scratch = new WriterScratch(destination, warnings);
        var plan = new WriterPlan(source, before, scratch, request, cancellationToken);
        var digests = Verify(plan.After, plan.FilePath, request.Pack, request.AudioProbe, request.Editable);
        var generation = plan.After.Generation();
        var media = Media(plan.Roles, plan.After);
        if (inPlace) epoch = WriterTransaction.Publish(destination, plan, scratch, warnings, epoch, cancellationToken, beginPublication);
        else
        {
            plan.MaterializeCopy(cancellationToken);
            if (WriterTree.Capture(scratch.Root, cancellationToken: cancellationToken).Generation() != generation || WriterTree.Capture(source, cancellationToken: cancellationToken).Generation() != baseline)
                throw WriterFiles.Conflict(source);
            cancellationToken.ThrowIfCancellationRequested();
            beginPublication?.Invoke();
            PublishDirectory(scratch, destination, existedEmpty);
        }
        return new(destination, digests) { SourceGeneration = generation, CleanupWarnings = warnings, MediaHashes = media, DestructionEpoch = epoch };
    }

    /// <summary>Cancellation and the optional disk guard are observed until directory publication.</summary>
    public static V2PackageWriteResult Create(V2PackageCreateRequest request,
        CancellationToken cancellationToken = default, Action<int>? beforeMediaWrite = null, Action? beginPublication = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var destination = WriterFiles.Root(request.DestinationDirectory);
        WriterTransaction.CheckLocation(destination);
        using var lease = WriterLock.Acquire(destination);
        var existedEmpty = CheckNewDestination(destination, request.AllowEmptyDestination);
        var warnings = new List<string>();
        WriterTransaction.Recover(destination, warnings);
        var epoch = WriterTransaction.ReadEpoch(destination);
        ValidateRequest(request.Pack, request.Charts, request.Editable);
        var roles = new WriterRoles(request.Pack);
        var resources = ValidateExternal(roles, request.ExternalResources);
        using var scratch = new WriterScratch(destination, warnings);
        foreach (var resource in resources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            scratch.Copy(resource.PackageRelativePath, resource.ExternalSourcePath, cancellationToken, beforeMediaWrite);
        }
        cancellationToken.ThrowIfCancellationRequested();
        scratch.Put("meta.json", V2JsonEncoder.EncodePack(request.Pack));
        foreach (var entry in request.Pack.Charts)
            scratch.Put(entry.File, V2JsonEncoder.EncodeChart(request.Charts[entry.Id], !request.Editable));
        var tree = WriterTree.Capture(scratch.Root, cancellationToken: cancellationToken);
        var generation = tree.Generation();
        var digests = Verify(tree, path => WriterFiles.Resolve(scratch.Root, path), request.Pack, request.AudioProbe, request.Editable);
        var media = Media(roles, tree);
        if (WriterTree.Capture(scratch.Root, cancellationToken: cancellationToken).Generation() != generation) throw WriterFiles.Conflict(scratch.Root);
        cancellationToken.ThrowIfCancellationRequested();
        beginPublication?.Invoke();
        PublishDirectory(scratch, destination, existedEmpty);
        return new(destination, digests) { SourceGeneration = generation, CleanupWarnings = warnings, MediaHashes = media, DestructionEpoch = epoch };
    }

    private static Dictionary<string, string> Media(WriterRoles roles, WriterTree tree) =>
        roles.Media.ToDictionary(path => path, path => tree.Files.TryGetValue(path, out var hash) ? hash :
            throw new V2DiagnosticException("meta.json", roles.Paths[path] == WriterRoles.Kind.Cover ? "/cover" : "/audio", $"referenced media '{path}' is missing"), StringComparer.Ordinal);

    private static void ValidateRequest(V2Pack pack, IReadOnlyDictionary<string, V2Chart> charts, bool editable)
    {
        ArgumentNullException.ThrowIfNull(charts);
        V2SemanticValidator.ValidatePack(pack);
        foreach (var entry in pack.Charts)
        {
            if (!charts.TryGetValue(entry.Id, out var chart) || chart is null)
                throw new V2DiagnosticException("meta.json", "/charts", $"write request is missing chart '{entry.Id}'");
            if (chart.ChartId != entry.Id) throw new V2DiagnosticException(entry.File, "/chartId", $"chartId must equal '{entry.Id}'");
            V2PackageValidator.RequireSupportedChartVersion(pack, chart, entry.File);
            V2SemanticValidator.ValidateChart(chart, entry.File, !editable);
        }
        if (charts.Count != pack.Charts.Count)
            throw new V2DiagnosticException("meta.json", "/charts", "write request contains undeclared charts");
    }

    private static IReadOnlyDictionary<string, V2GameplayDigestResult> Verify(WriterTree tree, Func<string, string> locate,
        V2Pack expected, IV2PackageAudioProbe? audioProbe, bool editable)
    {
        var meta = locate("meta.json");
        var pack = V2JsonDecoder.DecodePackFile(meta);
        if (pack.Id != expected.Id || pack.Revision != expected.Revision || pack.FormatVersion != expected.FormatVersion || pack.FormatMinor != expected.FormatMinor)
            throw new V2DiagnosticException(meta, "/", "staged package differs from requested package identity");
        var audio = new Dictionary<string, V2PackageAudioInfo>(StringComparer.Ordinal);
        V2PackageAudioInfo Probe(string path)
        {
            if (audio.TryGetValue(path, out var cached)) return cached;
            V2PackageAudioInfo result;
            try { result = (audioProbe ?? V2BuiltInAudioProbe.Instance).Probe(locate(path), path); }
            catch (V2DiagnosticException) { throw; }
            catch (Exception e) { throw new V2DiagnosticException(path, "/", "audio probe failed to validate the staged file", e); }
            if (result is null || !double.IsFinite(result.DurationSeconds) || result.DurationSeconds < 0)
                throw new V2DiagnosticException(path, "/", "audio probe returned an invalid duration");
            return audio[path] = result;
        }
        var resolved = V2PackageValidator.Validate(pack, new V2PackageValidationHooks
        {
            Editable = editable,
            LoadChart = entry => V2JsonDecoder.DecodeChartFile(locate(entry.File), requireMainJudgement: !editable),
            FileExists = path => tree.Files.ContainsKey(path) && WriterFiles.Regular(locate(path)),
            AudioDurationSeconds = editable ? null : path => Probe(path).DurationSeconds,
        }, meta);
        var digests = new Dictionary<string, V2GameplayDigestResult>(StringComparer.Ordinal);
        if (!editable)
            foreach (var item in resolved)
                digests.Add(item.Entry.Id, V2GameplayDigest.Compute(item.Chart, item.Entry.JudgePreset, tree.Files[item.ResolvedAudio]));
        return digests;
    }

    private static IReadOnlyList<V2ExternalResourceMapping> ValidateExternal(WriterRoles roles, IReadOnlyList<V2ExternalResourceMapping> resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<V2ExternalResourceMapping>();
        for (var i = 0; i < resources.Count; i++)
        {
            var r = resources[i] ?? throw new V2DiagnosticException("create-request", $"/externalResources/{i}", "missing mapping");
            try
            {
                WriterFiles.ValidateRelative(r.PackageRelativePath);
                if (!targets.Add(r.PackageRelativePath) || roles.Paths.Any(p => !WriterRoles.IsMedia(p.Value) &&
                    p.Key.Equals(r.PackageRelativePath, StringComparison.OrdinalIgnoreCase))) throw new IOException("duplicate or reserved path");
            }
            catch (IOException e) { throw new V2DiagnosticException("create-request", $"/externalResources/{i}/packageRelativePath", "invalid or reserved resource path", e); }
            try
            {
                var source = Path.GetFullPath(r.ExternalSourcePath);
                if (!WriterFiles.Regular(source)) throw new FileNotFoundException("Missing external resource.", source);
                result.Add(r with { ExternalSourcePath = source });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            { throw new V2DiagnosticException("create-request", $"/externalResources/{i}/externalSourcePath", "external resource must be an accessible regular file", e); }
        }
        var exact = result.Select(r => r.PackageRelativePath).ToHashSet(StringComparer.Ordinal);
        foreach (var required in roles.Media)
            if (!exact.Contains(required)) throw new V2DiagnosticException("create-request", "/externalResources", $"missing resource mapping for '{required}'");
        return result;
    }

    private static bool CheckNewDestination(string destination, bool allowEmpty)
    {
        WriterFiles.RequireDirectory(Path.GetDirectoryName(destination)!);
        if (WriterFiles.Attributes(destination) is null) return false;
        WriterFiles.RequireDirectory(destination);
        if (!allowEmpty || Directory.EnumerateFileSystemEntries(destination).Any())
            throw new IOException("Destination must not exist or must be explicitly allowed and empty.");
        return true;
    }

    private static void PublishDirectory(WriterScratch scratch, string destination, bool existedEmpty)
    {
        WriterFiles.CheckChain(destination);
        if (existedEmpty) Directory.Delete(destination, recursive: false); // Cannot remove a late author's file.
        try { WriterAtomicMove.Move(scratch.Root, destination); }
        catch
        {
            if (existedEmpty && WriterFiles.Attributes(destination) is null) Directory.CreateDirectory(destination);
            throw;
        }
        scratch.Published();
    }

    public static void ValidateDirectoryTree(string root) => _ = WriterTree.Capture(WriterFiles.Root(root), hashFiles: false);

    public static string ResolveRegularFile(string root, string relative)
    {
        var path = WriterFiles.Resolve(WriterFiles.Root(root), relative);
        if (!WriterFiles.Regular(path)) throw new FileNotFoundException("Package file does not exist.", relative);
        return path;
    }
}
