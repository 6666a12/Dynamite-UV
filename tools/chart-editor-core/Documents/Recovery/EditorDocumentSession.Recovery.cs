namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Owner-thread capture and explicit restore. The worker sees only detached graph, media mappings and baseline.</summary>
public sealed partial class EditorDocumentSession
{
    private sealed record RecoveryStamp(long Version, string Selected, int Grid, bool Snap, EditorRecoveryOrigin? Origin);
    private EditorDocument? _recoveryOwner;
    private EditorRecoveryLease? _recoveryLease;
    private EditorRecoveryOrigin? _recoveredOrigin;
    private long _recoveredVersion, _recoveryFence;
    private RecoveryStamp? _lastRecovery;
    private Task _recoveryWriting = Task.CompletedTask;

    public Guid? RecoverySessionId => _recoveryLease?.Id;

    /// <summary>Call on the document owner. This is neither Save nor autosubmit: it does not finish a gesture,
    /// advance a savepoint, mutate history/dirty, reload a script, or write the package. Only one worker at a time.</summary>
    public Task CheckpointRecoveryAsync(EditorRecoveryStore store, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (Volatile.Read(ref _saving) != 0) return Task.CompletedTask; // Do not race a formal writer; a file-picker/modal alone need not suspend protection.
        var doc = Document;
        if (!ReferenceEquals(doc, _recoveryOwner))
        {
            EndRecovery(discard: true); // An adopted replacement never reuses the previous document slot.
            _recoveryOwner = doc;
        }
        if (doc is null) return Task.CompletedTask;
        if (!doc.IsDirty)
        {
            if (_lastRecovery is not null || !_recoveryWriting.IsCompleted) RetireRecoveryBeforePermanentDelete();
            return Task.CompletedTask;
        }
        if (!_recoveryWriting.IsCompleted) return _recoveryWriting;
        var origin = _baseline is { } b ? new EditorRecoveryOrigin(RecoveryFiles.LocalPath(b.Directory), b.Generation, b.DestructionEpoch) : _recoveredOrigin;
        if (doc.PackageDirectory is { } source) store.CheckPackagePath(source);
        var stamp = new RecoveryStamp(checked(_recoveredVersion + doc.ChangeVersion), doc.SelectedChartId, doc.GridDivisor, doc.SnapEnabled, origin);
        if (stamp == _lastRecovery) return Task.CompletedTask;
        token.ThrowIfCancellationRequested();
        var pack = doc.BuildPackSnapshot();
        RecoveryPathRules.CheckPackPaths(pack);
        var inputs = RecoveryGraph.Slots(pack).Select(slot =>
        {
            var pending = doc.GetPendingResource(slot) ?? Draft?.ExternalResources.GetValueOrDefault(slot);
            return new RecoveryInput(slot, pending, pending is null ? _baseline?.MediaHashes.GetValueOrDefault(slot) : null, doc.PendingResourceRevision(slot));
        }).ToArray();
        var capture = new RecoveryCapture(origin, stamp.Version, doc.PackageDirectory, stamp.Selected, stamp.Grid, stamp.Snap,
            pack, doc.BuildAllChartSnapshots(), inputs);
        var lease = _recoveryLease ??= store.Create();
        var reserved = lease.Reserve();
        var fence = _recoveryFence;
        return _recoveryWriting = Write();

        async Task Write()
        {
            if (await Task.Run(() => lease.Write(capture, reserved, token), token) && _recoveryFence == fence &&
                ReferenceEquals(doc, _recoveryOwner) && ReferenceEquals(lease, _recoveryLease)) _lastRecovery = stamp;
        }
    }

    /// <summary>Use before a local irreversible command, or after accepting an explicit save: a failed fence
    /// raises; no previously written or in-flight graph is accepted afterward. Cross-session permanent removal is
    /// independently fenced by the origin writer's durable destruction epoch, even if the saving process died.</summary>
    public void RetireRecoveryBeforePermanentDelete()
    {
        // After a reviewed overwrite/reload the adopted graph may already differ from the lease owner.
        // This is still this window's old slot; don't offer the discarded version after an immediate crash.
        _recoveryLease?.Fence();
        _recoveryFence++; _lastRecovery = null;
    }

    /// <summary>Only at startup/explicit choice. Transfer the candidate's exclusive lease on success.
    /// The original source baseline remains provenance only; no stale disk deletion or in-place save capability is inherited.</summary>
    public EditorDocument RestoreRecovery(EditorRecoveryCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (Document is not null || _recoveryLease is not null) throw new InvalidOperationException("Restore requires an empty document session.");
        candidate.Lease.ConfirmRestore(candidate);
        var draft = candidate.Draft!;
        (Document, Draft, _baseline) = (draft.Document, draft, null);
        _recoveryOwner = Document; _recoveryLease = candidate.Lease; _recoveredOrigin = candidate.Origin;
        _recoveredVersion = candidate.DocumentVersion!.Value;
        _lastRecovery = new(_recoveredVersion, Document.SelectedChartId, Document.GridDivisor, Document.SnapEnabled, _recoveredOrigin);
        return Document;
    }

    /// <summary>Normal approved close/replacement discards this slot; crash simulation or 'keep for later' releases without erasing.</summary>
    public void EndRecovery(bool discard)
    {
        var lease = _recoveryLease;
        try { if (discard) lease?.Discard(); }
        finally
        {
            lease?.Dispose();
            _lastRecovery = null; _recoveryOwner = null; _recoveryLease = null; _recoveredOrigin = null;
            _recoveredVersion = 0; _recoveryFence++;
        }
    }
}
