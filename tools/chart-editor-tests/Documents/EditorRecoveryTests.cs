using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;
using static EditorTestSupport;

/// <summary>Only generated charts, PCM, a one-pixel image, and a private writer registry. No UI/game/author programs.</summary>
internal static class EditorRecoveryTests
{
    private const string Prefix = "du-author-recovery-";
    private const string Marker = "isolated-recovery-fixture";
    internal static void Run()
    {
        var root = Path.Combine(Path.GetFullPath(Path.GetTempPath()), Prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, Marker), Path.GetFileName(root));
        var old = WriterTransaction.TestRegistry;
        try
        {
            WriterTransaction.TestRegistry = Path.Combine(root, "writer-receipts");
            PackageCaptureConsistency(Path.Combine(root, "read-consistency"));
            DraftAndDamage(Path.Combine(root, "draft"));
            FailedImport(Path.Combine(root, "unavailable"));
            ImportIdentityAndIntegrity(Path.Combine(root, "import-identity"));
            FailedSettingsPreserveProtectedImport(Path.Combine(root, "settings-rollback"));
            FenceInflight(Path.Combine(root, "barrier"));
            IndependentSessionsAndDeletion(Path.Combine(root, "two-windows"));
            CrashBoundary(root, "prepared");
            CrashBoundary(root, "published");
            Console.WriteLine("AUTHOR RECOVERY PASS");
        }
        finally
        {
            EditorRecoveryLease.CheckpointForTest = null;
            EditorDiskBaseline.ReadCheckpointForTest = null;
            WriterTransaction.TestRegistry = old;
            RequireSuite(root);
            Directory.Delete(root, recursive: true);
        }
    }

    private static void RequireSuite(string root)
    {
        var name = Path.GetFileName(root);
        if (Path.GetFullPath(Path.GetDirectoryName(root)!) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) ||
            !name.StartsWith(Prefix, StringComparison.Ordinal) || !Guid.TryParseExact(name[Prefix.Length..], "N", out _) ||
            File.ReadAllText(Path.Combine(root, Marker)) != name) throw new IOException("Refusing non-fixture path.");
        RecoveryFiles.NoLinks(root);
    }

    private static (EditorDocumentSession Session, string Audio, string Cover) New(string dir)
    {
        Directory.CreateDirectory(dir);
        var audio = Path.Combine(dir, "private-original-recording.wav");
        var cover = Path.Combine(dir, "private-original-artwork.png");
        Wave(audio, 5);
        File.WriteAllBytes(cover, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGMI2HLnPwAGGALgxtfrgAAAAABJRU5ErkJggg=="));
        var session = new EditorDocumentSession();
        session.CreateDraft(BuildDraftRequest(audio, cover) with { Title = "First complete draft" });
        AddTap(session.Document!, "original-tap");
        return (session, audio, cover);
    }

    private static void Wave(string file, int seed)
    {
        const int rate = 8000;
        using var w = new BinaryWriter(File.Create(file));
        w.Write("RIFF"u8); w.Write(36 + rate * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(rate * 2);
        for (var i = 0; i < rate; i++) w.Write((short)((i * seed) % 800 - 400));
    }

    private static void AddEmpty(EditorDocumentSession session, string id)
    {
        var chart = new EditableChart { Id = id, File = $"charts/{id}.json", Difficulty = V2Difficulty.Normal, Level = 3, AudioOffsetSec = -.0125 };
        chart.Charters.Add("Synthetic author"); chart.Bpms.Add(new EditableBpm { Time = ExactBarTime.Zero, Bpm = 144 });
        session.AddChart(chart);
    }

    private static void Title(EditorDocumentSession session, string title)
    {
        var doc = session.Document!;
        doc.Execute(new EditPackMetadataCommand(doc.PackId, title, doc.Artist));
    }
    private static void Tick(EditorDocumentSession session, EditorRecoveryStore store) => session.CheckpointRecoveryAsync(store).GetAwaiter().GetResult();
    private static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
    private static string[] Snapshots(string slot) => Directory.GetFiles(slot, "g-*.draft").OrderDescending(StringComparer.Ordinal).ToArray();

    private static void PackageCaptureConsistency(string dir)
    {
        var (session, _, _) = New(dir);
        var package = Path.Combine(dir, "package");
        session.Save(package);
        var original = session.Document!;
        var binding = Path.Combine(package, "storyboard/index.json");
        Directory.CreateDirectory(Path.GetDirectoryName(binding)!);
        File.WriteAllText(binding, "{\"version\":0,\"charts\":{\"hard\":\"show.uvsb\"}}");
        var before = V2PackageWriter.GetGeneration(package);
        var write = BuildWriteRequest(original, package, package) with
        {
            Pack = original.BuildPackSnapshot() with { Title = "Second committed generation" }, Editable = true,
        };
        var attempted = false;
        EditorDiskBaseline.ReadCheckpointForTest = (_, relative) =>
        {
            if (relative is not null) return;
            attempted = true;
            // The owner is this thread; exercise the real writer from a distinct thread.
            Task.Factory.StartNew(() => ExpectException<IOException>(() => V2PackageWriter.Write(write),
                "a cooperating writer cannot publish between the tree scan and actual reads"),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).GetAwaiter().GetResult();
        };
        EditorDiskBaseline read;
        try { read = EditorDiskBaseline.Capture(package); }
        finally { EditorDiskBaseline.ReadCheckpointForTest = null; }
        Check(attempted && read.Generation == before && read.Image.Pack.Title == original.Title &&
            Hash(Path.Combine(package, original.Audio!)).Equals(read.MediaHashes[original.Audio!], StringComparison.OrdinalIgnoreCase) &&
            read.StoryboardIndex!.SequenceEqual(File.ReadAllBytes(binding)), "a capture adopts one tree, graph, media fingerprint and index");
        Check(V2PackageWriter.Write(write).SourceGeneration != before, "the distinct writer can publish after the capture releases its lease");
        before = V2PackageWriter.GetGeneration(package);

        foreach (var relative in new[] { "meta.json", original.SelectedChart.File, "storyboard/index.json" })
        {
            var target = Path.Combine(package, relative);
            var initial = File.ReadAllBytes(target);
            var substituteRead = false;
            EditorDiskBaseline.ReadCheckpointForTest = (_, path) =>
            {
                // An uncooperative file editor presents different but legal JSON and restores the
                // original before the final tree hash. Only the adopted buffer's hash catches it.
                if (path is null) File.WriteAllBytes(target, [.. initial, 32]);
                else if (path == relative) { File.WriteAllBytes(target, initial); substituteRead = true; }
            };
            try
            {
                ExpectException<V2PackageGenerationConflictException>(() => session.Open(package),
                    "external ABA is detected from the actual read bytes: " + relative);
            }
            finally { EditorDiskBaseline.ReadCheckpointForTest = null; }
            Check(substituteRead && session.Document == original && V2PackageWriter.GetGeneration(package) == before,
                "neither matching outer tree hash nor a successful parse can make a mismatched buffer the session baseline");
        }
        Check(session.Open(package).Title == "Second committed generation", "retry opens the consistent disk package");
    }

    private static void DraftAndDamage(string dir)
    {
        var (session, audio, cover) = New(dir);
        var store = new EditorRecoveryStore(Path.Combine(dir, "profile"));
        var doc = session.Document!;
        AddEmpty(session, "unfinished");
        var replacement = Path.Combine(dir, "newly-selected-unique.wav"); Wave(replacement, 17);
        doc.Execute(new ReplaceChartResourceCommand("unfinished", false, false, "audio/unfinished.wav", replacement));
        var sourceHash = Hash(replacement); var coverHash = Hash(cover); var defaultHash = Hash(audio);
        var version = doc.ChangeVersion;
        Tick(session, store);
        var id = session.RecoverySessionId!.Value;
        var slot = Path.Combine(store.Root, id.ToString("N"));
        Check(doc.IsDirty && doc.ChangeVersion == version && doc.CanUndo && doc.IsUnpersisted && !File.Exists(Path.Combine(dir,"meta.json")),
            "checkpoint changes neither editing state nor a formal package");
        Check(store.TryClaim(id) is null, "a second owner cannot open, restore or discard the active slot");
        var first = Snapshots(slot).Single(); var times = Directory.GetFiles(slot, "b-*").ToDictionary(f => f, File.GetLastWriteTimeUtc);
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(first)).Contains(Path.GetFileName(replacement), StringComparison.Ordinal),
            "external picker paths are not persisted as media sources");
        Title(session, "Newer graph"); Tick(session, store);
        Check(Snapshots(slot).Length == 2 && times.Count == 3 && times.All(kv => kv.Value == File.GetLastWriteTimeUtc(kv.Key)),
            "two complete graphs share three unchanged raw media blobs without recopying");
        session.EndRecovery(discard: false);
        using (var later = store.TryClaim(id)!) Check(later.Inspect()!.Title == "Newer graph", "later releases the claim and keeps the newest draft");
        File.WriteAllText(Snapshots(slot)[0], "damaged newest graph");
        File.Delete(audio); File.Delete(replacement); File.Delete(cover);
        var claim = store.TryClaim(id)!;
        var candidate = claim.Inspect()!;
        Check(candidate.CanRestore && candidate.UsedPrevious && candidate.DocumentVersion == version && candidate.Title == "First complete draft",
            "bad newest graph falls back to the previous intact version");
        var reopened = new EditorDocumentSession();
        var restored = reopened.RestoreRecovery(candidate);
        Check(restored.IsUnpersisted && restored.IsDirty && restored.PackageDirectory is null && !restored.CanUndo && restored.SelectedChartId == "unfinished" &&
            restored.Charts.Count == 2 && restored.SelectedChart.Notes.Count == 0 && restored.Charts.Single(c=>c.Id=="hard").Notes.Count == 1,
            "explicit restore opens a dirty detached copy with playable and empty difficulties, no history/delete authority");
        Check(Hash(reopened.ResolveDigestAudio()!) == sourceHash && restored.PendingResourceReplacements.Any(m =>
            m.PackageRelativePath == restored.Cover && Hash(m.ExternalSourcePath) == coverHash) && restored.PendingResourceReplacements.Any(m =>
            m.PackageRelativePath == restored.Audio && Hash(m.ExternalSourcePath) == defaultHash), "new import, first-save audio and cover survive complete loss of external files");
        Check(!reopened.CheckPlayabilityAsync().GetAwaiter().GetResult().Passed, "empty working difficulty still fails the explicit strict/playability check");
        Title(reopened, "Continue after fallback"); Tick(reopened, store);
        Check(Snapshots(slot).Length == 2 && Snapshots(slot).Contains(first), "first edit after damage repairs the pair without retaining the broken fallback");
        var saved = Path.Combine(dir, "explicit-copy");
        reopened.Save(saved);
        Check(Hash(Path.Combine(saved, "audio/unfinished.wav")) == sourceHash && Hash(Path.Combine(saved, restored.Audio!)) == defaultHash &&
            Hash(Path.Combine(saved, restored.Cover!)) == coverHash, "only explicitly saving the restored document creates a formal copy; all media bytes match");
        reopened.EndRecovery(discard: true);
        Check(store.TryClaim(id) is null, "discard/accepted close makes this slot unavailable");
    }

    private static void FailedImport(string dir)
    {
        var (session, audio, _) = New(dir);
        var store = new EditorRecoveryStore(Path.Combine(dir, "prefs"));
        session.Document!.Execute(new EditPreviewCommand(true, null, 2, 8)); // Valid live fields; outside the one-second recording's playback interval.
        Tick(session, store);
        var id = session.RecoverySessionId!.Value;
        var slot = Path.Combine(store.Root, id.ToString("N"));
        var original = Snapshots(slot).Single();
        var missing = Path.Combine(dir, "disappeared.wav"); Wave(missing, 8);
        session.Document!.Execute(new ReplaceChartResourceCommand("hard", true, false, "audio.wav", missing));
        File.Delete(missing);
        ExpectException<IOException>(() => Tick(session, store), "a first capture of a missing new import reports failure instead of pretending to have its bytes");
        Check(session.Document.IsDirty && Snapshots(slot).SequenceEqual([original]), "failure preserves the previous published graph and dirty work");
        session.EndRecovery(false);
        using var claim = store.TryClaim(id)!;
        var last = claim.Inspect()!;
        Check(last.CanRestore, "the last complete media set is recoverable after a failed new import");
        var receiver = new EditorDocumentSession();
        Check(receiver.RestoreRecovery(last).Preview == new V2Preview(2, 8) && !receiver.CheckPlayabilityAsync().GetAwaiter().GetResult().Passed,
            "recovery preserves an unfinished audio preview interval instead of silently fixing it or requiring strict admission");
        receiver.EndRecovery(false);
        File.WriteAllText(Path.Combine(slot, "scope"), "torn pointer");
        using var damaged = store.TryClaim(id)!;
        Check(damaged.Inspect() is { CanRestore: false }, "a damaged mandatory scope fails closed, never falling through a prior deletion fence");
        damaged.Discard();
        Check(File.Exists(audio), "discard never removes the author's external original");
    }

    private static void ImportIdentityAndIntegrity(string dir)
    {
        var (session, source, _) = New(dir); var store = new EditorRecoveryStore(Path.Combine(dir, "profile"));
        var doc = session.Document!;
        var chosen = Path.Combine(dir, "selected.wav"); Wave(chosen, 13); var time = File.GetLastWriteTimeUtc(chosen);
        void Choose() => doc.Execute(new ReplaceChartResourceCommand("hard", true, false, doc.Audio!, chosen));
        Choose(); Tick(session, store); var originalHash = Hash(chosen).ToLowerInvariant();
        var id = session.RecoverySessionId!.Value; var slot = Path.Combine(store.Root, id.ToString("N"));
        Wave(chosen, 19); var nextHash = Hash(chosen).ToLowerInvariant();
        AddTap(doc, "ordinary-note"); Tick(session, store);
        Check(!File.Exists(Path.Combine(slot, "b-" + nextHash + ".wav")), "ordinary note edits retain the originally protected bytes even if the picker file changed in the meantime");
        File.SetLastWriteTimeUtc(chosen, time);
        Choose(); Tick(session, store);
        Check(originalHash != nextHash && File.Exists(Path.Combine(slot, "b-" + nextHash + ".wav")),
            "explicit same-path reimport captures new bytes despite identical size and timestamp");
        var peer = New(Path.Combine(dir, "peer")).Session;
        peer.Document!.Execute(new ReplaceChartResourceCommand("hard", true, false, peer.Document.Audio!, Path.Combine(slot, "b-" + nextHash + ".wav")));
        ExpectException<IOException>(() => Tick(peer, store), "recovery never reads another live session's private blob through a resource mapping");
        peer.EndRecovery(true);
        session.EndRecovery(false);
        // The main key is torn, but its independent complete copy still authenticates scope and graph.
        File.WriteAllBytes(Path.Combine(store.Root, "local-origin.key"), [1]);
        using (var latest = store.TryClaim(id)!)
        {
            var s = new EditorDocumentSession(); s.RestoreRecovery(latest.Inspect()!);
            Check(Hash(s.ResolveDigestAudio()!).ToLowerInvariant() == nextHash, "restored new selection matches hash even with one damaged private origin key");
            s.EndRecovery(false);
        }
        File.WriteAllBytes(Path.Combine(slot, "b-" + nextHash + ".wav"), [0, 1]);
        using (var fallback = store.TryClaim(id)!)
        {
            var candidate = fallback.Inspect()!; var s = new EditorDocumentSession(); s.RestoreRecovery(candidate);
            Check(candidate.UsedPrevious && Hash(s.ResolveDigestAudio()!).ToLowerInvariant() == originalHash,
                "damaged newest media falls back to the entire last intact generation, not a mixed graph/media pair");
            s.EndRecovery(false);
        }
        foreach (var graph in Snapshots(slot)) File.AppendAllText(graph, " "); // Valid JSON, incorrect local seal.
        using (var forged = store.TryClaim(id)!)
        {
            Check(forged.Inspect() is { CanRestore: false }, "unsigned/replaced graphs cannot authorize a local source or media reference");
            forged.Discard();
        }
        var next = New(Path.Combine(dir, "healthy")).Session; Tick(next, store); next.EndRecovery(true);
        Check(File.ReadAllBytes(Path.Combine(store.Root, "local-origin.key")).SequenceEqual(File.ReadAllBytes(Path.Combine(store.Root, "local-origin-spare.key"))),
            "next safe publication repairs a damaged origin key from the intact copy");
        ExpectException<InvalidDataException>(() => new EditorRecoveryStore(@"\\\\example.invalid\\fixture"), "network/device recovery paths rejected syntactically without contacting them");
        Check(new[] { "../up.wav", "../", "a\\\\b", "a:stream", "a/CON.wav", "a/../b", "alias./f" }.All(p => !RecoveryPathRules.SafeSlot(p)) &&
            File.Exists(source), "archive role paths are relative, non-device, non-escaping names");
        ExpectException<InvalidOperationException>(() => store.CheckPackagePath(store.Root), "formal package may not be the actual recovery root");
        ExpectException<InvalidOperationException>(() => store.CheckPackagePath(Path.Combine(store.Root, "new-pack")), "formal output may not be a descendant of the recovery root");
    }

    private static void FailedSettingsPreserveProtectedImport(string dir)
    {
        var (session, _, _) = New(dir);
        session.Save(Path.Combine(dir, "package"));
        var store = new EditorRecoveryStore(Path.Combine(dir, "profile"));
        var doc = session.Document!;
        var chosen = Path.Combine(dir, "selected.wav"); Wave(chosen, 13);
        var rejected = Path.Combine(dir, "rejected.wav"); Wave(rejected, 19);
        var settings = EditorDifficultyWorkflowTests.Settings(doc);
        EditorPackageSettings.Apply(doc, doc.SelectedChartId, settings with { PackAudioSource = chosen });
        var audioSlot = doc.Audio!;
        var original = doc.GetPendingMedia(audioSlot)!;
        var originalHash = Hash(chosen); var originalTime = File.GetLastWriteTimeUtc(chosen);
        var version = doc.ChangeVersion;
        Tick(session, store);
        var id = session.RecoverySessionId!.Value;

        Wave(chosen, 23); File.SetLastWriteTimeUtc(chosen, originalTime);
        // The audio staging succeeds first; the metadata command then fails, forcing its rollback.
        ExpectException<V2DiagnosticException>(() => EditorPackageSettings.Apply(doc, doc.SelectedChartId,
            settings with { PackId = "invalid pack id", PackAudioSource = rejected }), "invalid settings roll back the staged recording");
        Check(doc.GetPendingMedia(audioSlot) == original && doc.Audio == audioSlot && doc.ChangeVersion == version && doc.IsDirty,
            "failed settings restore the prior source and import generation without recording another edit");
        Title(session, "Edited after failed package settings"); Tick(session, store);
        session.EndRecovery(false);
        using var claim = store.TryClaim(id)!;
        var latest = claim.Inspect()!;
        var restored = new EditorDocumentSession();
        restored.RestoreRecovery(latest);
        try
        {
            Check(!latest.UsedPrevious && latest.Title == doc.Title && Hash(chosen) != originalHash &&
                Hash(restored.ResolveDigestAudio()!) == originalHash,
                "the newest recovery graph reuses the protected recording, not replacement bytes at the old picker path");
        }
        finally { restored.EndRecovery(true); }
    }

    private static void FenceInflight(string dir)
    {
        var (session, _, _) = New(dir);
        var store = new EditorRecoveryStore(Path.Combine(dir, "prefs"));
        Tick(session, store); var id = session.RecoverySessionId!.Value;
        using var entered = new ManualResetEventSlim(false); using var resume = new ManualResetEventSlim(false);
        EditorRecoveryLease.CheckpointForTest = at => { if (at == "prepared") { entered.Set(); if (!resume.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException(); } };
        try
        {
            Title(session, "In flight"); var writing = session.CheckpointRecoveryAsync(store);
            if (!entered.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException("No prepared recovery snapshot.");
            session.RetireRecoveryBeforePermanentDelete();
            resume.Set(); writing.GetAwaiter().GetResult();
            session.EndRecovery(false);
            using var lease = store.TryClaim(id)!;
            Check(lease.Inspect() is null, "durable owner fence excludes both prior generations and an already flushed but uncommitted graph");
            lease.Discard();
        }
        finally { resume.Set(); EditorRecoveryLease.CheckpointForTest = null; }
    }

    private static void IndependentSessionsAndDeletion(string dir)
    {
        var (seed, _, _) = New(dir);
        AddEmpty(seed, "single"); AddTap(seed.Document!, "single-tap");
        var alt = Path.Combine(dir, "exclusive.wav"); Wave(alt, 13);
        seed.Document!.Execute(new ReplaceChartResourceCommand("single", false, false, "audio/exclusive.wav", alt));
        var package = Path.Combine(dir, "package"); seed.Save(package);
        File.WriteAllText(Path.Combine(package, "private-author-notes.txt"), "not an editor media slot or the loaded author graph");
        var generation = V2PackageWriter.GetGeneration(package);
        var store = new EditorRecoveryStore(Path.Combine(dir, "profile"));
        var a = new EditorDocumentSession(); var b = new EditorDocumentSession(); a.Open(package); b.Open(package);
        Title(a, "A: local"); Title(b, "B: local");
        ExpectException<InvalidOperationException>(() => Tick(a, new EditorRecoveryStore(package)), "recovery refuses a private store inside the actual package before creating it");
        Tick(a, store); Tick(b, store);
        var first = a.RecoverySessionId!.Value; var second = b.RecoverySessionId!.Value;
        Check(first != second && store.Sessions().Count == 2 && store.TryClaim(first) is null && store.TryClaim(second) is null &&
            V2PackageWriter.GetGeneration(package) == generation, "two dirty windows on the same package protect independent slots and never touch the source");
        b.EndRecovery(false);
        var claimed = store.TryClaim(second)!;
        var fromOriginal = claimed.Inspect()!;
        var detached = new EditorDocumentSession(); detached.RestoreRecovery(fromOriginal);
        Title(detached, "Further detached edits"); Tick(detached, store); detached.EndRecovery(false);
        using var choice = store.TryClaim(second)!;
        var stale = choice.Inspect()!;
        Check(stale.Origin?.Generation == generation && stale.Origin.Directory == package && stale.DocumentVersion > fromOriginal.DocumentVersion,
            "a restored-then-edited detached draft retains its origin deletion fence and advances the recovery version");
        var doc = a.Document!; var review = doc.InspectChartDeletion("single");
        Check(review.ExclusiveAudio is not null, "synthetic package owns a genuinely exclusive recording");
        doc.Execute(new DeleteChartCommand(review, requestPermanentMediaRemoval: true));
        a.Save(package, doc.PrepareMediaRemovalReview(package));
        Check(!File.Exists(Path.Combine(package, "audio/exclusive.wav")) && V2PackageWriter.GetDestructionEpoch(package) is not null, "explicitly confirmed in-place removal committed a durable deletion epoch");
        ExpectException<InvalidDataException>(() => new EditorDocumentSession().RestoreRecovery(stale), "a choice displayed before another window's permanent commit is rechecked before adoption");
        choice.Dispose();
        a.EndRecovery(false); // Deliberately omit the Shell's successful-save callback, as if the process had just died.
        foreach (var id in new[]{first, second})
        {
            using var blocked = store.TryClaim(id)!;
            Check(blocked.Inspect() is { CanRestore: false }, "even with all old private bytes intact, a committed permanent deletion rejects old generations: " + id.ToString("N")[..8]);
            blocked.Discard();
        }
        var post = new EditorDocumentSession(); post.Open(package); Title(post, "After permanent removal"); Tick(post, store);
        var fresh = post.RecoverySessionId!.Value; post.EndRecovery(false);
        var moved = Path.Combine(dir, "moved-source"); Directory.Move(package, moved);
        using var valid = store.TryClaim(fresh)!;
        var continued = new EditorDocumentSession(); var clean = continued.RestoreRecovery(valid.Inspect()!);
        var copy = Path.Combine(dir, "restored-sibling"); continued.Save(copy); continued.EndRecovery(true);
        Check(clean.Charts.All(c => c.Id != "single") && !File.Exists(Path.Combine(copy,"audio/exclusive.wav")) &&
            Hash(Path.Combine(copy,clean.Audio!)) == Hash(Path.Combine(moved,clean.Audio!)),
            "a genuinely post-deletion snapshot can be restored after the package moved, without resurrecting removed audio");
        Check(!File.Exists(Path.Combine(copy, "private-author-notes.txt")) && File.Exists(Path.Combine(moved, "private-author-notes.txt")),
            "detached Save As never scans or copies undeclared author attachments");
    }

    internal static int Child(string root, string phase)
    {
        root = Path.GetFullPath(root); RequireSuite(root);
        if (phase is not ("prepared" or "published")) throw new InvalidOperationException("Not a fixture boundary.");
        var dir = Path.Combine(root, "kill-" + phase); var (session, _, _) = New(dir);
        WriterTransaction.TestRegistry = Path.Combine(root, "writer-receipts");
        var store = new EditorRecoveryStore(Path.Combine(dir, "profile"));
        Tick(session, store);
        EditorRecoveryLease.CheckpointForTest = at =>
        {
            if (at != phase) return;
            Console.WriteLine("AT " + phase); Console.Out.Flush();
            Console.ReadLine(); throw new IOException("Fixture was not terminated by its parent.");
        };
        Title(session, "Second complete draft"); Tick(session, store);
        throw new IOException("Fixture did not pause at its publication boundary.");
    }

    private static void CrashBoundary(string root, string phase)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { typeof(EditorRecoveryTests).Assembly.Location, "--author-recovery-child", root, phase }) start.ArgumentList.Add(arg);
        using var child = Process.Start(start) ?? throw new IOException("Cannot start recovery fixture.");
        var error = child.StandardError.ReadToEndAsync();
        var store = new EditorRecoveryStore(Path.Combine(root, "kill-" + phase, "profile"));
        try
        {
            var line = child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(25)).GetAwaiter().GetResult();
            if (line != "AT " + phase) throw new IOException($"Recovery child did not reach {phase}: {line} " + (child.HasExited ? error.GetAwaiter().GetResult() : ""));
            var id = store.Sessions().Single();
            Check(store.TryClaim(id) is null, "a separate live process cannot be reclaimed at " + phase);
            child.Kill(entireProcessTree: true); child.WaitForExit(); // No managed catch/finally/close callback.
            using var lease = store.TryClaim(id)!;
            var candidate = lease.Inspect()!;
            Check(candidate.Title == (phase == "prepared" ? "First complete draft" : "Second complete draft"), "actual process termination selects the right complete generation at " + phase);
            lease.Discard();
        }
        finally { if (!child.HasExited) { child.Kill(entireProcessTree: true); child.WaitForExit(); } }
    }
}
