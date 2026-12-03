using System.Security.Cryptography;
using System.Text;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static EditorDifficultyWorkflowTests;
using static EditorTestSupport;

/// <summary>Headless author actions against private copies of the synthetic fixture. No editor window, Godot or original assets.</summary>
internal static class EditorAuthorIntentTests
{
    private const string Bound = "{\n  \"charts\": { \"hard\": \"show.uvsb\", \"second\": \"show.uvsb\", \"taken\": \"other.uvsb\" },\n  \"version\": 0\n}\n";
    private sealed record Fixture(EditorDocumentSession Session, string Package, string Audio, string Slot)
    {
        internal EditorDocument Doc => Session.Document!;
        internal string FilePath => Path.Combine(Package, Slot);
        internal string IndexPath => Path.Combine(Package, "storyboard", "index.json");
    }

    internal static void Run()
    {
        WithPack(null, OrdinaryDelete);
        WithPack(null, ExclusiveOnly);
        WithPack(null, ConsentIsScoped);
        WithPack(null, RestoredReferences);
        WithPack(null, AsyncReviewLifetime);
        WithPack(null, NewlySharedOnDisk);
        WithPack(null, FailedPublication);
        WithPack(null, EditsDuringPermanentSave);
        WithPack(null, CopyRetainsSource);
        WithPack(Bound, BindingRoundTrip);
        WithPack(Bound, BindingDuringSave);
        WithPack(Bound, BindingReviewAcrossWindows);
        WithPack(null, NewExternalBindingBlocksCopy);
        if (OperatingSystem.IsWindows()) WithPack(Bound, ExistingIndexSpelling);
        WithPack(Bound, UnknownAndConflictingIndexes);
        WithPack("{\"version\":0,\"charts\":{\"hard\":\"a.uvsb\",\"hard\":\"b.uvsb\"}}", InvalidIndex);
    }

    private static void WithPack(string? index, Action<Fixture> test) => WithExternalResources((root, audio, cover) =>
    {
        var session = new EditorDocumentSession(); var doc = session.CreateDraft(BuildDraftRequest(audio, cover));
        AddTap(doc, "first-tap");
        var alternate = DifferentWav(root, audio, "alternate.wav", 82);
        session.AddDifficulty(Prepare(session, Request("second", DifficultyAudioSource.External, alternate)));
        AddTap(doc, "second-tap"); var slot = doc.SelectedChart.Audio!;
        var package = Path.Combine(root, "pack"); session.Save(package);
        if (index is not null)
        {
            var board = Directory.CreateDirectory(Path.Combine(package, "storyboard")).FullName;
            File.WriteAllText(Path.Combine(board, "index.json"), index);
            File.WriteAllText(Path.Combine(board, "show.uvsb"), "storyboard 0\nbackdrop mode=\"replace\" color=\"#10131A\"\n");
            File.WriteAllText(Path.Combine(board, "other.uvsb"), "storyboard 0\n// unrelated script\n");
        }
        File.Delete(alternate); File.Delete(audio); File.Delete(cover); // No external bytes available for Undo.
        session.Open(package); test(new(session, package, Path.Combine(package, doc.Audio!), slot));
    });

    private static EditorMediaRemovalReview RequestRemoval(Fixture f)
    {
        f.Doc.SelectChart("second"); var first = f.Doc.InspectChartDeletion("second");
        Check(first.ExclusiveAudio?.RelativePath == f.Slot, "first review names only the explicit persisted chart-owned recording");
        f.Doc.Execute(new DeleteChartCommand(first, true));
        return f.Doc.PrepareMediaRemovalReview(f.Package)!;
    }

    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }

    private static void OrdinaryDelete(Fixture f)
    {
        var hash = Hash(f.FilePath); f.Doc.Execute(new DeleteChartCommand("second"));
        Check(f.Doc.PrepareMediaRemovalReview(f.Package) is null, "default difficulty deletion requests no media removal");
        f.Session.Save(f.Package);
        Check(f.Doc.CanUndo && Hash(f.FilePath) == hash, "ordinary in-place save preserves the exclusive file and undo history");
        f.Doc.Undo(); f.Session.Save(f.Package); f.Session.Open(f.Package).SelectChart("second");
        Check(Hash(f.Session.ResolveDigestAudio()!) == hash, "delete/save/undo/save/reopen resolves the original exact bytes without external sources");
    }

    private static EditableChart NewChart(string id, string? slot)
    {
        var chart = new EditableChart { Id = id, File = $"charts/{id}.json", Audio = slot,
            Difficulty = V2Difficulty.Hard, Level = 9, AudioOffsetSec = 0 };
        chart.Charters.Add("Independent author"); chart.Bpms.Add(new() { Time = ExactBarTime.Zero, Bpm = 120 });
        return chart;
    }

    private static void ExclusiveOnly(Fixture f)
    {
        var doc = f.Doc;
        Check(doc.InspectChartDeletion("hard").ExclusiveAudio is null, "inherited default is never exclusively owned");
        doc.Execute(new CopyChartCommand("second", "share", "charts/share.json"));
        Check(doc.InspectChartDeletion("second").ExclusiveAudio is null && doc.InspectChartDeletion("share").ExclusiveAudio is null,
            "a shared path has no removable owner");
        doc.Undo();
        Apply(doc, Settings(doc) with { ChartAudioSource = f.FilePath });
        Check(doc.InspectChartDeletion("second").ExclusiveAudio is null, "pending import that reads the candidate path protects that source");
        var newSlot = doc.SelectedChart.Audio;
        Check(doc.InspectChartDeletion(doc.SelectedChart.Id).ExclusiveAudio is null && newSlot != f.Slot, "a staged external slot is not persisted ownership");
        doc = f.Session.Open(f.Package);
        var candidate = doc.InspectChartDeletion("second");
        doc.Execute(new AddChartCommand(NewChart("borrower", f.Slot.ToUpperInvariant())));
        Check(doc.InspectChartDeletion("second").ExclusiveAudio is null, "case variants of the same slot cannot be called exclusive");
        ExpectException<InvalidOperationException>(() => doc.Execute(new DeleteChartCommand(candidate, true)), "stale first-level approval cannot follow a changed document");
        Check(doc.Charts.Count == 3 && !doc.HasRequestedMediaRemovals, "refused stale deletion is atomic");
    }

    private static void ConsentIsScoped(Fixture f)
    {
        var before = V2PackageWriter.GetGeneration(f.Package); var content = File.ReadAllBytes(f.FilePath);
        var review = RequestRemoval(f);
        Check(review.Files.Count == 1 && review.Files[0] == new EditorOwnedAudioFile(f.Slot, content.Length, Convert.ToHexString(SHA256.HashData(content))) &&
            !review.IsSaveAs && review.Version == f.Doc.ChangeVersion, "final review displays exact path, size, full hash, destination and document version");
        ExpectException<InvalidOperationException>(() => f.Session.Save(f.Package), "first-level request is not enough to write");
        var other = Path.Combine(Path.GetDirectoryName(f.Package)!, "other");
        ExpectException<InvalidOperationException>(() => f.Session.Save(other, review), "a confirmation cannot authorize another destination");
        Check(before == V2PackageWriter.GetGeneration(f.Package) && !Directory.Exists(other), "dismissal / missing confirmation does not write a package");
        f.Doc.Execute(new EditPackMetadataCommand(f.Doc.PackId, "Still editing", f.Doc.Artist));
        ExpectException<InvalidOperationException>(() => f.Session.Save(f.Package, review), "new edits invalidate the previous final review");
        var updated = f.Doc.PrepareMediaRemovalReview(f.Package)!;
        var changed = content.ToArray(); changed[^1] ^= 1; File.WriteAllBytes(f.FilePath, changed);
        ExpectException<IOException>(() => f.Doc.CaptureAuthorSave(f.Package, updated), "direct synchronous capture also rejects changed bytes and releases the failed lease");
        ExpectException<IOException>(() => f.Session.Save(f.Package, updated), "identically sized externally changed bytes require a new review");
        Check(File.ReadAllBytes(f.FilePath).SequenceEqual(changed) && f.Doc.HasRequestedMediaRemovals && f.Doc.CanUndo,
            "changing a file between approval and save cannot delete or overwrite it or consume history");
    }

    private static void RestoredReferences(Fixture f)
    {
        var doc = f.Doc; var review = RequestRemoval(f); doc.Undo();
        Check(!doc.HasRequestedMediaRemovals && doc.Charts.Any(c => c.Audio == f.Slot), "undo of the deleting command removes its pending request and restores its reference");
        ExpectException<InvalidOperationException>(() => f.Session.Save(f.Package, review), "undo cannot leave an applicable old confirmation");
        doc.Redo(); var revised = doc.PrepareMediaRemovalReview(f.Package)!;
        doc.Execute(new AddChartCommand(NewChart("now-using-it", f.Slot)));
        Check(!doc.HasRequestedMediaRemovals && doc.PrepareMediaRemovalReview(f.Package) is null, "a new reference immediately revokes permanent removal");
        doc.Undo();
        ExpectException<InvalidOperationException>(() => f.Session.Save(f.Package, revised), "later disappearance of the reference cannot revive stale consent");
        f.Session.Save(f.Package); Check(File.Exists(f.FilePath), "an unapproved orphan remains after saving");
    }

    private sealed class ReviewDispatcher : SynchronizationContext, IDisposable
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Work, object? Arg)> _callbacks = new();
        public override void Post(SendOrPostCallback d, object? state) => _callbacks.Add((d, state));
        public void DispatchOne()
        {
            if (!_callbacks.TryTake(out var callback, TimeSpan.FromSeconds(20))) throw new TimeoutException("No owner review callback.");
            callback.Work(callback.Arg);
        }
        public void Dispose() => _callbacks.Dispose();
    }

    private static void AsyncReviewLifetime(Fixture f)
    {
        var doc = f.Doc; var review = RequestRemoval(f);
        using (var plan = doc.CaptureAuthorSaveForWorker(f.Package, review))
        {
            ExpectException<InvalidOperationException>(() => _ = plan.RemovableMedia, "worker-bound plan cannot reveal a destructive whitelist before verifying its files");
            Check(!doc.CanUndo, "the document is already guarded while the worker has not yet finished checking media");
            plan.VerifyRemovalSources();
            Check(plan.RemovableMedia.SetEquals([f.Slot]), "successful worker check reveals only the approved path");
        }
        var before = SynchronizationContext.Current;
        using var dispatcher = new ReviewDispatcher();
        try
        {
            SynchronizationContext.SetSynchronizationContext(dispatcher);
            var pending = doc.PrepareMediaRemovalReviewAsync(f.Package);
            Check(!pending.IsCompleted, "background review yields to its owner dispatcher without publishing a dialog result");
            doc.Undo(); dispatcher.DispatchOne();
            ExpectException<InvalidOperationException>(() => pending.GetAwaiter().GetResult(), "undo during background verification invalidates the returned review on the owner thread");
            Check(!doc.HasRequestedMediaRemovals && doc.Charts.Any(c => c.Audio == f.Slot) && File.Exists(f.FilePath),
                "background review never deletes or reacquires consent for a now-live reference");
        }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
    }

    private static void NewlySharedOnDisk(Fixture f)
    {
        var version = Hash(f.FilePath); var review = RequestRemoval(f);
        var collaborator = new EditorDocumentSession(); var disk = collaborator.Open(f.Package);
        disk.Execute(new AddChartCommand(NewChart("collaborator", f.Slot))); collaborator.Save(f.Package);
        ExpectException<IOException>(() => f.Doc.PrepareMediaRemovalReview(f.Package), "newly shared disk role is rejected before showing a final deletion prompt");
        ExpectException<IOException>(() => f.Session.Save(f.Package, review), "earlier confirmation does not authorize deleting a newly shared on-disk recording");
        Check(Hash(f.FilePath) == version && collaborator.Open(f.Package).Charts.Any(c => c.Id == "collaborator" && c.Audio == f.Slot),
            "new collaborator's actual reference and audio bytes are unchanged");
    }

    private static void FailedPublication(Fixture f)
    {
        var review = RequestRemoval(f); var hash = Hash(f.FilePath);
        try
        {
            V2PackageWriter.PublicationInterceptor = _ => throw new IOException("synthetic interruption");
            ExpectException<IOException>(() => f.Session.Save(f.Package, review), "a failed publication does not install the permanent undo barrier");
        }
        finally { V2PackageWriter.PublicationInterceptor = null; }
        f.Doc.Undo();
        Check(f.Doc.Charts.Any(c => c.Audio == f.Slot) && Hash(f.FilePath) == hash && !f.Doc.HasRequestedMediaRemovals,
            "failed save releases the temporary barrier; undo restores valid media");
    }

    private static void WhileWriting(Fixture f, EditorMediaRemovalReview? review, Action inspect)
    {
        using var started = new ManualResetEventSlim(false); using var release = new ManualResetEventSlim(false);
        var timeout = TimeSpan.FromSeconds(30); Task<EditorSaveResult>? save = null;
        try
        {
            V2PackageWriter.PublicationInterceptor = _ => { started.Set(); if (!release.Wait(timeout)) throw new TimeoutException(); };
            save = f.Session.SaveAsync(f.Package, review);
            if (!started.Wait(timeout)) { if (save.IsCompleted) save.GetAwaiter().GetResult(); throw new TimeoutException("No writer checkpoint."); }
            inspect();
        }
        finally { release.Set(); try { save?.GetAwaiter().GetResult(); } finally { V2PackageWriter.PublicationInterceptor = null; } }
    }

    private static void EditsDuringPermanentSave(Fixture f)
    {
        var doc = f.Doc; _ = RequestRemoval(f);
        AddTap(doc, "old-redo"); doc.Undo(); var review = doc.PrepareMediaRemovalReview(f.Package)!;
        WhileWriting(f, review, () =>
        {
            Check(!doc.CanUndo && !doc.CanRedo, "a confirmed in-flight deletion temporarily fences both old history branches");
            doc.Redo(); Check(!doc.SelectedChart.Notes.Any(n => n.Id == "old-redo"), "old redo entries cannot enter post-commit history during a destructive save");
            doc.Undo(); Check(!doc.Charts.Any(c => c.Audio == f.Slot), "undo cannot restore the soon-to-be-deleted recording while publication is in flight");
            var v = doc.ChangeVersion;
            ExpectException<InvalidOperationException>(() => doc.Execute(new AddChartCommand(NewChart("retarget", f.Slot))), "in-flight new commands cannot revive a reserved path");
            Check(doc.ChangeVersion == v && doc.Charts.Count == 1, "a command rejected by the lease is rolled back without entering history");
            AddTap(doc, "after-capture"); doc.Undo(); doc.Redo();
        });
        Check(!File.Exists(f.FilePath) && File.Exists(f.Audio) && doc.IsDirty && doc.CanUndo && !doc.HasRequestedMediaRemovals,
            "confirmed removal deletes only the approved path; new in-flight edits remain dirty and undoable");
        doc.Undo();
        Check(!doc.CanUndo && !doc.IsDirty && !doc.SelectedChart.Notes.Any(n => n.Id == "after-capture"), "undo reaches the published checkpoint but cannot pass the permanent barrier");
        doc.Redo(); AddTap(doc, "later"); doc.Undo(); f.Session.Save(f.Package);
        Check(f.Session.Open(f.Package).SelectedChart.Notes.Any(n => n.Id == "after-capture"), "ordinary future editing, undo and redo continue working");
    }

    private static void CopyRetainsSource(Fixture f)
    {
        _ = RequestRemoval(f); var dest = Path.Combine(Path.GetDirectoryName(f.Package)!, "edited copy");
        var review = f.Doc.PrepareMediaRemovalReview(dest)!;
        Check(review.IsSaveAs, "final Save As review distinguishes copying from deleting in the source");
        f.Session.Save(dest, review);
        Check(File.Exists(f.FilePath) && !File.Exists(Path.Combine(dest, f.Slot)) && !f.Doc.CanUndo,
            "confirmed Save As omits the reviewed file only from the working copy and fences its history");
    }

    private static void BindingRoundTrip(Fixture f)
    {
        var doc = f.Doc; var original = File.ReadAllBytes(f.IndexPath); var board = Path.GetDirectoryName(f.IndexPath)!;
        var show = Hash(Path.Combine(board, "show.uvsb")); var other = Hash(Path.Combine(board, "other.uvsb"));
        var impact = doc.InspectChartRename("hard", "renamed");
        Check(impact.Effect == EditorBindingEffect.Move && impact.Script == "show.uvsb" && impact.OtherBindings.SequenceEqual(["second"]) &&
            !doc.IsDirty && doc.CaptureStoryboardEdit() is null, "E8 impact preview is non-mutating and lists the exact binding and its shared users");
        Check(StoryboardValidation.CheckPack(f.Package, "hard").Charts.Single().Status == StoryboardChartCheckStatus.Valid, "source fixture has a working script binding");
        doc.Execute(new RenameChartCommand("hard", "renamed", "charts/renamed.json"));
        var edit = doc.CaptureStoryboardEdit()!; var map = StoryboardAttachmentIndex.Decode(edit.Edited);
        Check(Encoding.UTF8.GetString(edit.Edited) == Bound.Replace("\"hard\"", "\"renamed\"", StringComparison.Ordinal) &&
            edit.Original.SequenceEqual(original) && !map.ContainsKey("hard") && map["renamed"] == "show.uvsb" && map["taken"] == "other.uvsb" &&
            map["second"] == "show.uvsb" && File.ReadAllBytes(f.IndexPath).SequenceEqual(original), "only the exact old binding is moved, and not on disk before Save");
        doc.Undo(); Check(doc.CaptureStoryboardEdit() is null && !doc.IsDirty, "undo restores byte-exact original index and cleanliness");
        doc.Redo(); f.Session.Save(f.Package);
        Check(StoryboardValidation.CheckPack(f.Package, "renamed").Charts.Single().Status == StoryboardChartCheckStatus.Valid, "renamed saved difficulty remains bound for the existing read-only checker");
        doc.Execute(new CopyChartCommand("renamed", "copy", "charts/copy.json")); f.Session.Save(f.Package);
        Check(StoryboardValidation.CheckPack(f.Package, "copy").Charts.Single().Status == StoryboardChartCheckStatus.NotBound, "a copy does not silently share a Storyboard");
        doc.Execute(new RenameChartCommand("copy", "unbound", "charts/unbound.json"));
        Check(doc.CaptureStoryboardEdit() is null, "unbound exact IDs do not stage replacement bytes");
        doc.Execute(new DeleteChartCommand("renamed")); f.Session.Save(f.Package);
        map = StoryboardAttachmentIndex.Decode(File.ReadAllBytes(f.IndexPath));
        Check(!map.ContainsKey("renamed") && map["second"] == "show.uvsb" && map["taken"] == "other.uvsb" &&
            Hash(Path.Combine(board, "show.uvsb")) == show && Hash(Path.Combine(board, "other.uvsb")) == other,
            "chart deletion removes only its key; shared and unrelated scripts survive byte-for-byte");
        doc.Undo(); f.Session.Save(f.Package);
        Check(StoryboardValidation.CheckPack(f.Package, "renamed").Charts.Single().Status == StoryboardChartCheckStatus.Valid,
            "ordinary deletion can be undone after saving, including the original binding");
    }

    private static void BindingReviewAcrossWindows(Fixture f)
    {
        var second = new EditorDocumentSession(); var theirs = second.Open(f.Package);
        foreach (var doc in new[] { f.Doc, theirs }) doc.Execute(new RenameChartCommand("hard", "renamed", "charts/renamed.json"));
        f.Doc.SelectChart("second"); AddTap(f.Doc, "local-change"); second.Save(f.Package);
        var bytes = File.ReadAllBytes(f.IndexPath);
        var review = Review(f);
        var merged = f.Session.ResolveDiskReviewAsync(review, EditorConflictResolution.Merge).GetAwaiter().GetResult();
        Check(merged.CaptureStoryboardEdit() is null && merged.Charts.Single(c => c.Id == "second").Notes.Any(n => n.Id == "local-change"),
            "identical bound renames already published by another window merge without replaying the stale index patch");
        f.Session.Save(f.Package);
        Check(bytes.SequenceEqual(File.ReadAllBytes(f.IndexPath)) && StoryboardValidation.CheckPack(f.Package, "renamed").Charts.Single().Status == StoryboardChartCheckStatus.Valid,
            "merged save retains the disk index verbatim and resolves the renamed chart");

        merged.Execute(new DeleteChartCommand("renamed"));
        var different = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("show.uvsb", "other.uvsb", StringComparison.Ordinal));
        File.WriteAllBytes(f.IndexPath, different); var conflict = Review(f);
        ExpectException<InvalidOperationException>(() => f.Session.ResolveDiskReviewAsync(conflict, EditorConflictResolution.Merge).GetAwaiter().GetResult(),
            "divergent source binding blocks merge rather than silently losing the other author's edit");
        Check(ReferenceEquals(f.Doc, merged) && merged.IsDirty && merged.CanUndo && different.SequenceEqual(File.ReadAllBytes(f.IndexPath)),
            "binding conflict changes neither the session nor disk");
    }

    private static EditorDiskReview Review(Fixture f)
    {
        try { f.Session.Save(f.Package); }
        catch (EditorDiskChangedException changed) { return changed.Review; }
        throw new InvalidOperationException("Expected a disk review before publication.");
    }

    private static void NewExternalBindingBlocksCopy(Fixture f)
    {
        f.Doc.Execute(new CopyChartCommand("hard", "new-copy", "charts/new-copy.json"));
        Directory.CreateDirectory(Path.GetDirectoryName(f.IndexPath)!);
        var orphan = "{\"version\":0,\"charts\":{\"new-copy\":\"orphan.uvsb\"}}"u8.ToArray();
        File.WriteAllBytes(f.IndexPath, orphan);
        var review = Review(f);
        ExpectException<IOException>(() => f.Session.ResolveDiskReviewAsync(review, EditorConflictResolution.Merge).GetAwaiter().GetResult(),
            "an index first appearing after the local copy cannot make the new chart inherit a script");
        Check(f.Doc.IsDirty && f.Doc.CanUndo && File.ReadAllBytes(f.IndexPath).SequenceEqual(orphan) &&
            !File.Exists(Path.Combine(f.Package, "charts/new-copy.json")), "orphan guard does not partially publish the copy");
    }

    private static void ExistingIndexSpelling(Fixture f)
    {
        var board = Path.GetDirectoryName(f.IndexPath)!;
        // Two moves force the case change even on ordinary Windows volumes.
        var temp = Path.Combine(board, "old-name.tmp");
        var alias = Path.Combine(board, "INDEX.JSON");
        File.Move(f.IndexPath, temp); File.Move(temp, alias);
        if (!File.Exists(f.IndexPath)) return; // case-sensitive Windows directory
        var original = File.ReadAllBytes(alias);
        var doc = f.Session.Open(f.Package); doc.Execute(new RenameChartCommand("hard", "renamed", "charts/renamed.json"));
        var copy = Path.Combine(Path.GetDirectoryName(f.Package)!, "bound-copy");
        f.Session.Save(copy);
        Check(File.ReadAllBytes(alias).SequenceEqual(original) && Directory.GetFiles(Path.Combine(copy, "storyboard")).Any(p => Path.GetFileName(p) == "INDEX.JSON") &&
            StoryboardValidation.CheckPack(copy, "renamed").Charts.Single().Status == StoryboardChartCheckStatus.Valid,
            "Save As updates the recognized binding without changing its spelling or the source package");
        doc.Execute(new DeleteChartCommand("renamed")); f.Session.Save(copy);
        Check(!StoryboardAttachmentIndex.Decode(File.ReadAllBytes(Path.Combine(copy, "storyboard", "INDEX.JSON"))).ContainsKey("renamed"),
            "in-place journal likewise addresses the real index after Save As");
    }

    private static void BindingDuringSave(Fixture f)
    {
        var doc = f.Doc; doc.Execute(new RenameChartCommand("hard", "first", "charts/first.json"));
        WhileWriting(f, null, () => doc.Execute(new RenameChartCommand("first", "later", "charts/later.json")));
        var edit = doc.CaptureStoryboardEdit()!;
        Check(doc.IsDirty && StoryboardAttachmentIndex.Decode(edit.Original).ContainsKey("first") &&
            StoryboardAttachmentIndex.Decode(edit.Edited).ContainsKey("later") && File.ReadAllBytes(f.IndexPath).SequenceEqual(edit.Original),
            "save completion advances only the captured binding baseline and preserves the newer rename");
        f.Session.Save(f.Package); Check(StoryboardValidation.CheckPack(f.Package, "later").Charts.Single().Status == StoryboardChartCheckStatus.Valid,
            "the next save publishes the newer binding, not the older source index");
    }

    private static void UnknownAndConflictingIndexes(Fixture f)
    {
        var doc = f.Doc; var version = doc.ChangeVersion;
        Check(doc.InspectChartRename("hard", "taken").Effect == EditorBindingEffect.Conflict, "a pre-existing orphan target binding is a conflict, not a destination slot");
        ExpectException<InvalidOperationException>(() => doc.Execute(new RenameChartCommand("hard", "taken", "charts/new.json")), "rename cannot overwrite an unrelated bound ID");
        ExpectException<InvalidOperationException>(() => doc.Execute(new CopyChartCommand("hard", "taken", "charts/new.json")), "a fresh copy cannot inadvertently activate an orphan binding");
        ExpectException<InvalidOperationException>(() => doc.Execute(new AddChartCommand(NewChart("taken", null))), "fresh difficulty creation cannot activate an orphan binding either");
        Check(!doc.IsDirty && doc.ChangeVersion == version, "rejected unknown-ID changes do not create history");
        var original = File.ReadAllBytes(f.IndexPath);
        var projection = EditorDocument.FromPackage(f.Package, doc.BuildPackSnapshot(), doc.BuildAllChartSnapshots());
        Check(projection.InspectChartRename("hard", "new").Effect == EditorBindingEffect.NotLoaded, "a chart-only projection of an existing attachment is not an unbound package");
        projection.LoadStoryboardIndex(null, "synthetic access error");
        ExpectException<InvalidOperationException>(() => projection.Execute(new DeleteChartCommand("hard")), "cannot delete a chart by assuming an unread index is empty");
        doc.Execute(new RenameChartCommand("hard", "renamed", "charts/new.json"));
        projection = EditorDocument.FromPackage(f.Package, doc.BuildPackSnapshot(), doc.BuildAllChartSnapshots());
        projection.LoadStoryboardIndex(original);
        var edit = doc.CaptureStoryboardEdit()!;
        ExpectException<InvalidOperationException>(() => projection.RestoreStoryboardIndex([.. original, (byte)' '], edit.Edited),
            "recovery cannot apply a local edit to a different disk byte generation");
        projection.RestoreStoryboardIndex(edit.Original, edit.Edited);
        Check(projection.IsDirty && projection.CaptureStoryboardEdit()!.Edited.SequenceEqual(edit.Edited) && !projection.HasRequestedMediaRemovals,
            "binding edit recovery retains the original baseline without mounting deletion consent");
    }

    private static void InvalidIndex(Fixture f)
    {
        var doc = f.Doc; var original = File.ReadAllBytes(f.IndexPath);
        Check(doc.InspectChartRename("hard", "new").Effect == EditorBindingEffect.Invalid && doc.InspectChartDeletion("second").Binding.Blocked,
            "duplicate keys yield an invalid index, distinct from absent and not loaded");
        ExpectException<InvalidOperationException>(() => doc.Execute(new RenameChartCommand("hard", "new", "charts/new.json")), "invalid index is never repaired or blindly replaced");
        AddTap(doc, "ordinary"); doc.Execute(new RenameChartCommand("hard", "hard", "charts/moved.json")); f.Session.Save(f.Package);
        Check(File.ReadAllBytes(f.IndexPath).SequenceEqual(original), "ordinary note edits and file-only renames preserve an invalid attachment byte-for-byte");
    }
}
