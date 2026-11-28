using System.Collections.Frozen;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>First review. Merely inspecting or dismissing it has no side effects.</summary>
public sealed class EditorChartDeletion
{
    internal EditorChartDeletion(EditorDocument owner, EditableChart chart, EditorChartBindingImpact binding, EditorOwnedAudioFile? exclusive)
    {
        Owner = owner; Version = owner.ChangeVersion; ChartId = chart.Id; ChartKey = chart.Key;
        Binding = binding; ExclusiveAudio = exclusive; SourceDirectory = owner.PackageDirectory;
    }
    internal EditorDocument Owner { get; }
    internal EditorEntityKey ChartKey { get; }
    internal string? SourceDirectory { get; }
    public long Version { get; }
    public string ChartId { get; }
    public EditorOwnedAudioFile? ExclusiveAudio { get; }
    public EditorChartBindingImpact Binding { get; }
}

/// <summary>Final, destination- and version-scoped review; only the owning document creates it.</summary>
public sealed class EditorMediaRemovalReview
{
    internal sealed record Source(EditorOwnedAudioFile File, string PersistedChartId);
    private readonly Source[] _sources;
    internal EditorMediaRemovalReview(EditorDocument owner, string source, string destination, Source[] sources)
    {
        Owner = owner; Version = owner.ChangeVersion; SourceDirectory = source; DestinationDirectory = destination;
        _sources = sources;
        Files = Array.AsReadOnly(sources.Select(s => s.File).ToArray());
    }

    internal bool Matches(EditorMediaRemovalReview? other) => other is not null && ReferenceEquals(Owner, other.Owner) && Version == other.Version &&
        EditorOwnedAudio.Paths.Equals(SourceDirectory, other.SourceDirectory) && EditorOwnedAudio.Paths.Equals(DestinationDirectory, other.DestinationDirectory) &&
        _sources.SequenceEqual(other._sources);

    // Worker-safe: read only the captured paths, original identities and expected hashes. Never touch Owner here.
    internal void VerifySources()
    {
        var diskOwners = EditorOwnedAudio.ReadDiskOwners(SourceDirectory);
        foreach (var source in _sources)
        {
            if (!diskOwners.TryGetValue(source.File.RelativePath, out var id) || id != source.PersistedChartId)
                throw new IOException($"Recording ownership changed: {source.File.RelativePath}. Review deletion again.");
            EditorOwnedAudio.Verify(SourceDirectory, source.File);
        }
    }
    internal EditorDocument Owner { get; }
    public long Version { get; }
    public string SourceDirectory { get; }
    public string DestinationDirectory { get; }
    public bool IsSaveAs => !EditorOwnedAudio.Paths.Equals(SourceDirectory, DestinationDirectory);
    public IReadOnlyList<EditorOwnedAudioFile> Files { get; }
}

/// <summary>Owner-thread save lease. Only immutable data goes to the writer. Dispose on that same thread
/// on all success, conflict and failure paths; only a successful publication installs a permanent barrier.</summary>
public sealed class EditorAuthorSave : IDisposable
{
    private readonly EditorDocument _owner;
    private readonly EditorMediaRemovalReview? _review;
    private int _sourceVerified, _disposed;
    internal EditorAuthorSave(EditorDocument owner, EditorStoryboardBindings bindings, bool bindingsChanged,
        Dictionary<string, EditorOwnedAudio.SourceOwner> sourceOwners, EditorMediaRemovalReview? review, int undoDepth, int position,
        HashSet<IEditorCommand> existingRedo)
    {
        _owner = owner; Version = owner.ChangeVersion; Bindings = bindings; _bindingsChanged = bindingsChanged;
        SourceOwners = sourceOwners; UndoDepth = undoDepth; HistoryPosition = position; ExistingRedo = existingRedo;
        _review = review;
        ReservedMedia = (review?.Files.Select(f => f.RelativePath) ?? []).ToFrozenSet(EditorOwnedAudio.Paths);
    }
    private readonly bool _bindingsChanged;
    internal EditorStoryboardBindings Bindings { get; }
    internal Dictionary<string, EditorOwnedAudio.SourceOwner> SourceOwners { get; }
    internal int UndoDepth { get; }
    internal int HistoryPosition { get; }
    internal HashSet<IEditorCommand> ExistingRedo { get; }
    public long Version { get; }
    public byte[]? StoryboardIndexReplacement => _bindingsChanged ? Bindings.Raw!.ToArray() : null;
    internal IReadOnlySet<string> ReservedMedia { get; }
    public IReadOnlySet<string> RemovableMedia
    {
        get
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            if (_review is not null && Volatile.Read(ref _sourceVerified) == 0)
                throw new InvalidOperationException("Verify the approved recording sources before requesting a write.");
            return ReservedMedia;
        }
    }

    /// <summary>Run at the start of Write on the I/O worker (no-op without destructive intent).
    /// The writer must still compare ExpectedSourceGeneration under its publication lock.</summary>
    public void VerifyRemovalSources()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_review is null) return;
        Volatile.Write(ref _sourceVerified, 0);
        _review.VerifySources();
        Volatile.Write(ref _sourceVerified, 1);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0) _owner.ReleaseAuthorSave(this);
    }
}

public sealed partial class EditorDocument
{
    private Dictionary<string, EditorOwnedAudio.SourceOwner> _sourceAudioOwners = new(EditorOwnedAudio.Paths);
    private IReadOnlyDictionary<string, string> _sourceAudioHashes = FrozenDictionary<string, string>.Empty;
    private readonly Dictionary<DeleteChartCommand, EditorOwnedAudioFile> _requestedRemovals = new();
    private EditorAuthorSave? _activeAuthorSave;
    public bool HasRequestedMediaRemovals => _requestedRemovals.Count != 0;
    private bool CanUndoRecordedCommand => _undo.Count > 0 && (_activeAuthorSave is not { ReservedMedia.Count: > 0 } lease || _undo.Count > lease.UndoDepth);
    private bool CanRedoRecordedCommand => _redo.TryPeek(out var entry) && (_activeAuthorSave is not { ReservedMedia.Count: > 0 } lease || !lease.ExistingRedo.Contains(entry.Command));

    private void InitializeAuthorSource(V2Pack pack)
    {
        if (PackageDirectory is not { } root) return;
        _sourceAudioOwners = EditorOwnedAudio.ExclusiveOwners(pack, Charts);
        // FromPackage accepts chart-only/synthetic inputs too. An existing attachment that was NOT supplied
        // by a generation-aware loader is not evidence of an empty binding map. Never edit it by guessing.
        try { _ = File.GetAttributes(Path.Combine(root, "storyboard", "index.json")); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { LoadStoryboardIndex(null, error.Message); return; }
        LoadStoryboardIndex(null, "Storyboard index has not been loaded.");
    }

    /// <summary>Use hashes from the same generation used to open or rebase the pack, never a later directory scan.</summary>
    public void LoadAuthorMediaBaseline(IReadOnlyDictionary<string, string> mediaHashes, V2Pack? actualSourcePack = null)
    {
        if (_activeAuthorSave is not null) throw new InvalidOperationException("A document save is in progress.");
        _sourceAudioHashes = mediaHashes.ToFrozenDictionary(EditorOwnedAudio.Paths);
        if (actualSourcePack is not null) _sourceAudioOwners = EditorOwnedAudio.ExclusiveOwners(actualSourcePack, Charts);
    }

    internal void MarkRebasedDirty()
    {
        _savedHistoryPosition = -1;
        ChangeVersion++;
        UpdateDirtyState();
    }

    public EditorChartDeletion InspectChartDeletion(string id)
    {
        if (Charts.Count <= 1) throw new InvalidOperationException("A package must contain at least one Chart.");
        var chart = Charts.SingleOrDefault(c => c.Id == id) ?? throw new KeyNotFoundException($"Chart '{id}' is not open.");
        return new(this, chart, Bindings.Inspect(id, null), ExclusiveAudio(chart));
    }

    private EditorOwnedAudioFile? ExclusiveAudio(EditableChart chart)
    {
        if (PackageDirectory is not { } root || chart.Audio is not { } slot ||
            !_sourceAudioOwners.TryGetValue(slot, out var owner) || chart.Key != owner.Key ||
            !_sourceAudioHashes.TryGetValue(slot, out var hash) || EditorOwnedAudio.Referenced(this, slot, chart)) return null;
        try { return new(slot, EditorOwnedAudio.Resolve(root, slot).Length, hash.ToUpperInvariant()); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    internal EditorOwnedAudioFile RequireRemovalRequest(EditorChartDeletion review, EditableChart chart, bool redo)
    {
        if (!ReferenceEquals(review.Owner, this) || (!redo && review.Version != ChangeVersion) ||
            review.ChartKey != chart.Key || !EditorOwnedAudio.Paths.Equals(review.SourceDirectory, PackageDirectory) ||
            review.ExclusiveAudio is not { } expected || ExclusiveAudio(chart) != expected)
            throw new InvalidOperationException("Deletion review is no longer current. Review this chart and its recording again.");
        return expected;
    }

    internal void RequestRemoval(DeleteChartCommand command, EditorOwnedAudioFile file) => _requestedRemovals[command] = file;
    internal void UnrequestRemoval(DeleteChartCommand command) => _requestedRemovals.Remove(command);

    // A new author reference revokes a prior intent; disappearing again is not new deletion authority.
    private void CancelReusedMediaRequests()
    {
        if (_requestedRemovals.Count == 0) return;
        foreach (var (command, file) in _requestedRemovals.ToArray())
            if (EditorOwnedAudio.Referenced(this, file.RelativePath)) _requestedRemovals.Remove(command);
    }

    private void ValidateReservedMediaReferences()
    {
        if (_activeAuthorSave is not { ReservedMedia.Count: > 0 } lease) return;
        foreach (var path in lease.ReservedMedia)
            if (EditorOwnedAudio.Referenced(this, path))
                throw new InvalidOperationException($"Cannot reference '{path}' while its confirmed permanent deletion is being saved.");
    }

    private static string FullDirectory(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Owner thread only; no filesystem access. The worker receives a detached list, not the mutable intent table.
    private EditorMediaRemovalReview? SnapshotRemovalReview(string destinationDirectory)
    {
        CancelReusedMediaRequests();
        if (_requestedRemovals.Count == 0) return null;
        var root = FullDirectory(PackageDirectory ?? throw new InvalidOperationException("No persisted source package."));
        var sources = new List<EditorMediaRemovalReview.Source>();
        foreach (var (cmd, f) in _requestedRemovals.OrderBy(p => p.Value.RelativePath, StringComparer.Ordinal))
        {
            if (!_sourceAudioHashes.TryGetValue(f.RelativePath, out var current) || !EditorOwnedAudio.Paths.Equals(current, f.Sha256) ||
                !_sourceAudioOwners.TryGetValue(f.RelativePath, out var owner) || owner.Key != cmd.RemovalOwner)
                throw new IOException($"Ownership or source generation changed for {f.RelativePath}. Review deletion again.");
            sources.Add(new(f, owner.Id));
        }
        return new(this, root, FullDirectory(destinationDirectory), sources.ToArray());
    }

    /// <summary>Synchronous API for headless callers. Preparing a review is never authorization to write.</summary>
    public EditorMediaRemovalReview? PrepareMediaRemovalReview(string destinationDirectory)
    {
        var review = SnapshotRemovalReview(destinationDirectory);
        review?.VerifySources();
        return review;
    }

    /// <summary>Call on the document owner's synchronization context. Hash on a worker, then verify that the
    /// same live requests, references and document version are still current before showing the review.</summary>
    public async Task<EditorMediaRemovalReview?> PrepareMediaRemovalReviewAsync(string destinationDirectory)
    {
        var review = SnapshotRemovalReview(destinationDirectory);
        if (review is null) return null;
        // A non-UI caller without an owner dispatcher must not have a continuation inspect its
        // live document on an arbitrary worker thread. It retains the synchronous headless semantics.
        if (SynchronizationContext.Current is null) { review.VerifySources(); return review; }
        await Task.Run(review.VerifySources).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
        RequireSameReview(review, SnapshotRemovalReview(destinationDirectory));
        return review;
    }

    private static void RequireSameReview(EditorMediaRemovalReview confirmed, EditorMediaRemovalReview? current)
    {
        if (!confirmed.Matches(current)) throw new InvalidOperationException("Stale permanent deletion confirmation. Review the current files and destination again.");
    }

    /// <summary>Synchronous convenience. A caller cannot obtain a write whitelist on a stale or unchecked file.</summary>
    public EditorAuthorSave CaptureAuthorSave(string destinationDirectory, EditorMediaRemovalReview? confirmedReview = null)
    {
        var save = CaptureAuthorSaveForWorker(destinationDirectory, confirmedReview);
        try { save.VerifyRemovalSources(); return save; }
        catch { save.Dispose(); throw; }
    }

    /// <summary>Owner-thread freeze; VerifyRemovalSources must succeed on the worker before it can read RemovableMedia.</summary>
    public EditorAuthorSave CaptureAuthorSaveForWorker(string destinationDirectory, EditorMediaRemovalReview? confirmedReview = null)
    {
        if (_activeAuthorSave is not null) throw new InvalidOperationException("A document save is already in progress.");
        EndChartOffsetNudge();
        var current = SnapshotRemovalReview(destinationDirectory);
        if (confirmedReview is not null) RequireSameReview(confirmedReview, current);
        if (current is not null && confirmedReview is null)
            throw new InvalidOperationException("Permanent recording deletion requires review and confirmation before saving.");
        return _activeAuthorSave = new(this, Bindings, HasStoryboardEdit, EditorOwnedAudio.ExclusiveOwners(BuildPackSnapshot(), Charts),
            current, _undo.Count, _historyPosition, current is null ? [] : _redo.Select(e => e.Command).ToHashSet<IEditorCommand>(ReferenceEqualityComparer.Instance));
    }

    public void CompleteAuthorSave(EditorAuthorSave plan, IReadOnlyDictionary<string, string> publishedMediaHashes)
    {
        if (!ReferenceEquals(_activeAuthorSave, plan)) throw new InvalidOperationException("Save lease does not belong to this document.");
        var removed = plan.RemovableMedia; // Reject unchecked destructive plans before changing any baseline.
        _savedBindings = plan.Bindings; // Newer in-memory binding edits remain as the next replacement.
        _sourceAudioOwners = plan.SourceOwners;
        _sourceAudioHashes = publishedMediaHashes.ToFrozenDictionary(EditorOwnedAudio.Paths);
        if (removed.Count != 0)
        {
            foreach (var (cmd, file) in _requestedRemovals.ToArray())
                if (removed.Contains(file.RelativePath)) _requestedRemovals.Remove(cmd);
            // Only entries made after capturing this exact generation survive. An old redo branch can
            // itself reintroduce a recording even if the current chart list is entirely unreferenced.
            KeepTop(_undo, _undo.Count - plan.UndoDepth);
            KeepTop(_redo, _redo.TakeWhile(e => !plan.ExistingRedo.Contains(e.Command)).Count());
            _savedHistoryPosition = plan.HistoryPosition;
        }
        _activeAuthorSave = null;
        UpdateDirtyState();
    }

    private static void KeepTop(Stack<EditorHistoryEntry> stack, int count)
    {
        var entries = stack.Take(count).Reverse().ToArray();
        stack.Clear();
        foreach (var entry in entries) stack.Push(entry);
    }

    internal void ReleaseAuthorSave(EditorAuthorSave plan)
    {
        if (ReferenceEquals(_activeAuthorSave, plan)) _activeAuthorSave = null;
    }
}
