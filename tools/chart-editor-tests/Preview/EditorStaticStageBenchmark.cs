using System.Diagnostics;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

/// <summary>Original deterministic chart; no package, IPC, audio, engine objects or GPU.
/// The node model counts NoteView + its mesh/ColorRect, segment polygon and optional Hold outline.
/// Persistent stage roots, resources and all playback/HUD nodes are excluded in both models.</summary>
internal static class EditorStaticStageBenchmark
{
    internal static V2Chart Chart(int count, bool edited = false)
    {
        var tracks = new List<V2Note>[] { [], [], [] };
        for (int i = 0; i < count; i++)
        {
            string id = $"p{i:D6}";
            var time = ExactBarTime.FromFraction(i, 16);
            double center = .5 + (i % 11) * .4 + (edited && i == 160 ? .125 : 0);
            double rate = (i % 3) switch { 0 => .5, 1 => 1.75, _ => 1 };
            V2Note note = (i % 16) switch
            {
                0 or 1 => new V2PathNote
                {
                    Id = id, Type = i % 16 == 0 ? V2NoteType.Hold : V2NoteType.Mixer,
                    Time = time, Center = center, Width = 1, ScrollSpeedMultiplier = rate,
                    Nodes = [new() { Id = id + "t", Time = time + ExactBarTime.FromFraction(i < 2 ? 32 : 1, 1),
                        Center = 2.75, Width = .75, Judge = i % 16 == 0 ? true : null, JudgeWasExplicit = i % 16 == 0 }],
                },
                _ => new V2BasicNote
                {
                    Id = id, Time = time, Center = center, Width = 1, ScrollSpeedMultiplier = rate,
                    Type = (i % 16) switch { 2 => V2NoteType.BarLine, 3 => V2NoteType.ExTap,
                        4 => V2NoteType.Drag, 5 => V2NoteType.Mine, _ => V2NoteType.Tap },
                },
            };
            tracks[i % 3].Add(note);
        }
        return new() { ChartId = "x2-original", AudioOffsetSec = 0, Bpms = [new(ExactBarTime.Zero, 240)],
            ScrollSpeeds = [new() { Time = ExactBarTime.Zero, Value = 1 },
                new() { Time = ExactBarTime.FromFraction(12, 1), Value = .55 },
                new() { Time = ExactBarTime.FromFraction(20, 1), Value = 1.25 }],
            NotesLeft = tracks[0], NotesCenter = tracks[1], NotesRight = tracks[2] };
    }

    internal static int LegacyNodeDemand(IReadOnlyList<Note> notes, V2RuntimeChartMetadata metadata)
    {
        var byId = notes.ToDictionary(n => n.Id);
        int nodes = 0;
        foreach (var n in notes)
        {
            if (n.V2Metadata is not { } source || metadata.RuntimeIdsBySourceId.ContainsKey(source.SourceId)) nodes += 2;
            if (n.SubNoteId < 0 || !byId.ContainsKey(n.SubNoteId)) continue;
            nodes += n.Type switch { NoteType.HoldHead or NoteType.HoldNode => 2,
                NoteType.MixerHead or NoteType.MixerNode => 1, _ => 0 };
        }
        return nodes;
    }

    // Same slot policy as the display, using integers instead of native objects. A material
    // note and a BarLine need different families, and both own a child, hence weight two.
    internal sealed class ModelSlots
    {
        private readonly EditorStaticStageSlots<int> _materials = new(), _bars = new(), _polys = new(), _frames = new();
        public int Created, Destroyed;
        public int Apply(EditorStaticStagePlan plan)
        {
            int demand = 0;
            Created = Destroyed = 0;
            int Create(int weight) { Created += weight; return weight; }
            void Release(int weight) => Destroyed += weight;
            foreach (var p in plan.Bodies)
                demand += (p.Note.Type == NoteType.BarLine ? _bars : _materials).Take(2, Create);
            foreach (var link in plan.Links)
            {
                demand += _polys.Take(1, Create);
                if (link.From.Note.Type is NoteType.HoldHead or NoteType.HoldNode) demand += _frames.Take(1, Create);
            }
            _materials.Finish(static _ => { }, Release); _bars.Finish(static _ => { }, Release);
            _polys.Finish(static _ => { }, Release); _frames.Finish(static _ => { }, Release);
            return demand;
        }
    }

    public static void Run()
    {
        Console.WriteLine("Pure model only; 1920x1080, actual renderer origin=(0,40), t=10s, player=1; original chart, one Hold head moved. No IPC, HWND or GPU.");
        Console.WriteLine("Edit ms = SetSource + rebuild index + query + integer slot reconciliation; pre-adapted chart arrays. Seek ms = cached query only. Medians of 7 after warmup.");
        Console.WriteLine("heads,runtime,old_edit_create,old_edit_destroy,blocks,entries_tested,bodies,links,cold_nodes,new_edit_create,new_edit_destroy,edit_ms,seek_ms");
        var view = EditorStaticViewport.FromControl(1920, 1080, 0, 40, 1);
        foreach (int count in new[] { 1_000, 10_000, 50_000 })
        {
            var before = V2RuntimeAdapter.Adapt(Chart(count));
            var after = V2RuntimeAdapter.Adapt(Chart(count, edited: true));
            var oldNotes = before.RuntimeChart.AllNotes.ToArray();
            var newNotes = after.RuntimeChart.AllNotes.ToArray();
            int oldDestroyed = LegacyNodeDemand(oldNotes, before.Metadata), oldCreated = LegacyNodeDemand(newNotes, after.Metadata);
            var plan = new EditorStaticStagePlan();
            var slots = new ModelSlots();
            double[] editMs = new double[7], seekMs = new double[7];
            int coldNodes = 0, bodies = 0, links = 0, tested = 0;
            for (int round = -1; round < editMs.Length; round++)
            {
                plan.SetSource(oldNotes, before.Metadata);
                plan.Refresh(true, view, 10, 1);
                slots.Apply(plan);
                if (round == -1) coldNodes = slots.Created;
                long start = Stopwatch.GetTimestamp();
                plan.SetSource(newNotes, after.Metadata);
                plan.Refresh(true, view, 10, 1);
                slots.Apply(plan);
                if (round >= 0) editMs[round] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                bodies = plan.Bodies.Count; links = plan.Links.Count; tested = plan.EntriesTested;
                start = Stopwatch.GetTimestamp();
                plan.Refresh(true, view, 10.03125, 1);
                if (round >= 0) seekMs[round] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            Array.Sort(editMs); Array.Sort(seekMs);
            Console.WriteLine(FormattableString.Invariant($"{count},{newNotes.Length},{oldCreated},{oldDestroyed},{plan.BlockCount},{tested},{bodies},{links},{coldNodes},{slots.Created},{slots.Destroyed},{editMs[3]:F3},{seekMs[3]:F3}"));
        }
    }
}
