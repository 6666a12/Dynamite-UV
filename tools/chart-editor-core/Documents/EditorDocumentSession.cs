using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

public enum EditorSaveKind { Created, Saved }
public sealed record EditorSaveResult(EditorSaveKind Kind, string DestinationDirectory, int ChartCount)
{
    public IReadOnlyList<string> CleanupWarnings { get; init; } = [];
    public bool DocumentAdopted { get; init; } = true;
}

/// <summary>Document owner. Workers receive detached inputs; a failed open, merge or publication never marks work clean.</summary>
public sealed partial class EditorDocumentSession
{
    private EditorDiskBaseline? _baseline;
    private int _saving;
    public EditorDocument? Document { get; private set; }
    public EditorProjectDraft? Draft { get; private set; }

    public EditorDocument Open(string directory) => Adopt(PrepareOpen(directory));
    public EditorDocument CreateDraft(EditorProjectDraftRequest request) => Adopt(PrepareDraft(request));
    public Task<EditorDocument> OpenAsync(string directory) => ReplaceAsync(() => PrepareOpen(directory));
    public Task<EditorDocument> CreateDraftAsync(EditorProjectDraftRequest request) => ReplaceAsync(() => PrepareDraft(request));

    private sealed record Opened(EditorDocument Document, EditorProjectDraft? Draft, EditorDiskBaseline? Baseline);
    private static Opened PrepareOpen(string directory)
    {
        var baseline = EditorDiskBaseline.Capture(directory);
        return new(baseline.OpenDocument(), null, baseline);
    }
    private static Opened PrepareDraft(EditorProjectDraftRequest request)
    {
        var draft = EditorProjectDraftFactory.Create(request);
        return new(draft.Document, draft, null);
    }
    private EditorDocument Adopt(Opened result)
    {
        if (Volatile.Read(ref _saving) != 0) throw new InvalidOperationException("保存期间不能更换文档。 / Save in progress.");
        return Install(result);
    }
    private EditorDocument Install(Opened result)
    {
        (Document, Draft, _baseline) = (result.Document, result.Draft, result.Baseline);
        return Document;
    }
    private async Task<EditorDocument> ReplaceAsync(Func<Opened> prepare)
    {
        var previous = Document; var version = previous?.ChangeVersion;
        var result = await Task.Run(prepare);
        if (!ReferenceEquals(Document, previous) || previous?.ChangeVersion != version)
            throw new InvalidOperationException("文档在加载期间已更改，已保留当前文档，请重试。");
        return Adopt(result);
    }

    public void AddChart(EditableChart chart) => (Document ?? throw new InvalidOperationException("没有打开的包。"))
        .Execute(new AddChartCommand(chart));
    public Task<PreparedDifficulty> PrepareDifficultyAsync(AddDifficultyRequest request,
        IV2PackageAudioProbe? probe = null, CancellationToken cancellationToken = default) =>
        EditorDifficultyCreation.PrepareAsync(Document ?? throw new InvalidOperationException("没有打开的包 / No open package."),
            Draft, request, probe, cancellationToken);
    public void AddDifficulty(PreparedDifficulty prepared) => prepared.Apply(Document);

    public EditorSaveResult Save(string destinationDirectory, EditorMediaRemovalReview? confirmedRemoval = null) =>
        SaveCore(destinationDirectory, confirmedRemoval, background: false).GetAwaiter().GetResult();
    public Task<EditorSaveResult> SaveAsync(string destinationDirectory,
        EditorMediaRemovalReview? confirmedRemoval = null, CancellationToken cancellationToken = default,
        Action? beginPublication = null) =>
        SaveCore(destinationDirectory, confirmedRemoval, background: true, cancellationToken: cancellationToken,
            beginPublication: beginPublication);

    private async Task<EditorSaveResult> SaveCore(string destination, EditorMediaRemovalReview? confirmed, bool background,
        bool exactSource = false, CancellationToken cancellationToken = default, Action? beginPublication = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _saving, 1, 0) != 0) throw new InvalidOperationException("Save already in progress.");
        try
        {
            var doc = Document ?? throw new InvalidOperationException("没有可保存的文档。");
            doc.EndChartOffsetNudge();
            var before = _baseline; var draft = Draft;
            var version = doc.ChangeVersion; var image = EditorPackageImage.Snapshot(doc);
            var resources = EditorMediaSlots.ReferencedMappings(image.Pack, doc.PendingResourceReplacements);
            var importVersions = resources.ToDictionary(r => r.PackageRelativePath, r => doc.PendingResourceRevision(r.PackageRelativePath), StringComparer.OrdinalIgnoreCase);
            using var author = doc.CaptureAuthorSaveForWorker(destination, confirmed);
            var create = doc.IsUnpersisted;
            V2PackageWriteResult Write()
            {
                author.VerifyRemovalSources();
                if (create)
                {
                    if (draft is null) throw new InvalidOperationException("未保存的文档缺少首次写包资源。");
                    return V2PackageWriter.Create(new() { DestinationDirectory = destination, Pack = image.Pack, Charts = image.Charts,
                        AudioProbe = draft.AudioProbe, Editable = true, AllowEmptyDestination = true,
                        ExternalResources = EditorMediaSlots.ReferencedMappings(image.Pack, draft.ExternalResources.Select(pair =>
                            new V2ExternalResourceMapping(pair.Value, pair.Key)).Concat(resources)) }, cancellationToken,
                        beginPublication: beginPublication);
                }
                if (before is null) throw new InvalidOperationException("缺少磁盘基线，请从包重新打开。 / Missing disk baseline.");
                EditorDiskChangedException Conflict(EditorDiskBaseline disk, IReadOnlyList<string> changes) =>
                    new(new(doc, version, before, disk, changes));
                var expected = before.Generation;
                if (V2PackageWriter.GetGeneration(before.Directory, cancellationToken) != expected ||
                    V2PackageWriter.GetDestructionEpoch(before.Directory) != before.DestructionEpoch)
                {
                    var disk = EditorDiskBaseline.Capture(before.Directory);
                    var changed = disk.ChangesSince(before);
                    if (exactSource || changed.Count != 0 || author.RemovableMedia.Count != 0) throw Conflict(disk, changed);
                    // An unrelated manuscript appeared. It is not an editing conflict, deletion or overwrite authorization.
                    expected = disk.Generation;
                }
                try
                {
                    return V2PackageWriter.Write(new() { SourceDirectory = before.Directory, DestinationDirectory = destination,
                        Pack = image.Pack, Charts = image.Charts, ExternalResources = resources, AllowEmptyDestination = true,
                        Editable = true, ExpectedSourceGeneration = expected, RemovableMedia = author.RemovableMedia,
                        StoryboardIndexReplacement = author.StoryboardIndexReplacement }, cancellationToken, beginPublication);
                }
                catch (V2PackageGenerationConflictException)
                {
                    var disk = EditorDiskBaseline.Capture(before.Directory);
                    throw Conflict(disk, disk.ChangesSince(before)); // Never reuse consent across generations.
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            var result = background ? await Task.Run(Write) : Write();
            // No disk reads after commit: another process may already be editing the next generation.
            doc.CompleteSave(result.DestinationDirectory, version, image.Pack.FormatMinor, importVersions);
            doc.CompleteAuthorSave(author, result.MediaHashes);
            _baseline = new(result.DestinationDirectory, result.SourceGeneration!, image, result.MediaHashes,
                author.StoryboardIndexReplacement ?? before?.StoryboardIndex, before?.StoryboardError, result.DestructionEpoch);
            Draft = null;
            return new(create ? EditorSaveKind.Created : EditorSaveKind.Saved, result.DestinationDirectory, image.Charts.Count)
                { CleanupWarnings = result.CleanupWarnings };
        }
        finally { Volatile.Write(ref _saving, 0); }
    }

    /// <summary>Inspect the previously reported disk generation and adopt a new working copy. This operation does not write.</summary>
    public async Task<EditorDocument> ResolveDiskReviewAsync(EditorDiskReview review, EditorConflictResolution resolution) =>
        Adopt(await PrepareReviewAsync(review, reload: resolution == EditorConflictResolution.ReloadDisk, overwrite: false));

    private bool Matches(EditorDiskReview review) => ReferenceEquals(Document, review.Document) &&
        ReferenceEquals(_baseline, review.Before) && review.Version == review.Document.ChangeVersion;
    private void RequireCurrent(EditorDiskReview review)
    {
        if (!Matches(review) || Volatile.Read(ref _saving) != 0)
            throw new InvalidOperationException("草稿已变化，请重新核对。 / Review is no longer current.");
    }

    /// <summary>Prepare and publish a detached proposal against exactly the reviewed generation. Cancel or failure
    /// does not adopt a new baseline, erase undo, or authorize the next ordinary Save.</summary>
    public async Task<EditorSaveResult?> PublishReviewedAsync(EditorDiskReview review, string destination, EditorReviewedSave choice,
        Func<int, int, Task<bool>>? confirmFormat = null, CancellationToken cancellationToken = default,
        Action? beginPublication = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(review.Disk.Directory));
        var dest = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        if (choice == EditorReviewedSave.SaveCopy && (string.Equals(root, dest, StringComparison.OrdinalIgnoreCase) ||
            dest.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("请选择原包之外的目录。 / The copy must be outside the source package.");
        var candidate = await PrepareReviewAsync(review, reload: false, overwrite: true);
        cancellationToken.ThrowIfCancellationRequested();
        if (confirmFormat is not null && !await confirmFormat(candidate.Document.SourceFormatMinor, candidate.Document.FormatMinor)) return null;
        cancellationToken.ThrowIfCancellationRequested();
        RequireCurrent(review);
        if (Interlocked.CompareExchange(ref _saving, 1, 0) != 0) throw new InvalidOperationException("Save already in progress.");
        try
        {
            var worker = new EditorDocumentSession(); worker.Adopt(candidate);
            var result = await worker.SaveCore(dest, null, background: true, exactSource: true,
                cancellationToken: cancellationToken, beginPublication: beginPublication);
            if (!Matches(review)) return result with { DocumentAdopted = false }; // A later edit stays dirty, including its undo and media.
            Install(new(worker.Document!, null, worker._baseline));
            return result;
        }
        finally { Volatile.Write(ref _saving, 0); }
    }

    private async Task<Opened> PrepareReviewAsync(EditorDiskReview review, bool reload, bool overwrite)
    {
        RequireCurrent(review);
        var doc = review.Document; var selected = doc.SelectedChartId;
        if (!reload && doc.HasRequestedMediaRemovals)
            throw new InvalidOperationException("请先撤销永久删除申请再处理冲突。 / Undo the permanent removal request before merging.");
        var mine = reload ? null : EditorPackageImage.Snapshot(doc);
        var pending = doc.PendingResourceReplacements; var bindings = reload ? null : doc.CaptureStoryboardEdit();
        var candidate = await Task.Run(() =>
        {
            if (V2PackageWriter.GetGeneration(review.Disk.Directory) != review.Disk.Generation ||
                V2PackageWriter.GetDestructionEpoch(review.Disk.Directory) != review.Disk.DestructionEpoch)
                throw new IOException("磁盘再次变化，请重新保存并核对。 / Disk changed again; review it again.");
            if (reload) return review.Disk.OpenDocument();
            var image = EditorPackageMerge.Resolve(review.Before.Image, mine!, review.Disk.Image, overwrite);
            var merged = review.Disk.OpenDocument(image);
            // Two windows can publish the exact same reviewed rename/deletion. Its bytes are
            // already on disk: no patch to replay, and no authority to change any other binding.
            var needsBindingPatch = bindings is not null && !(review.Disk.StoryboardIndex is { } diskIndex &&
                diskIndex.AsSpan().SequenceEqual(bindings.Edited));
            // An index added/edited externally after an unbound local rename must not silently bind or orphan a chart.
            if (!needsBindingPatch)
            {
                var affected = image.Charts.Keys.ToHashSet(StringComparer.Ordinal);
                affected.SymmetricExceptWith(review.Disk.Image.Charts.Keys);
                foreach (var id in affected)
                    if (merged.Bindings.Inspect(id, null).Effect != EditorBindingEffect.None)
                        throw EditorPackageMerge.Conflict("storyboard/index.json: " + id);
            }
            var unknownChartAudio = review.Disk.Image.Pack.Charts.Where(e => !review.Before.Image.Charts.ContainsKey(e.Id) && !mine!.Charts.ContainsKey(e.Id))
                .Select(review.Disk.Image.Pack.ResolveAudio).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var resource in EditorMediaSlots.ReferencedMappings(image.Pack, pending))
            {
                var path = resource.PackageRelativePath;
                review.Before.MediaHashes.TryGetValue(path, out var old); review.Disk.MediaHashes.TryGetValue(path, out var now);
                if (now is not null && (unknownChartAudio.Contains(path) || !string.Equals(now, old, StringComparison.OrdinalIgnoreCase) &&
                    (old is null || !overwrite)) &&
                    !string.Equals(now, EditorDiskBaseline.HashFile(resource.ExternalSourcePath), StringComparison.OrdinalIgnoreCase))
                    throw EditorPackageMerge.Conflict(path);
                merged.SetPendingResource(path, resource.ExternalSourcePath);
            }
            foreach (var slot in EditorPackageImage.Media(image.Pack))
            {
                if (merged.GetPendingResource(slot) is not null || review.Disk.MediaHashes.ContainsKey(slot)) continue;
                // An old, retained file may have become unowned, missing, or another author's work. Never adopt
                // an accidental name match as the saved recording when no import supplied its replacement bytes.
                if (!review.Before.MediaHashes.TryGetValue(slot, out var hash) || !string.Equals(hash,
                    EditorDiskBaseline.HashFile(V2PackageWriter.ResolveRegularFile(review.Disk.Directory, slot)), StringComparison.OrdinalIgnoreCase))
                    throw EditorPackageMerge.Conflict(slot);
            }
            foreach (var entry in mine!.Pack.Charts.Where(e => !review.Before.Image.Charts.ContainsKey(e.Id) && !review.Disk.Image.Charts.ContainsKey(e.Id)))
            {
                var path = mine.Pack.ResolveAudio(entry);
                if (merged.GetPendingResource(path) is null && review.Before.MediaHashes.TryGetValue(path, out var expectedHash) &&
                    review.Disk.MediaHashes.TryGetValue(path, out var currentHash) && !string.Equals(expectedHash,currentHash,StringComparison.OrdinalIgnoreCase))
                    throw EditorPackageMerge.Conflict(path + " (new local chart: " + entry.Id + ")");
            }
            if (needsBindingPatch) merged.RestoreStoryboardIndex(bindings!.Original, bindings.Edited);
            merged.MarkRebasedDirty();
            return merged;
        });
        RequireCurrent(review);
        candidate.GridDivisor = doc.GridDivisor; candidate.SnapEnabled = doc.SnapEnabled;
        if (candidate.Charts.Any(c => c.Id == selected)) candidate.SelectChart(selected);
        return new(candidate, null, review.Disk);
    }

    /// <summary>Copies only the selected difficulty and resolved media, without saving or changing the live document.</summary>
    public Task<EditorExportSnapshot> WriteExportSnapshotAsync(string destinationDirectory,
        CancellationToken cancellationToken = default, Action<int>? beforeMediaWrite = null)
    {
        var document = Document ?? throw new InvalidOperationException("No open document to export.");
        return EditorExportSnapshot.WriteAsync(document, Draft, destinationDirectory, cancellationToken, beforeMediaWrite);
    }

    /// <summary>Version of the selected, already-owned recording. Pending imports must be identified from their own bytes.</summary>
    public string? GetCommittedPreviewAudioSha256()
    {
        if (Document is not { PackageDirectory: { } root } doc || _baseline is not { } disk ||
            !string.Equals(root, disk.Directory, StringComparison.OrdinalIgnoreCase) ||
            (doc.SelectedChart.Audio ?? doc.Audio) is not { } slot || doc.GetPendingResource(slot) is not null) return null;
        // Opens and successful publications may use different hexadecimal casing. The stage identity is canonical,
        // otherwise an unchanged Ctrl+S would invalidate held keys and switch transport generations.
        return disk.MediaHashes.TryGetValue(slot, out var hash) ? hash.ToUpperInvariant() : null;
    }

    public string? ResolveDigestAudio()
    {
        if (Document is not { } document) return null;
        var relative = document.SelectedChart.Audio ?? document.Audio;
        if (relative is null) return null;
        if (document.GetPendingResource(relative) is { } pending) return Path.GetFullPath(pending);
        if (document.PackageDirectory is { } root) return V2PackageWriter.ResolveRegularFile(root, relative);
        return Draft?.ExternalResources.TryGetValue(relative, out var path) == true ? Path.GetFullPath(path) : null;
    }
}
