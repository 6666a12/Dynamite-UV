using System.Collections.Concurrent;
using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal static class StageCommandOutboxVerification
{
    internal static void Run(Action<string,bool> check)
    {
        using var blocked = new ManualResetEventSlim(); using var resume = new ManualResetEventSlim(); using var drained = new ManualResetEventSlim();
        var received = new ConcurrentQueue<string>(); var encoded = new ConcurrentQueue<int>();
        var errors = new ConcurrentQueue<Exception>(); var owner = Environment.CurrentManagedThreadId; var worker = owner;
        var outbox = new StageCommandOutbox(line =>
        {
            worker = Environment.CurrentManagedThreadId; received.Enqueue(line);
            if (line == "load-A") { blocked.Set(); if (!resume.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException(); }
            if (line == "end") drained.Set();
        }, errors.Enqueue);
        try
        {
            var a = new StageDocumentTarget(Guid.NewGuid(), Guid.NewGuid(), "hard", "A", 1);
            var b = a with { ChartKey = "B", Load = 7 };
            outbox.Post(() => "load-A", graph:true);
            if (!blocked.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Stage writer did not enter the fake pipe");
            void Update(StageDocumentTarget target, int revision) => outbox.PostDocument(() => { encoded.Enqueue(revision); return "update-"+revision; },target, true, false);
            Update(a,2); Update(a,3); outbox.Post(() => "seek"); Update(a,4); outbox.Post(() => "modal"); Update(a,5);
            outbox.Post(() => "load-B",graph:true); Update(b,8); Update(b,9);
            outbox.PostDocument(() => "patch-10", b, true, true);
            outbox.PostDocument(() => "patch-11", b, true, true);
            Update(b,12); Update(b,13); outbox.Post(() => "end");
            check("A stalled stage pipe does not serialize or write unconsumed updates on the UI thread",encoded.IsEmpty && worker != owner);
            resume.Set(); if (!drained.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Outbox did not drain");
            check("Adjacent full updates coalesce without losing patch predecessors, seek, modal or load order",errors.IsEmpty &&
                received.SequenceEqual(["load-A","update-3","seek","update-4","modal","update-5","load-B","update-9",
                    "patch-10","patch-11","update-13","end"]) && encoded.SequenceEqual([3,4,5,9,13]));
        }
        finally { resume.Set(); outbox.Stop(false); }
        check("Old connection cannot accept new chart work after shutdown",!outbox.Post(() => "old"));
        VerifyTimelineSeeks(check);
        VerifyPatches(check);
        VerifyDirectEdits(check);
    }

    private static void VerifyDirectEdits(Action<string, bool> check)
    {
        foreach (var (version, minor) in new[] { (2, 0), (2, 1), (3, 0) })
        {
            var tag = $"v{version}.{minor}";
            var pack = new V2Pack { FormatVersion = version, FormatMinor = minor, Id = "test", Title = "fixture",
                Artist = "test", Revision = 1, Audio = "test.wav", Charts = [new() { Id = "main",
                    Difficulty = V2Difficulty.Hard, Level = 10, Charters = ["test"], File = "main.json" }] };
            var tap = new V2BasicNote { Id = "b", Type = V2NoteType.Tap, Time = ExactBarTime.One, Center = 1, Width = 1 };
            var path = new V2PathNote { Id = "path", Type = V2NoteType.Mixer, Time = ExactBarTime.Zero, Center = 1, Width = 1,
                Nodes = [new() { Id = "tail", Time = ExactBarTime.One, Center = 2, Width = 1 }] };
            var chart = new V2Chart { ChartId = "main", FormatVersion = version, FormatMinor = minor, AudioOffsetSec = 0,
                Bpms = [new(ExactBarTime.Zero, 120)], NotesLeft = [tap], NotesCenter = [path],
                NotesRight = [tap with { Id = "other", PositionKeys = version == 3 ? [new() { Offset = ExactBarTime.Zero, Value = .1 }] : [] }] };
            var doc = EditorDocument.FromPackage(null, pack, new Dictionary<string, V2Chart> { ["main"] = chart });
            var binding = new StageDocumentBinding();
            binding.StartStage();
            var writer = new GodotStageService.StageWireHistory();
            var loader = new EditorPreviewChartLoader();
            var media = new StageMediaSource(null, null);
            V2Chart? baseline = null;
            void Publish(bool local, string operation)
            {
                var incremental = binding.Publish(doc, media, out var snapshot, out var direct);
                var wire = GodotStageService.EncodeDocument(incremental, binding.Target!, media, snapshot, doc.Title,
                    doc.Artist, 0, binding.Revision, [], "Hard", 10, history: writer, direct: direct);
                using var json = JsonDocument.Parse(wire);
                var data = json.RootElement;
                var patch = data.GetProperty("command").ValueEquals("patch");
                baseline = loader.Load(data.GetProperty("chart").GetString()!, "fixture", "main", patch ? baseline : null,
                    patch ? data.GetProperty("removed").Deserialize<string[]>() : null).Metadata.SourceChart;
                check($"{tag} {operation} publishes the same chart as a fresh snapshot", local == (direct is not null) &&
                    (!local || patch && snapshot.AllNotes.Count() <= 1 && writer.Chart is null &&
                        data.GetProperty("baseRevision").GetInt64() == binding.Revision - 1) &&
                    V2JsonEncoder.EncodeChart(baseline, false).SequenceEqual(V2JsonEncoder.EncodeChart(doc.BuildStageSnapshot("main"), false)));
            }
            Publish(false, "load");
            var third = ExactBarTime.FromFraction(1, 3);
            doc.Execute(new MoveNoteCommand("b", third, -.25, .75));
            Publish(true, "exact move");
            doc.Execute(new MovePathNoteCommand("path", third, 2, 1, .5));
            Publish(true, "path move");
            doc.Execute(new EditPathNodeCommand("path", "tail", ExactBarTime.One, 3.5, .5));
            Publish(true, "node resize");
            doc.Execute(new AddPathNodeCommand("path", new() { Id = "middle", Time = third + third, Center = 2, Width = 1 }));
            Publish(true, "add node");
            doc.Execute(new SetNoteTrackCommand("path", EditorTrack.Right));
            Publish(true, "track change");
            doc.Execute(new AddNoteCommand(new() { Id = "a", Type = V2NoteType.Tap, Track = EditorTrack.Left,
                Time = third, Center = 1, Width = .5 }));
            Publish(true, "insert before existing ID");
            doc.Execute(new DeleteNoteCommand("path"));
            Publish(true, "delete");
            for (var i = 0; i < 7; ++i) { doc.Undo(); Publish(true, $"undo {i}"); }
            for (var i = 0; i < 7; ++i) { doc.Redo(); Publish(true, $"redo {i}"); }
            Publish(false, "same version");
            doc.Undo(); doc.Undo();
            Publish(false, "skipped revision");
            doc.SelectedChart.Notes.Single(n => n.Id == "other").Center = 4;
            doc.Execute(new MoveNoteCommand("b", third, 1.5, 1));
            Publish(false, "out-of-command scalar edit");
            doc.SelectedChart.Notes.Single(n => n.Id == "path").Nodes[0].Center = -.5;
            doc.Execute(new MoveNoteCommand("b", third, 1.6, 1));
            Publish(false, "out-of-command node edit");
            if (version == 3)
            {
                var keys = (V3MotionKey[])doc.SelectedChart.Notes.Single(n => n.Id == "other").PositionKeys;
                var saved = keys[0];
                keys[0] = saved with { Value = double.NaN };
                var before = doc.ChangeVersion;
                var rejected = false;
                try { doc.Execute(new MoveNoteCommand("b", third, 2, 1)); }
                catch (V2DiagnosticException) { rejected = true; }
                check("v3 in-place motion key mutation still rejects and rolls back an unrelated move",
                    rejected && doc.ChangeVersion == before && doc.SelectedChart.Notes.Single(n => n.Id == "b").Center == 1.6);
                keys[0] = saved with { Value = .2 };
                doc.Execute(new MoveNoteCommand("b", third, 2, 1));
                Publish(false, "changed motion key");
            }
            binding.RequireLoad();
            doc.Execute(new DeleteNoteCommand("b"));
            Publish(false, "resync");
        }
    }

    private static void VerifyPatches(Action<string, bool> check)
    {
        foreach (var version in new[] { V2Format.FormatVersion, V2Format.MotionVersion })
        {
            var target = new StageDocumentTarget(Guid.NewGuid(), Guid.NewGuid(), "main", "A", 1);
            var writer = new GodotStageService.StageWireHistory();
            var loader = new EditorPreviewChartLoader();
            V2Chart? baseline = null;
            long installed = 0;
            void Compare(V2Chart chart, long revision, string command)
            {
                var wire = GodotStageService.EncodeDocument(revision != 1, target, new(null, null), chart, "fixture",
                    "test", 0, revision, [], "Hard", 1, history: writer);
                using var json = JsonDocument.Parse(wire);
                var data = json.RootElement;
                var patch = command == "patch";
                var actual = loader.Load(data.GetProperty("chart").GetString()!, "fixture", "A",
                    patch ? baseline : null, patch ? data.GetProperty("removed").Deserialize<string[]>() : null);
                var expected = V2RuntimeAdapter.Adapt(chart, requireMainJudgement: false);
                check($"v{version} {command} revision {revision} matches full load after queue coalescing",
                    data.GetProperty("command").ValueEquals(command) && data.GetProperty("baseRevision").GetInt64() == installed &&
                    V2JsonEncoder.EncodeChart(actual.Metadata.SourceChart, false).SequenceEqual(V2JsonEncoder.EncodeChart(chart, false)) &&
                    actual.RuntimeIdsBySourceId.OrderBy(pair => pair.Key).SequenceEqual(expected.RuntimeIdsBySourceId.OrderBy(pair => pair.Key)) &&
                    actual.SyncAccentRuntimeIds.SetEquals(expected.SyncAccentRuntimeIds) &&
                    actual.RuntimeChart.AllNotes.Select(n => (n.Id, n.Track, n.Second, n.SubNoteId, n.Position, n.Width))
                        .SequenceEqual(expected.RuntimeChart.AllNotes.Select(n => (n.Id, n.Track, n.Second, n.SubNoteId, n.Position, n.Width))));
                baseline = actual.Metadata.SourceChart;
                installed = revision;
            }
            var tap = new V2BasicNote { Id = "b", Type = V2NoteType.Tap, Time = ExactBarTime.FromFraction(1, 3), Center = 1, Width = .5 };
            var path = new V2PathNote { Id = "p", Type = V2NoteType.Mixer, Time = tap.Time, Center = 2, Width = 1,
                Nodes = [new() { Id = "tail", Time = ExactBarTime.One, Center = 1, Width = .5 }] };
            var source = new V2Chart { ChartId = "main", FormatVersion = version, AudioOffsetSec = 0,
                Bpms = [new(ExactBarTime.Zero, 120)], NotesLeft = [tap], NotesCenter = [path], NotesRight = [] };
            Compare(source, 1, "load");
            var edit = source with { NotesLeft = [tap with { Id = "a" }, tap],
                NotesCenter = [path with { Nodes = [path.Nodes[0] with { Center = -1, Width = .7,
                    PositionKeys = version == V2Format.MotionVersion ? [new() { Offset = -ExactBarTime.One, Value = .3 }] : [] }] }] };
            Compare(edit, 4, "patch");
            Compare(edit with { NotesLeft = [], NotesRight = [tap with { Time = ExactBarTime.One, Center = 5.5 }] }, 5, "patch");
            Compare(source, 6, "patch");
            Compare(source with { AudioOffsetSec = .125 }, 7, "update");
            Compare(source with { Bpms = [new(ExactBarTime.Zero, 240)] }, 8, "update");
            Compare(source with { NotesLeft = [], NotesCenter = [] }, 9, "update");
            Compare(source, 10, "patch");
            Compare(source with { NotesLeft = [], NotesCenter = [] }, 11, "patch");
            var custom = source with { FormatMinor = version == V2Format.FormatVersion ? 1 : 0,
                NotesCenter = [path with { CurveToNext = V2PathCurve.Custom, CustomExpr = "t*t" }] };
            Compare(custom, 12, version == V2Format.FormatVersion ? "update" : "patch");
            Compare(custom with { NotesLeft = [tap with { Center = -1 }] }, 13, "patch");
            Compare(custom with { NotesCenter = [path with { CurveToNext = V2PathCurve.Custom, CustomExpr = "t^3" }] }, 14, "patch");
            Compare(custom with { ScrollSpeeds = [new() { Time = ExactBarTime.Zero,
                Value = version == V2Format.MotionVersion ? -.5 : .5 }] }, 15, "update");
        }
    }

    private static void VerifyTimelineSeeks(Action<string, bool> check)
    {
        using var blocked = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        using var drained = new ManualResetEventSlim();
        var timeline = new WorkbenchTimeline(new TimelineView());
        var first = timeline.ResolveSeek(.29, 3, null);
        var final = timeline.ResolveSeek(.64, 3, null);
        string Wire(TimelineSeekTarget target, long id) => GodotStageService.EncodeSeek(target.Bar, id);
        var firstLine = Wire(first, 1);
        var received = new ConcurrentQueue<string>();
        var errors = new ConcurrentQueue<Exception>();
        var outbox = new StageCommandOutbox(line =>
        {
            received.Enqueue(line);
            if (line == firstLine)
            {
                blocked.Set();
                if (!resume.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            }
            if (line == "end") drained.Set();
        }, errors.Enqueue);
        StageSeekResult Pointer(double bar, long id, int? grid = 3, long gesture = 1, bool initial = false)
        {
            var target = timeline.ResolveSeek(bar, grid, null);
            return outbox.PostTimelineSeek(new(bar, gesture, initial), target, () => Wire(target, id));
        }

        try
        {
            Pointer(.29, 1, initial: true);
            if (!blocked.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Pointer-down did not reach the fake pipe");
            using var wire = JsonDocument.Parse(firstLine);
            check("Seek: old wire carries only command, projected bar and the clock request",
                wire.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet().SetEquals(["command", "bar", "clockRequest"]) &&
                wire.RootElement.GetProperty("command").GetString() == "seek" && wire.RootElement.GetProperty("bar").GetDouble() == 1d / 3 &&
                wire.RootElement.GetProperty("clockRequest").GetInt64() == 1);
            check("Seek: distinct pointer samples on the same exact third do not resubmit an in-flight seek",
                first.Anchor == ExactBarTime.FromFraction(1, 3) && Pointer(.37, 2) == StageSeekResult.Duplicate);
            // Even beyond the outbox capacity, each adjacent, unconsumed drag sample only replaces the last one.
            for (var id = 2; id <= 302; id++) Pointer(id % 2 == 0 ? .64 : .99, id);
            check("Seek: equivalent targets also deduplicate before the latest sample has been written",
                Pointer(.62, 303) == StageSeekResult.Duplicate);

            var expected = new List<string> { firstLine, Wire(final, 302) };
            long next = 303;
            bool survived = true;
            foreach (var barrier in new[] { "play", "pause", "load-B", "authoring", "setSelection", "timelineWheel", "ordinary-seek" })
            {
                outbox.Post(() => barrier, graph: barrier == "load-B");
                survived &= Pointer(.62, next) == StageSeekResult.Queued;
                expected.Add(barrier);
                expected.Add(Wire(final, next++));
            }
            check("Seek: a fresh sample on the same target cannot deduplicate across other commands", survived);
            check("Seek: a free target at the same double is not identical to an exact anchor",
                Pointer(final.Bar, next, grid: null) == StageSeekResult.Queued);
            expected[^1] = Wire(final, next++);
            Pointer(.62, next, gesture: 2, initial: true); expected.Add(Wire(final, next++));
            Pointer(.99, next, gesture: 2); expected.Add(Wire(timeline.ResolveSeek(.99, 3, null), next++));
            Pointer(.62, next, gesture: 3, initial: true); expected.Add(Wire(final, next++));
            Pointer(.62, next, gesture: 4, initial: true); expected.Add(Wire(final, next));
            outbox.Post(() => "end"); expected.Add("end");
            resume.Set();
            if (!drained.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Seek outbox did not drain");
            check("Seek: only the newest pending drag sample reaches the pipe per barrier; separate clicks survive",
                errors.IsEmpty && received.SequenceEqual(expected));
        }
        finally { resume.Set(); outbox.Stop(false); }
    }
}
