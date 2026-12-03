using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using DynamiteUniverse.Shared.Chart.V2;
using static EditorTestSupport;

/// <summary>Real filesystem and hard process termination, using only disposable synthetic packages
/// and an isolated writer receipt directory. No Godot or desktop session required.</summary>
internal static class WriterRecoveryTests
{
    private const string Prefix = "du-writer-tests-";
    private const string Marker = "synthetic-writer-fixture";
    private static string Registry(string suite) => Path.Combine(suite, "private-receipts");

    internal static void Run()
    {
        WithSuite(suite =>
        {
            OwnershipAndDescendants(suite);
            MediaIndexAndGeneration(suite);
            EditableRoundTrip(suite);
            foreach (var point in new[] { "before-compare", "prepared", "backed-up@audio.wav", "installed@audio.wav",
                "backed-up@art.png", "installed@art.png", "backed-up@chart_hard.json", "installed@chart_hard.json",
                "backed-up@charts/new.json", "installed@charts/new.json", "backed-up@meta.json", "installed@meta.json",
                "backed-up@storyboard/index.json", "installed@storyboard/index.json", "before-commit", "committed", "cleanup" }) CrashBoundary(suite, point);
            ForgedAndDamagedJournals(suite);
        });
        CommittedCleanupWarnings();
        ConflictDoesNotRollback();
        Console.WriteLine("WRITER RECOVERY PASS");
    }

    internal static int Child(string directory, string point)
    {
        // This CLI is an intentional kill target, never a general-purpose writer for user paths.
        var caseDir = Path.GetFullPath(directory);
        var suite = Directory.GetParent(caseDir)?.FullName ?? throw new IOException("Not a synthetic fixture.");
        var suiteName = Path.GetFileName(suite);
        if (!WriterFiles.Same(Path.GetDirectoryName(suite)!, Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))) ||
            !suiteName.StartsWith(Prefix, StringComparison.Ordinal) || !WriterFiles.IsId(suiteName[Prefix.Length..]) ||
            !WriterFiles.IsId(Path.GetFileName(caseDir))) throw new IOException("Refusing non-fixture directory.");
        WriterFiles.RequireDirectory(caseDir);
        if (Encoding.UTF8.GetString(WriterFiles.ReadBounded(Path.Combine(caseDir, Marker), 64)) != suiteName)
            throw new IOException("Missing synthetic fixture marker.");
        WriterTransaction.TestRegistry = Registry(suite);
        WriterTransaction.Checkpoint = (phase, rel) =>
        {
            if (point != phase && point != phase + "@" + rel) return;
            Console.WriteLine("WRITER AT " + point); Console.Out.Flush();
            // Parent kills this blocked process with the OS. No catch/finally/managed shutdown.
            _ = Console.ReadLine();
            throw new InvalidOperationException("Parent did not kill the fixture worker.");
        };
        V2PackageWriter.Write(Changed(caseDir));
        throw new InvalidOperationException("No matching writer checkpoint: " + point);
    }

    private static void WithSuite(Action<string> run)
    {
        var suite = Path.Combine(Path.GetTempPath(), Prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(suite);
        var old = WriterTransaction.TestRegistry;
        WriterTransaction.TestRegistry = Registry(suite);
        try { run(suite); }
        finally
        {
            WriterTransaction.Checkpoint = null; V2PackageWriter.PublicationInterceptor = null;
            WriterTransaction.TestRegistry = old;
            Directory.Delete(suite, recursive: true);
        }
    }

    private static string Fixture(string suite)
    {
        var dir = Path.Combine(suite, Guid.NewGuid().ToString("N"));
        var root = Path.Combine(dir, "pack");
        CopyDirectory(Path.Combine(AppContext.BaseDirectory, "Fixtures", "golden-pack"), root);
        File.WriteAllText(Path.Combine(dir, Marker), Path.GetFileName(suite));
        var meta = Path.Combine(root, "meta.json");
        var pack = V2JsonDecoder.DecodePackFile(meta) with { Cover = "art.png" };
        File.WriteAllBytes(meta, V2JsonEncoder.EncodePack(pack));
        File.WriteAllBytes(Path.Combine(root, "art.png"), [137, 80, 78, 71]);
        File.WriteAllText(Path.Combine(root, "author.json"), "{\"notes\":\"not an editable chart\"}");
        var bytes = File.ReadAllBytes(Path.Combine(root, "audio.wav")); bytes[^1] ^= 0x53;
        File.WriteAllBytes(Path.Combine(dir, "external.wav"), bytes);
        return dir;
    }

    private static V2PackageWriteRequest Original(string dir)
    {
        var root = Path.Combine(dir, "pack");
        var pack = V2JsonDecoder.DecodePackFile(Path.Combine(root, "meta.json"));
        return new() { SourceDirectory = root, DestinationDirectory = root, Pack = pack,
            Charts = pack.Charts.ToDictionary(c => c.Id, c => V2JsonDecoder.DecodeChartFile(Path.Combine(root, c.File), false)),
            ExpectedSourceGeneration = V2PackageWriter.GetGeneration(root) };
    }
    private static V2PackageWriteRequest Changed(string dir)
    {
        var r = Original(dir);
        var bound = File.Exists(Path.Combine(r.SourceDirectory, WriterPlan.Index));
        var id = bound ? "renamed" : "hard";
        return r with { Pack = r.Pack with { Title = "complete next generation", Cover = null,
            Charts = r.Pack.Charts.Select(e => e.Id == "hard" ? e with { Id = id, File = "charts/new.json" } : e).ToArray() },
            Charts = r.Charts.Values.Select(c => c.ChartId == "hard" ? c with { ChartId = id } : c).ToDictionary(c => c.ChartId),
            StoryboardIndexReplacement = bound ? "{\"version\":0,\"charts\":{\"renamed\":\"show.uvsb\"}}"u8.ToArray() : null,
            ExternalResources = [new(Path.Combine(dir, "external.wav"), "audio.wav")], RemovableMedia = new HashSet<string> { "art.png" } };
    }

    private static void OwnershipAndDescendants(string suite)
    {
        var dir = Fixture(suite); var original = Original(dir); var root = original.SourceDirectory;
        var generation = original.ExpectedSourceGeneration;
        foreach (var occupied in new[] { "author.json", "art.png", "audio.wav", "meta.json", "chart_custom.json", "storyboard/index.json", "ART.PNG" })
        {
            var pack = original.Pack with { Charts = original.Pack.Charts.Select(c => c.Id == "hard" ? c with { File = occupied } : c).ToArray() };
            ExpectRejection(() => V2PackageWriter.Write(original with { Pack = pack }), "chart cannot claim occupied path " + occupied);
        }
        ExpectRejection(() => V2PackageWriter.Write(original with { Pack = original.Pack with { Cover = "author.json" },
            ExternalResources = [new(Path.Combine(root, "art.png"), "author.json")] }), "media cannot replace unowned file");
        foreach (var descendant in new[] { "sub", "sub/deeper/missing" })
        {
            ExpectException<IOException>(() => V2PackageWriter.Write(original with { DestinationDirectory = Path.Combine(root, descendant) }),
                "Save As rejects source descendant before writing " + descendant);
        }
        Check(generation == V2PackageWriter.GetGeneration(root) && !Directory.Exists(Path.Combine(root, "sub")) &&
            !Directory.Exists(Registry(suite)), "rejections preserve every source byte and create no receipt or child directory");
        var unchanged = new[] { "author.json", "chart_custom.json", "audio.wav", "art.png" };
        foreach (var p in unchanged) File.SetLastWriteTimeUtc(Path.Combine(root, p), new DateTime(2004, 1, 2, 3, 4, 6, DateTimeKind.Utc));
        var times = unchanged.Select(p => File.GetLastWriteTimeUtc(Path.Combine(root, p))).ToArray();
        var chartPath = Path.Combine(root, "chart_custom.json"); File.AppendAllText(chartPath, "\n   \n");
        File.SetLastWriteTimeUtc(chartPath, times[1]);
        var raw = File.ReadAllBytes(chartPath);
        var next = V2PackageWriter.Write(original with { ExpectedSourceGeneration = V2PackageWriter.GetGeneration(root),
            Pack = original.Pack with { Title = "metadata only" } });
        Check(next.SourceGeneration == V2PackageWriter.GetGeneration(root) && raw.SequenceEqual(File.ReadAllBytes(chartPath)) &&
            times.SequenceEqual(unchanged.Select(p => File.GetLastWriteTimeUtc(Path.Combine(root, p)))), "metadata edit preserves unrelated file bytes, formatting and timestamps");
        var current = Original(dir);
        var renamed = V2PackageWriter.Write(current with { Pack = current.Pack with { Charts = current.Pack.Charts.Select(c =>
            c.Id == "hard" ? c with { File = "charts/legitimate.json" } : c).ToArray() } });
        Check(!File.Exists(Path.Combine(root, "chart_hard.json")) && File.Exists(Path.Combine(root, "charts/legitimate.json")) &&
            renamed.SourceGeneration == V2PackageWriter.GetGeneration(root), "unoccupied chart rename and generation succeed");
    }

    private static void MediaIndexAndGeneration(string suite)
    {
        var dir = Fixture(suite); var r = Original(dir); var root = r.SourceDirectory;
        var alter = r with { Pack = r.Pack with { Cover = null }, RemovableMedia = new HashSet<string> { "author.json", "audio.wav" } };
        var written = V2PackageWriter.Write(alter);
        Check(File.Exists(Path.Combine(root, "author.json")) && File.Exists(Path.Combine(root, "art.png")) &&
            written.MediaHashes.Count == 1 && written.MediaHashes["audio.wav"] == WriterFiles.Fingerprint(Path.Combine(root, "audio.wav")) &&
            written.DestructionEpoch is null, "media cleanup requires exact old role and no new reference; retained file stays unmodified");
        ExpectException<V2PackageGenerationConflictException>(() => V2PackageWriter.Write(r), "sequential stale writer rejected");
        ExpectException<V2PackageGenerationConflictException>(() => V2PackageWriter.Write(r with { DestinationDirectory = Path.Combine(dir, "stale-copy") }),
            "Save As also honors an explicitly supplied source baseline");
        var later = Original(dir);
        WriterTransaction.Checkpoint = (phase, _) => { if (phase == "before-compare") File.WriteAllText(Path.Combine(root, "author.json"), "concurrent author"); };
        try { ExpectException<V2PackageGenerationConflictException>(() => V2PackageWriter.Write(later with { Pack = later.Pack with { Title = "must not publish" } }), "commit compares entire source again"); }
        finally { WriterTransaction.Checkpoint = null; }
        Check(File.ReadAllText(Path.Combine(root, "author.json")) == "concurrent author" &&
            V2JsonDecoder.DecodePackFile(Path.Combine(root, "meta.json")).Title == later.Pack.Title, "late external edit preserved, no partial commit");
        var sub = Directory.CreateDirectory(Path.Combine(root, "storyboard")).FullName;
        var index = Path.Combine(sub, "index.json"); File.WriteAllText(index, "{\"version\":0,\"charts\":{\"hard\":\"one.uvsb\"}}");
        var patch = Original(dir) with { StoryboardIndexReplacement = "{\"version\":0,\"charts\":{\"hard\":\"two.uvsb\"}}"u8.ToArray() };
        V2PackageWriter.Write(patch);
        Check(File.ReadAllText(index).Contains("two.uvsb"), "typed index replacement publishes only the official index");
        ExpectException<V2PackageGenerationConflictException>(() => V2PackageWriter.Write(patch with { DestinationDirectory = Path.Combine(dir, "stale-copy") }), "Save As cannot replay a stale index patch");
        var bad = Original(dir) with { StoryboardIndexReplacement = "not a binding index"u8.ToArray() };
        ExpectException<IOException>(() => V2PackageWriter.Write(bad), "replacement must parse as formal binding index");
        Check(File.ReadAllText(index).Contains("two.uvsb"), "invalid replacement leaves old index");
    }

    private static void EditableRoundTrip(string suite)
    {
        var dir = Fixture(suite); var r = Original(dir);
        var charts = r.Charts.ToDictionary(x => x.Key, x => x.Value);
        charts["hard"] = charts["hard"] with { NotesLeft = [], NotesCenter = [], NotesRight = [] };
        ExpectException<V2DiagnosticException>(() => V2PackageWriter.Write(r with { Charts = charts }), "strict Write rejects empty difficulty");
        var edited = V2PackageWriter.Write(r with { Charts = charts, Editable = true });
        var file = Path.Combine(r.SourceDirectory, "chart_hard.json");
        Check(edited.Digests.Count == 0 && !V2JsonDecoder.DecodeChartFile(file, false).AllNotes.Any(), "editable Write round trips without inventing a gameplay digest");
        ExpectException<V2DiagnosticException>(() => V2JsonDecoder.DecodeChartFile(file), "strict gameplay still rejects editable-only chart");
        var create = new V2PackageCreateRequest { DestinationDirectory = Path.Combine(dir, "draft-copy"), Pack = r.Pack, Charts = charts,
            ExternalResources = [new(Path.Combine(r.SourceDirectory,"audio.wav"),"audio.wav"), new(Path.Combine(r.SourceDirectory,"art.png"),"art.png")] };
        ExpectException<V2DiagnosticException>(() => V2PackageWriter.Create(create), "strict Create rejects empty difficulty");
        var created = V2PackageWriter.Create(create with { Editable = true });
        Check(created.Digests.Count == 0 && created.SourceGeneration == V2PackageWriter.GetGeneration(create.DestinationDirectory), "editable Create returns durable state");
        var unfinishedAudio = Path.Combine(dir, "recording-in-progress.wav"); File.WriteAllText(unfinishedAudio, "not yet a playable recording");
        var work = Original(dir) with { Editable = true, ExternalResources = [new(unfinishedAudio, "audio.wav")] };
        var saved = V2PackageWriter.Write(work);
        Check(saved.MediaHashes["audio.wav"] == WriterFiles.Fingerprint(unfinishedAudio), "editable Save preserves readable work media without a playback probe");
        ExpectException<V2DiagnosticException>(() => V2PackageWriter.Write(Original(dir) with { Charts = r.Charts }),
            "explicit strict delivery still rejects the same unfinished recording");
    }

    private static void KillAt(string caseDir, string point, Action? whileHeld = null)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = caseDir };
        foreach (var a in new[] { typeof(WriterRecoveryTests).Assembly.Location, "--writer-crash-child", caseDir, point }) start.ArgumentList.Add(a);
        using var process = Process.Start(start) ?? throw new IOException("Could not start child writer");
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            var line = process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            if (line != "WRITER AT " + point) throw new IOException($"Child did not reach {point}: {line}; {errors.GetAwaiter().GetResult()}");
            whileHeld?.Invoke();
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            if (!process.WaitForExit(10000)) throw new TimeoutException("Writer child failed to terminate.");
        }
    }

    private static void CrashBoundary(string suite, string point)
    {
        var dir = Fixture(suite); var root = Path.Combine(dir, "pack");
        var board = Directory.CreateDirectory(Path.Combine(root, "storyboard")).FullName;
        File.WriteAllText(Path.Combine(board, "index.json"), "{\"version\":0,\"charts\":{\"hard\":\"show.uvsb\"}}");
        File.WriteAllText(Path.Combine(board, "show.uvsb"), "storyboard 0\n");
        var changed = Changed(dir);
        var newCopy = V2PackageWriter.Write(changed with { DestinationDirectory = Path.Combine(dir, "reference-new") });
        Check(newCopy.DestructionEpoch is null && V2PackageWriter.GetDestructionEpoch(root) is null, "Save As does not invalidate source drafts");
        KillAt(dir, point, point == "backed-up@audio.wav" ? () =>
            ExpectException<IOException>(() => V2PackageWriter.Write(changed), "live writer excludes a competing process") : null);
        var committed = point is "committed" or "cleanup";
        var warnings = V2PackageWriter.Recover(root);
        var generation = V2PackageWriter.GetGeneration(root);
        Check(warnings.Count == 0 && generation == (committed ? newCopy.SourceGeneration : changed.ExpectedSourceGeneration) &&
            !File.Exists(root + WriterTransaction.JournalSuffix) && !Directory.EnumerateDirectories(dir,"*.dynamite-universe-tx-*").Any() &&
            !FindStagingDirectories(dir).Any(), $"hard kill at {point}: exact {(committed ? "new" : "old")} tree, clean idempotent recovery");
        if (committed) Check(V2PackageWriter.GetDestructionEpoch(root) is not null, "committed permanent deletion retains its local draft fence after hard kill");
    }

    private static void ForgedAndDamagedJournals(string suite)
    {
        var dir = Fixture(suite); var r = Original(dir); var root = r.SourceDirectory;
        KillAt(dir, "backed-up@meta.json");
        var journal = root + WriterTransaction.JournalSuffix;
        var valid = File.ReadAllBytes(journal);
        var external = Path.Combine(dir, "outside.txt"); File.WriteAllText(external, "outside author");
        var mixed = WriterTree.Capture(root).Generation();
        foreach (var fake in new[] { "../outside.txt", "author.json", "meta.json:stream", "CON", "charts/../../outside.txt" })
        {
            var forged = JsonNode.Parse(valid)!.AsObject(); forged["Changes"]![0]!["Path"] = fake;
            File.WriteAllText(journal, forged.ToJsonString());
            ExpectException<IOException>(() => V2PackageWriter.Recover(root), "journal cannot authorize a new target: " + fake);
            Check(WriterTree.Capture(root).Generation() == mixed && File.ReadAllText(external) == "outside author", "refusal makes zero package/outside changes");
        }
        File.WriteAllBytes(journal, valid);
        var work = Directory.EnumerateDirectories(dir, "*.dynamite-universe-tx-*").Single();
        var spuriousRetirement = Path.Combine(work, "retired.json");
        File.Move(journal, spuriousRetirement);
        ExpectException<IOException>(() => V2PackageWriter.Recover(root), "moving an authentic live journal cannot manufacture a private commit decision");
        Check(WriterTree.Capture(root).Generation() == mixed && Directory.EnumerateFiles(work, "old-*").Any(), "fake retirement cannot discard rollback evidence or accept a mixed generation");
        File.Move(spuriousRetirement, journal);
        var backup = Directory.EnumerateFiles(work, "old-*").First();
        var bytes = File.ReadAllBytes(backup); File.AppendAllText(backup, "damaged");
        ExpectException<IOException>(() => V2PackageWriter.Recover(root), "verified plan still rejects altered backup bytes");
        Check(WriterTree.Capture(root).Generation() == mixed, "corrupt backup does not partly restore other paths");
        File.WriteAllBytes(backup, bytes);
        var alien = Path.Combine(work, "unexpected.txt"); File.WriteAllText(alien, "another author");
        ExpectException<IOException>(() => V2PackageWriter.Recover(root), "journal never recursively cleans unknown transaction entries");
        Check(File.ReadAllText(alien) == "another author", "unknown private-area file remains intact"); File.Delete(alien);
        Check(V2PackageWriter.Recover(root).Count == 0 && V2PackageWriter.GetGeneration(root) == r.ExpectedSourceGeneration, "intact trusted journal restores exact original after conflict resolves");
        File.WriteAllBytes(journal, valid);
        ExpectException<IOException>(() => V2PackageWriter.Recover(root), "replayed consumed receipt cannot authorize fresh rollback");
        File.Delete(journal);
    }

    internal static void CommittedCleanupWarnings() => WithSuite(suite =>
    {
        var dir = Fixture(suite); var changed = Changed(dir); var root = changed.SourceDirectory;
        WriterTransaction.Checkpoint = (phase, _) => { if (phase == "cleanup") throw new IOException("simulated cleanup denial"); };
        V2PackageWriteResult result;
        try { result = V2PackageWriter.Write(changed); }
        finally { WriterTransaction.Checkpoint = null; }
        Check(result.CleanupWarnings.Count > 0 && result.SourceGeneration == WriterTree.Capture(root).Generation() &&
            result.DestructionEpoch is not null && !File.Exists(Path.Combine(root, "art.png")), "cleanup denial returns already committed plus warning and durable epoch");
        var work = Directory.EnumerateDirectories(dir, "*.dynamite-universe-tx-*").Single();
        File.Move(Path.Combine(work, "retired.json"), root + WriterTransaction.JournalSuffix);
        WriterTransaction.Checkpoint = (phase, _) => { if (phase == "cleanup") throw new IOException("still busy"); };
        try
        {
            Check(V2PackageWriter.Recover(root).Count > 0 && WriterTree.Capture(root).Generation() == result.SourceGeneration,
                "replaying the authentic journal before cleanup CANNOT roll back a privately committed generation");
        }
        finally { WriterTransaction.Checkpoint = null; }
        File.WriteAllText(Path.Combine(root, "author.json"), "author edit AFTER commit");
        Check(V2PackageWriter.Recover(root).Count == 0 && File.ReadAllText(Path.Combine(root, "author.json")) == "author edit AFTER commit" &&
            V2JsonDecoder.DecodePackFile(Path.Combine(root,"meta.json")).Title == changed.Pack.Title, "cleanup retry never rolls a committed package back");
    });

    internal static void ConflictDoesNotRollback() => WithSuite(suite =>
    {
        var dir = Fixture(suite); var r = Original(dir); var root = r.SourceDirectory;
        KillAt(dir, "backed-up@meta.json");
        var meta = Path.Combine(root, "meta.json"); File.WriteAllText(meta, "author created this during the backup window");
        var mixed = WriterTree.Capture(root).Generation();
        ExpectException<V2PackageGenerationConflictException>(() => V2PackageWriter.Recover(root), "a late external replacement refuses rollback before any path is changed");
        Check(WriterTree.Capture(root).Generation() == mixed && File.ReadAllText(meta).StartsWith("author created", StringComparison.Ordinal), "late author bytes and all recovery evidence survive");
        File.Delete(meta);
        Check(V2PackageWriter.Recover(root).Count == 0 && V2PackageWriter.GetGeneration(root) == r.ExpectedSourceGeneration, "after author moves conflicting file aside rollback completes");
    });

    private static void ExpectRejection(Action action, string label)
    {
        try { action(); }
        catch (Exception e) when (e is IOException or V2DiagnosticException) { Check(true, label); return; }
        throw new InvalidOperationException(label);
    }
}
