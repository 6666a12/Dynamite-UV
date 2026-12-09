using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>The stage wire codec and real Shell editing commands, without constructing a workbench.</summary>
internal static class PathInsertionVerification
{
    internal static void Run(Action<string, bool> check)
    {
        var document = CreateDocument();
        var updates = 0;
        var notices = new List<string>();
        var editing = new ShellChartEditor(new WorkbenchLocalizer(), () => updates++, notices.Add);
        var hold = document.SelectedChart.Notes.Single(note => note.Id == "path");
        void Insert(ExactBarTime time)
        {
            var request = new StagePathAddRequest(hold.Id, time);
            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                request.WriteFields(writer);
                writer.WriteEndObject();
            }
            using var wire = JsonDocument.Parse(buffer.ToArray());
            editing.AddPathNode(document, wire.RootElement);
        }

        var free = At(11, 8);
        var originalVersion = document.ChangeVersion;
        Insert(free);
        check("PATH: 1+3/8 stays exact through the real Shell on a 1/4 grid and samples width/center there",
            hold.Nodes.Count == 2 && hold.Nodes[0] is { Center: 2.75, Width: 1.75, Judge: true } node &&
            node.Time == free && document.Selection.Id == node.Id && updates == 1 && document.ChangeVersion == originalVersion + 1);
        document.Undo();
        check("PATH: one undo removes the whole insertion", hold.Nodes.Count == 1 && !document.CanUndo);
        document.Redo();
        check("PATH: redo restores the same off-grid time", hold.Nodes.Count == 2 && hold.Nodes[0].Time == free);

        var version = document.ChangeVersion;
        var reports = notices.Count;
        foreach (var time in new[] { hold.Time, free, At(2, 1), At(9, 4) }) Insert(time);
        check("PATH: the head, existing node, tail and beyond-tail result are rejected, without history or an update",
            document.ChangeVersion == version && hold.Nodes.Count == 2 && updates == 1 && notices.Count == reports + 4);
        document.Undo();
        foreach (var time in new[] { At(1001, 1000), At(1999, 1000), At(4, 3) })
        {
            Insert(time);
            check($"PATH: resolved {time} bypasses the Shell grid, including near both ends and a non-binary grid point",
                hold.Nodes.Count == 2 && hold.Nodes[0].Time == time && hold.Nodes[1].Time == At(2, 1));
            if (hold.Nodes.Count == 2) document.Undo();
        }

        // The move request produced by a time-only narrow-Tap drag must preserve both geometric fields.
        var tap = document.SelectedChart.Notes.Single(note => note.Id == "narrow");
        document.GridDivisor = 8;
        editing.MoveNote(document, [tap.Id], JsonSerializer.SerializeToElement(new
        {
            noteId = tap.Id, startBar = .5, endBar = .625, startCenter = tap.Center,
            endCenter = tap.Center, snap = true, positionStep = .1,
        }));
        check("SELECT: time-only move leaves a legal narrow Tap's width and off-grid center untouched",
            tap.Time == At(5, 8) && tap.Width == .02 && tap.Center == 2.537);
    }

    private static EditorDocument CreateDocument()
    {
        const string id = "main";
        var chart = new V2Chart
        {
            ChartId = id, AudioOffsetSec = 0, Bpms = [new(ExactBarTime.Zero, 120)], NotesLeft = [], NotesRight = [],
            NotesCenter = [
                new V2BasicNote { Id = "narrow", Type = V2NoteType.Tap, Time = At(1, 2), Center = 2.537, Width = .02 },
                new V2PathNote
                {
                    Id = "path", Type = V2NoteType.Hold, Time = ExactBarTime.One, Center = 2, Width = 1,
                    Nodes = [new() { Id = "tail", Time = At(2, 1), Center = 4, Width = 3, Judge = true, JudgeWasExplicit = true }],
                },
            ],
        };
        var pack = new V2Pack
        {
            Id = "editor.path-verification", Revision = 1, Title = "Path Test", Artist = "Verification", Audio = "audio.wav",
            Charts = [new() { Id = id, Difficulty = V2Difficulty.Hard, Level = 12, Charters = ["Verification"], File = "charts/main.json" }],
        };
        var document = EditorDocument.FromPackage(null, pack, new Dictionary<string, V2Chart> { [id] = chart });
        document.GridDivisor = 4;
        return document;
    }

    private static ExactBarTime At(int numerator, int denominator) => ExactBarTime.FromFraction(numerator, denominator);
}
