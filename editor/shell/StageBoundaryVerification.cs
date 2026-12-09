using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>The real JSON-lines parser, UI dispatcher, chart picker and undoable editor commands.
/// No Godot process, HWND or audio device. Queue events before switching; do not relabel at delivery.</summary>
internal static class StageBoundaryVerification
{
    internal static async Task Run(string root, Action<string, bool> check)
    {
        var pack = Path.Combine(root, "pack");
        Verification.CreatePackage(pack);
        var setup = new EditorDocumentSession();
        var fixture = setup.Open(pack);
        fixture.Execute(new AddNoteCommand(new EditableNote
        {
            Id = "hold", Type = V2NoteType.Hold, Track = EditorTrack.Left, Time = ExactBarTime.One,
            Center = 2, Width = 1, Nodes = { new EditablePathNode { Id = "tail", Time = ExactBarTime.FromFraction(3, 1), Center = 2, Width = 1, Judge = true } },
        }));
        fixture.Execute(new CopyChartCommand("main", "sibling", "charts/sibling.json"));
        setup.Save(pack); // Reload clean: same note and node IDs on A/B, no history on either.

        var w = new MainWindow(Path.Combine(root, "preferences"), () => { });
        try
        {
            w.Show(); await w.OpenPackageForVerification(pack); Dispatcher.UIThread.RunJobs();
            w.StageEventForVerification("ready", "{\"hwnd\":0}");
            VerifyQueuedEdits(w, check);
            await VerifyMedia(w, pack, root, check);
        }
        finally
        {
            w.ClosePromptForVerification = () => Task.FromResult(UnsavedCloseChoice.Discard);
            w.Close(); await w.CloseDecisionForVerification; Dispatcher.UIThread.RunJobs();
        }
    }

    private static void VerifyQueuedEdits(MainWindow w, Action<string, bool> check)
    {
        var doc = w.CurrentDocument!;
        StageDocumentTarget Current() => w.StageTargetForVerification ?? throw new InvalidOperationException("No loaded stage target");
        byte[] Chart(string id) => V2JsonEncoder.EncodeChart(doc.BuildChartSnapshot(id));
        void Choose(string id)
        {
            var choice = w.FindControl<ComboBox>("ChartChoice")!;
            choice.SelectedItem = choice.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Tag, id));
        }
        void Queue(string name, object body, StageDocumentTarget? target, long baseline, long epoch = 0)
        {
            var data = JsonSerializer.SerializeToNode(body)!.AsObject();
            data["event"] = name; data["workbenchEpoch"] = epoch; data["baseRevision"] = baseline;
            if (target is not null) data["target"] = JsonSerializer.SerializeToNode(target.Wire);
            w.StageServiceForVerification.ParseLine("DYNA_STAGE " + data.ToJsonString());
        }
        long requestSequence = 0;
        object Place(double bar) => new { requestId = ++requestSequence, type = 0, track = 1,
            time = ExactBarTime.FromDouble(bar), tailTime = ExactBarTime.FromDouble(bar), center = 2.5, width = 1 };
        static object KeyEvent(string key, bool ctrl = false) => new { key, ctrl, shift = false, alt = false };
        var move = new { noteId = "fixture-note", startBar = 2, endBar = 2.5, startCenter = 2.5, endCenter = 3 };
        var resize = new { noteId = "fixture-note", track = (int)EditorTrack.Center, type = (int)V2NoteType.Tap,
            fixedEdge = 2, moveStartEdge = false, edge = 3.5, widthStep = .05 };
        var a = Current(); var revA = w.StageRevision;
        var beforeA = Chart("main"); var beforeB = Chart("sibling"); var version = doc.ChangeVersion;
        Queue("place", Place(4), a, revA);
        Queue("selection", new { ids = new[] { "tail" }, parentId = "hold", nodeId = "tail" }, a, revA);
        Queue("noteMove", move, a, revA); Queue("noteResize", resize, a, revA);
        Queue("pathAdd", new { noteId = "hold", time = ExactBarTime.FromFraction(2, 1) }, a, revA);
        Queue("pathMove", new { noteId = "hold", nodeId = "tail", startBar = 3, endBar = 3.25, startCenter = 2, endCenter = 3 }, a, revA);
        Queue("key", KeyEvent("Delete"), a, revA); Queue("contextAction", new { kind = "track", value = "Right" }, a, revA);
        Choose("sibling"); w.SelectNoteForVerification("fixture-note");
        var b = Current(); var revB = w.StageRevision;
        Dispatcher.UIThread.RunJobs();
        check("E7: queued A place/select/move/resize/path/key/context cannot change B, even with identical Note IDs",
            a.Session == b.Session && a.Document == b.Document && a.ChartKey != b.ChartKey && a.Load != b.Load &&
            doc.SelectedChartId == "sibling" && w.SelectedNoteId == "fixture-note" && w.PlacementTrackForVerification == EditorTrack.Center &&
            doc.ChangeVersion == version && !doc.CanUndo && !doc.CanRedo && !doc.HasUnsavedChanges &&
            beforeA.SequenceEqual(Chart("main")) && beforeB.SequenceEqual(Chart("sibling")));

        // Neither an unversioned producer nor matching the load number alone grants write authority.
        Queue("place", Place(4), null, revB);
        Queue("place", Place(4), b with { Session = Guid.NewGuid() }, revB);
        Queue("place", Place(4), b with { Document = Guid.NewGuid() }, revB);
        Queue("place", Place(4), b with { ChartKey = a.ChartKey }, revB);
        Queue("place", Place(4), b with { Chart = a.Chart }, revB);
        Queue("place", Place(4), b with { Load = a.Load }, revB);
        Queue("place", Place(4), b, revB - 1); Queue("place", Place(4), b, revB + 1);
        Queue("place", Place(4), b, revB, epoch: 1);
        Dispatcher.UIThread.RunJobs();
        check("E7: missing or mismatched session/document/chart/key/load/epoch or impossible baseline is rejected", doc.ChangeVersion == version && !doc.CanUndo);

        Queue("place", Place(4), b, revB); Queue("place", Place(5), b, revB);
        Queue("noteResize", resize, b, revB); // Same fixed edge despite the two unrelated changes.
        Dispatcher.UIThread.RunJobs();
        var tap = doc.SelectedChart.Notes.Single(n => n.Id == "fixture-note");
        check("E7: two placements and an anchored resize from one stage snapshot all land once on B",
            Current() == b && w.StageRevision > revB && w.LastStageUpdateIncremental && doc.ChangeVersion == version + 3 &&
            tap.Width == 1.5 && tap.Center == 2.75 && doc.SelectedChart.Notes.Count == 4 && beforeA.SequenceEqual(Chart("main")));
        Queue("noteResize", resize, b, revB);
        doc.Execute(new MoveNoteCommand(tap.Id, tap.Time, 4, 1));
        w.SelectChartForVerification("sibling"); // Same target, opposite edge no longer matches.
        version = doc.ChangeVersion;
        Dispatcher.UIThread.RunJobs();
        check("E7: delayed absolute resize cannot use an opposite edge moved by another edit", doc.ChangeVersion == version &&
            doc.SelectedChart.Notes.Single(n => n.Id == tap.Id).Center == 4);
        for (var i = 0; i < 4; i++) w.ShortcutForVerification(Key.Z, KeyModifiers.Control);
        check("E7: accepted work has its ordinary B undo entries; four undos restore both charts", !doc.CanUndo &&
            !doc.HasUnsavedChanges && beforeA.SequenceEqual(Chart("main")) && beforeB.SequenceEqual(Chart("sibling")));

        // A real placement message is already resolved. A different Shell grid must not
        // quantize either end, and a repeated request must not create a second history entry.
        doc.GridDivisor = 4;
        version = doc.ChangeVersion;
        var head = ExactBarTime.FromFraction(3, 8);
        var tail = ExactBarTime.FromFraction(49, 3);
        var requestId = ++requestSequence;
        var resolved = new { requestId, type = (int)V2NoteType.Hold, track = (int)EditorTrack.Right,
            time = head, tailTime = tail, center = 2.5, width = 1d };
        var beforePlacement = w.StageRevision;
        Queue("place", resolved, b, beforePlacement);
        Queue("place", resolved, b, beforePlacement);
        Dispatcher.UIThread.RunJobs();
        var longHold = doc.SelectedChart.Notes.SingleOrDefault(n => n.Type == V2NoteType.Hold && n.Track == EditorTrack.Right);
        check("Placement: 3/8 head and 16+1/3 tail arrive exactly despite Shell grid; duplicate does not edit",
            longHold?.Time == head && longHold.Nodes.Single().Time == tail && doc.ChangeVersion == version + 1);
        var afterPlacement = w.StageRevision;
        Queue("place", new { requestId = ++requestSequence, resolved.type, resolved.track,
            time = head, tailTime = head, resolved.center, resolved.width }, b, afterPlacement);
        Dispatcher.UIThread.RunJobs();
        check("Placement: illegal tail publishes no new chart or history", w.StageRevision == afterPlacement && doc.ChangeVersion == version + 1);
        w.ShortcutForVerification(Key.Z, KeyModifiers.Control);
        check("Placement: one undo removes the complete cross-screen Hold", beforeB.SequenceEqual(Chart("sibling")));

        w.SelectNotesForVerification("fixture-note", "hold");
        Queue("selection", new { ids = new[] { "hold" }, parentId = "hold", shellSelection = 0, stageSelection = 1 }, b, w.StageRevision);
        Dispatcher.UIThread.RunJobs();
        check("Selection: an older native selection cannot take over a newer explicit Shell choice",
            w.SelectedNoteIds.Count == 2);
        var oldHoldTime = doc.SelectedChart.Notes.Single(n => n.Id == "hold").Time;
        Queue("noteMove", new { move.noteId, noteIds = new[] { "fixture-note" }, move.startBar, move.endBar,
            move.startCenter, move.endCenter }, b, w.StageRevision);
        Dispatcher.UIThread.RunJobs();
        check("Selection: a stage drag moves exactly its captured membership, not the current Inspector group",
            doc.SelectedChart.Notes.Single(n => n.Id == "fixture-note").Time == ExactBarTime.FromFraction(5, 2) &&
            doc.SelectedChart.Notes.Single(n => n.Id == "hold").Time == oldHoldTime);
        w.ShortcutForVerification(Key.Z, KeyModifiers.Control);

        Choose("main"); var a2 = Current(); version = doc.ChangeVersion;
        Queue("place", Place(4), a, revA); Dispatcher.UIThread.RunJobs();
        check("E7: A/B/A does not revive the first A generation", a2.ChartKey == a.ChartKey && a2.Load > b.Load && doc.ChangeVersion == version);
        Queue("place", Place(4), a2, w.StageRevision);
        w.StageEventForVerification("exited", "{}"); w.StageEventForVerification("ready", "{\"hwnd\":0}");
        Dispatcher.UIThread.RunJobs();
        check("E7: a replacement stage rejects events queued by the retired session", Current().Session != a2.Session && doc.ChangeVersion == version);
    }

    private static async Task VerifyMedia(MainWindow w, string pack, string root, Action<string, bool> check)
    {
        var original = w.StageMediaForVerification!;
        var oldTarget = w.StageTargetForVerification!;
        static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
        var owned = original.Path!;
        check("G3: recording identity compares SHA bytes, not upper/lowercase spelling",
            original == new StageMediaSource(owned, Hash(owned).ToLowerInvariant()));
        // Legal PCM with a different signal. The duration/decoder check uses 20 s and 40 s recordings in EditorPreviewAudioTests.
        using (var edit = File.Open(owned, FileMode.Open, FileAccess.Write)) { edit.Position = 44; edit.WriteByte(71); }
        await w.OpenPackageForVerification(pack);
        var reopened = w.StageMediaForVerification!;
        check("G3: explicit Shell reopen publishes the same path with its new committed hash and a new document target",
            reopened.Path == owned && reopened.CommittedSha256 != original.CommittedSha256 && reopened.CommittedSha256 == Hash(owned) &&
            w.StageTargetForVerification!.Document != oldTarget.Document && !w.LastStageUpdateIncremental);
        var doc = w.CurrentDocument!; var chart = doc.SelectedChart;
        var external = Path.Combine(root, "pending.wav"); File.Copy(owned, external);
        var replace = new EditorPackageSettingsRequest(doc.PackId, doc.Title, doc.Artist, chart.Id, chart.File,
            chart.Difficulty, chart.DifficultyKey, chart.Level, chart.Unrated, chart.Charters, chart.AudioOffsetSec,
            null, null, external, null, null, false, false);
        w.ApplyPackageSettingsForVerification(replace);
        var first = w.StageTargetForVerification!;
        using (var edit = File.Open(external, FileMode.Open, FileAccess.Write)) { edit.Position = 44; edit.WriteByte(83); }
        w.ApplyPackageSettingsForVerification(replace);
        check("G3: explicitly replacing a pending recording at the identical external path issues a fresh full load",
            w.StageMediaForVerification == new StageMediaSource(external, null) && !w.LastStageUpdateIncremental &&
            w.StageTargetForVerification!.Load > first.Load);
        var pending = w.StageTargetForVerification!;
        await w.SavePackageForVerification();
        var installed = w.StageMediaForVerification!;
        check("G3: saving adopts the committed recording identity and no longer previews its external source",
            !doc.HasUnsavedChanges && installed.Path != external && installed.CommittedSha256 == Hash(external) &&
            installed.CommittedSha256 == Hash(installed.Path!) && w.StageTargetForVerification!.Load > pending.Load);
        var saved = w.StageRevision;
        await w.SavePackageForVerification();
        check("G3: saving again without a source or version change sends no extra chart snapshot", w.StageRevision == saved);
    }
}
