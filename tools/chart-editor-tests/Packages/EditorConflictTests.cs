using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;
using static EditorTestSupport;

internal static class EditorConflictTests
{
    internal static void Run()
    {
        WithExternalResources(SamePathMediaRace);
        WithExternalResources(UnknownChartMedia);
        WithExternalResources(ReviewedPublication);
        WithExternalResources((root, audio, cover) =>
        {
            var dir = Path.Combine(root, "work"); var remote = new EditorDocumentSession();
            var chart = remote.CreateDraft(BuildDraftRequest(audio, cover)); remote.Save(dir);
            var local = new EditorDocumentSession(); var original = local.Open(dir); AddTap(original,"local-beat");
            chart.Execute(new RenameChartCommand("hard", "hard", "moved/by-other-window.json")); remote.Save(dir);
            var review = Conflict(local, dir); var diskGeneration = V2PackageWriter.GetGeneration(dir);
            ExpectException<IOException>(() => local.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite).GetAwaiter().GetResult(),
                "known difficulty ID is not permission to remove a new chart filepath introduced by another window");
            Check(local.Document == original && original.IsDirty && V2PackageWriter.GetGeneration(dir) == diskGeneration,
                "declined external move leaves the newly discovered file and local history intact");
            local.ResolveDiskReviewAsync(review, EditorConflictResolution.Merge).GetAwaiter().GetResult(); local.Save(dir);
            var kept = remote.Open(dir); Check(kept.SelectedChart.File == "moved/by-other-window.json" && kept.SelectedChart.Notes.Single().Id == "local-beat",
                "three-way merge keeps the other window's moved file and applies the independent local note");
        });
        WithExternalResources((root, audio, cover) =>
        {
            var dir = Path.Combine(root, "work"); var a = new EditorDocumentSession();
            var first = a.CreateDraft(BuildDraftRequest(audio, cover)); a.Save(dir);
            Check(!first.HasUnsavedChanges && !first.IsUnpersisted && a.Open(dir).SelectedChart.Notes.Count == 0,
                "first Ctrl+S persists the real empty directory package, reopened editable and clean");
            Check(!a.CheckPlayabilityAsync().GetAwaiter().GetResult().Passed && !a.Document!.IsDirty,
                "strict validation of saved work fails without changing its dirty state");
            ExpectException<V2DiagnosticException>(() => V2JsonDecoder.DecodeChartFile(Path.Combine(dir, a.Document!.SelectedChart.File)),
                "default strict consumer still rejects empty work");
            ExpectException<V2DiagnosticException>(() => a.WriteExportSnapshotAsync(Path.Combine(root,"movie")).GetAwaiter().GetResult(),
                "movie export of an empty selected chart is strict and does not write a snapshot");
            AddTap(a.Document!, "base-note"); a.Save(dir);
            Check(a.CheckPlayabilityAsync().GetAwaiter().GetResult().Passed, "adding a main judgement makes this fixture playable");
            var b = new EditorDocumentSession(); var theirs = a.Document!; var mine = b.Open(dir);
            theirs.Execute(new EditPackMetadataCommand(theirs.PackId, "Title on disk", theirs.Artist));
            AddTap(theirs, "disk-tap"); theirs.Execute(new CopyChartCommand("hard", "new-on-disk", "charts/remote.json")); a.Save(dir);
            mine.Execute(new EditPackMetadataCommand(mine.PackId, mine.Title, "Artist in memory")); AddTap(mine, "draft-tap");
            var review = Conflict(b, dir); var diskBefore = V2PackageWriter.GetGeneration(dir);
            Check(b.Document == mine && mine.CanUndo && mine.IsDirty, "default save neither overwrites nor discards the stale draft");
            var merged = b.ResolveDiskReviewAsync(review, EditorConflictResolution.Merge).GetAwaiter().GetResult();
            Check(merged.IsDirty && merged.Title == "Title on disk" && merged.Artist == "Artist in memory" && merged.Charts.Count == 2 &&
                merged.SelectedChart.Notes.Select(n => n.Id).ToHashSet().SetEquals(["base-note", "disk-tap", "draft-tap"]) &&
                diskBefore == V2PackageWriter.GetGeneration(dir), "three-way merge keeps independent fields, same-track additions and an unseen difficulty without publishing");
            b.Save(dir); a.Open(dir); b.Open(dir);
            var old = b.Document!;
            a.Document!.Execute(new EditPackMetadataCommand(old.PackId, "A wins on disk", old.Artist)); a.Save(dir);
            old.Execute(new EditPackMetadataCommand(old.PackId, "B wants this title", old.Artist));
            review = Conflict(b, dir);
            ExpectException<IOException>(() => b.ResolveDiskReviewAsync(review, EditorConflictResolution.Merge).GetAwaiter().GetResult(),
                "same-field conflict is not auto-resolved");
            Check(ReferenceEquals(b.Document, old) && old.IsDirty && new EditorDocumentSession().Open(dir).Title == "A wins on disk",
                "failed merge preserves both authors and old undo history");
            ExpectException<IOException>(() => b.PublishReviewedAsync(review, dir, EditorReviewedSave.SaveCopy).GetAwaiter().GetResult(), "save-copy never authorizes the source");
            var occupied = Path.Combine(root,"occupied"); Directory.CreateDirectory(occupied); File.WriteAllText(Path.Combine(occupied,"keep"),"notes");
            ExpectException<IOException>(() => b.PublishReviewedAsync(review, occupied, EditorReviewedSave.SaveCopy).GetAwaiter().GetResult(), "failed conflict copy does not replace the old baseline");
            _ = Conflict(b, dir);
            var dest = Path.Combine(root, "safe-copy"); b.PublishReviewedAsync(review, dest, EditorReviewedSave.SaveCopy).GetAwaiter().GetResult();
            Check(b.Document!.PackageDirectory == dest && b.Document.Title == "B wants this title" && a.Open(dir).Title == "A wins on disk",
                "saving a draft copy never overwrites the other author's source");

            b.Open(dir); var local = b.Document!; AddTap(local,"my-latest");
            a.Document!.Execute(new CopyChartCommand("hard", "later", "later.json")); a.Save(dir);
            review = Conflict(b, dir); a.Document.Execute(new EditPackMetadataCommand(local.PackId,"newer still",local.Artist)); a.Save(dir);
            ExpectException<IOException>(() => b.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite).GetAwaiter().GetResult(),
                "explicit overwrite consent expires on another disk generation");
            review = Conflict(b, dir); b.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite).GetAwaiter().GetResult();
            var reopened = a.Open(dir);
            Check(reopened.Title == local.Title && reopened.Charts.Any(c => c.Id == "later") && reopened.SelectedChart.Notes.Any(n => n.Id == "my-latest"),
                "deliberate overwrite restores the reviewed local title without deleting a never-loaded chart");

            var manuscript = Path.Combine(dir,"notes.json"); File.WriteAllText(manuscript,"untouched");
            b.Document!.Execute(new RenameChartCommand("hard","hard","notes.json"));
            ExpectException<IOException>(() => b.Save(dir), "safe relative path does not convey ownership of an author manuscript");
            Check(File.ReadAllText(manuscript)=="untouched" && b.Document.IsDirty, "unmanaged manuscript survived the attempted collision");
            b.Document.Undo(); b.Save(dir); // Independent sidecars are not themselves a conflict or deletion authorization.
            var doc = b.Open(dir); doc.Execute(new MoveNoteCommand("base-note", ExactBarTime.FromFraction(200,1), 2, 1));
            b.Save(dir); Check(!b.CheckPlayabilityAsync().GetAwaiter().GetResult().Passed && b.Open(dir).SelectedChart.Notes.Any(n => n.Time.Bar == 200),
                "work beyond the recording duration survives Save/reopen but fails strict duration checks");
            var sketchAudio = Path.Combine(root, "unmixed.wav"); File.WriteAllText(sketchAudio, "audio still being prepared");
            var w = new EditorDocumentSession(); var sketch = w.CreateDraft(BuildDraftRequest(sketchAudio)); AddTap(sketch,"marked");
            var loose = Path.Combine(root,"sketch"); w.Save(loose); w.Open(loose);
            Check(File.ReadAllBytes(w.ResolveDigestAudio()!).SequenceEqual(File.ReadAllBytes(sketchAudio)) &&
                !w.CheckPlayabilityAsync().GetAwaiter().GetResult().Passed, "author save retains actual work media; explicit validation rejects unplayable bytes");
            ExpectException<V2DiagnosticException>(() => w.WriteExportSnapshotAsync(Path.Combine(root,"invalid-audio-export")).GetAwaiter().GetResult(),
                "strict rendering snapshot rejects invalid recording bytes even after a successful author save");
        });
    }

    private static void ReviewedPublication(string root, string audio, string cover)
    {
        var a = new EditorDocumentSession(); var disk = a.CreateDraft(BuildDraftRequest(audio, cover));
        var dir = Path.Combine(root, "work"); a.Save(dir);
        var b = new EditorDocumentSession(); var mine = b.Open(dir);
        disk.Execute(new EditPackMetadataCommand(disk.PackId, "disk", disk.Artist)); a.Save(dir);
        AddTap(mine, "local"); var review = Conflict(b, dir); var generation = V2PackageWriter.GetGeneration(dir);
        var cancelled = b.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite, (_, _) => Task.FromResult(false)).GetAwaiter().GetResult();
        Check(cancelled is null && b.Document == mine && mine.CanUndo && mine.IsDirty && V2PackageWriter.GetGeneration(dir) == generation,
            "declining the candidate format leaves the original undo, stale baseline and disk intact");
        V2PackageWriter.PublicationInterceptor = _ => throw new IOException("synthetic interrupted overwrite");
        try { ExpectException<IOException>(() => b.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite).GetAwaiter().GetResult(), "reviewed overwrite failed during publication"); }
        finally { V2PackageWriter.PublicationInterceptor = null; }
        Check(b.Document == mine && mine.CanUndo && mine.IsDirty && V2PackageWriter.GetGeneration(dir) == generation,
            "failed reviewed overwrite rolls back disk and does not rebase the live authoring session");
        _ = Conflict(b, dir);
        ExpectException<EditorDiskChangedException>(() => b.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite, (_, _) =>
        { File.WriteAllText(Path.Combine(dir, "later.txt"), "author notes"); return Task.FromResult(true); }).GetAwaiter().GetResult(),
            "even an unrelated file arriving after review requires fresh explicit overwrite consent");
        review = Conflict(b, dir);
        using var staged = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        V2PackageWriter.PublicationInterceptor = _ => { staged.Set(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); };
        var publication = b.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite);
        try
        {
            if (!staged.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Review did not reach publication");
            AddTap(mine, "during-overwrite");
        }
        finally { release.Set(); try { publication.GetAwaiter().GetResult(); } finally { V2PackageWriter.PublicationInterceptor = null; } }
        Check(publication.Result is { DocumentAdopted: false } && b.Document == mine && mine.CanUndo && mine.IsDirty &&
            mine.SelectedChart.Notes.Any(n => n.Id == "during-overwrite") && a.Open(dir).SelectedChart.Notes.Select(n => n.Id).SequenceEqual(["local"]),
            "durable overwrite reports exactly what was saved without adopting over a newer edit");
    }

    private static void UnknownChartMedia(string root, string audio, string cover)
    {
        var a = new EditorDocumentSession(); var author = a.CreateDraft(BuildDraftRequest(audio, cover)); AddTap(author, "beat");
        var dir = Path.Combine(root,"project"); a.Save(dir); var b = new EditorDocumentSession(); var stale = b.Open(dir);
        var take = Path.Combine(root,"take.wav"); var bytes = File.ReadAllBytes(audio); bytes[^1] ^= 77; File.WriteAllBytes(take,bytes);
        author.Execute(new ReplaceChartResourceCommand(author.SelectedChartId,true,false,"recordings/take.wav",take));
        author.Execute(new CopyChartCommand(author.SelectedChartId,"outside","outside.json")); a.Save(dir);
        stale.Execute(new EditPackMetadataCommand(stale.PackId,"local title",stale.Artist));
        b.PublishReviewedAsync(Conflict(b,dir), dir, EditorReviewedSave.Overwrite).GetAwaiter().GetResult();
        var installed=a.Open(dir); var outside=installed.Charts.Single(c=>c.Id=="outside");
        Check(outside.Audio=="recordings/take.wav" && installed.Audio=="audio.wav" && File.ReadAllBytes(Path.Combine(dir,outside.Audio!)).SequenceEqual(bytes),
            "overwriting known metadata preserves a newly discovered difficulty's inherited original recording");
        b.Open(dir); var mine=b.Document!;
        installed.SelectChart("hard"); installed.Execute(new CopyChartCommand("hard","uses-original","another.json")); a.Save(dir);
        EditorPackageSettings.Apply(mine,mine.SelectedChartId,EditorDifficultyWorkflowTests.Settings(mine) with { PackAudioSource=take });
        var review=Conflict(b,dir); var original=File.ReadAllBytes(Path.Combine(dir,"audio.wav"));
        ExpectException<IOException>(()=>b.PublishReviewedAsync(review, dir, EditorReviewedSave.Overwrite).GetAwaiter().GetResult(),
            "explicit overwrite cannot silently replace audio now shared by a never-loaded difficulty");
        Check(b.Document==mine && mine.IsDirty && original.SequenceEqual(File.ReadAllBytes(Path.Combine(dir,"audio.wav"))),
            "unseen reference conflict preserves disk and the pending local replacement");
    }

    private static void SamePathMediaRace(string root, string audio, string cover)
    {
        var session = new EditorDocumentSession(); var doc = session.CreateDraft(BuildDraftRequest(audio, cover));
        AddTap(doc, "key"); var dir = Path.Combine(root, "package"); session.Save(dir);
        var external = Path.Combine(root, "mix.wav"); var bytes = File.ReadAllBytes(audio);
        void Pick(int value)
        {
            bytes[^1] = (byte)value; File.WriteAllBytes(external, bytes);
            EditorPackageSettings.Apply(doc, doc.SelectedChartId, EditorDifficultyWorkflowTests.Settings(doc) with { PackAudioSource = external });
        }
        Pick(21); var when = File.GetLastWriteTimeUtc(external);
        using var arrived = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        V2PackageWriter.PublicationInterceptor = _ => { arrived.Set(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); };
        var saving = session.SaveAsync(dir);
        try
        {
            if (!arrived.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Writer never reached staged media");
            Pick(37); File.SetLastWriteTimeUtc(external, when);
        }
        finally { release.Set(); try { saving.GetAwaiter().GetResult(); } finally { V2PackageWriter.PublicationInterceptor = null; } }
        Check(doc.IsDirty && doc.PendingResourceReplacements.Single().ExternalSourcePath == external &&
            File.ReadAllBytes(Path.Combine(dir,doc.Audio!))[^1]==21, "committing old bytes cannot clear a newer same-path import with identical length and timestamp");
        session.Save(dir);
        Check(!doc.IsDirty && doc.PendingResourceReplacements.Count==0 && File.ReadAllBytes(Path.Combine(dir,doc.Audio!))[^1]==37,
            "next save commits exactly the reselected recording, then clears its generation");
    }

    private static EditorDiskReview Conflict(EditorDocumentSession session, string dir)
    {
        try { session.Save(dir); }
        catch (EditorDiskChangedException e) { return e.Review; }
        throw new InvalidOperationException("stale session silently wrote the package");
    }
}
