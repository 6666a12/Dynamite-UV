using System.Numerics;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using G = DynamiteUniverse.Shared.Chart.GameplayStageGeometry;

/// <summary>Pure differential coverage of the display plan, not a raster/engine/latency test.</summary>
internal static class EditorStaticStageTests
{
    private static void Require(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("static stage: " + why);
    }

    private readonly record struct Host(float Width, float Height, float PanX = 0, float PanY = 0)
    {
        public float Scale => Math.Min(Width / 1920f, Height / 1080f);
        // Independent forward map through the same hierarchy as the native editor:
        // note -> renderer (0,40) -> scaled/panned stage -> whole clipping Control.
        public Vector2 Root => (new Vector2(Width, Height) - new Vector2(1920, 1080) * Scale) / 2 +
            new Vector2(PanX, PanY) * Scale;
        public Vector2 Transform(Vector2 point) => Root + (point + new Vector2(0, 40)) * Scale;
        public EditorStaticViewport View
        {
            get { var origin = Transform(Vector2.Zero); return EditorStaticViewport.FromControl(Width, Height, origin.X, origin.Y, Scale); }
        }
        public bool Touches(Vector2 a, Vector2 b)
        {
            var lo = Transform(Vector2.Min(a, b)); var hi = Transform(Vector2.Max(a, b));
            return hi.X >= 0 && hi.Y >= 0 && lo.X <= Width && lo.Y <= Height;
        }
    }

    private static ExactBarTime At(int n, int d = 1) => ExactBarTime.FromFraction(n, d);
    private static V2BasicNote Tap(string id, ExactBarTime time, double rate = 1, double width = 1) => new()
    { Id = id, Type = V2NoteType.Tap, Time = time, Center = 2.5, Width = width, ScrollSpeedMultiplier = rate };
    private static V2PathNote Path(string id, bool hold, V2PathCurve curve, int first = 0, int last = 32) => new()
    {
        Id = id, Type = hold ? V2NoteType.Hold : V2NoteType.Mixer, Time = At(first), Center = .5, Width = .8,
        CurveToNext = curve, Nodes = [new() { Id = id + "t", Time = At(last), Center = 4.8, Width = 2,
            Judge = hold ? true : null, JudgeWasExplicit = hold }],
    };
    private static V2Chart Blank => new() { ChartId = "x2-regression", AudioOffsetSec = 0,
        Bpms = [new(At(0), 240)], NotesLeft = [], NotesCenter = [], NotesRight = [] };

    public static void Run()
    {
        Crossings();
        PanAndMargins();
        DifferentialRatesAndCurves();
        SnapshotAndPool();
        Console.WriteLine("PASS static editor display: crossings, variable rates, pan + letterbox, source order, hidden revisions, slot reuse and uncapped density (pure model)");
    }

    private static void Crossings()
    {
        var a = V2RuntimeAdapter.Adapt(Blank with
        {
            NotesLeft = [Path("lh", true, V2PathCurve.Linear), Path("lm", false, V2PathCurve.Linear)],
            NotesCenter = [Path("ch", true, V2PathCurve.Linear), Path("cm", false, V2PathCurve.Linear)],
            NotesRight = [Path("rh", true, V2PathCurve.Linear), Path("rm", false, V2PathCurve.Linear)],
        });
        var plan = NewPlan(a);
        var host = new Host(1920, 1080);
        CheckOracle(a, plan, host, 12, 1);
        Require(plan.Bodies.Count == 0 && plan.Links.Count == 6,
            "both endpoints of every long Hold/Mixer are offscreen; all six segments cross the viewport");

        // Both endpoints are in the FUTURE of this clock. PAN into the middle of a side link;
        // accepting only current-time-active sustains, or requiring a visible endpoint, fails.
        var future = V2RuntimeAdapter.Adapt(Blank with { NotesLeft = [Path("future", true, V2PathCurve.Linear, 4, 10)] });
        plan = NewPlan(future);
        CheckOracle(future, plan, new Host(1920, 1080, -5400, 0), 0, 1);
        Require(plan.Bodies.Count == 0 && plan.Links.Count == 1, "future-only panned crossing");
    }

    private static void PanAndMargins()
    {
        var a = V2RuntimeAdapter.Adapt(Blank with
        {
            NotesLeft = [Tap("wide", At(11, 5))], NotesCenter = [Tap("past", At(0)),
                Tap("halo", At(9, 10)), Tap("tall", At(3, 2)), Tap("slow-future", At(200), .002)],
        });
        var plan = NewPlan(a);
        void MustSee(Host host, double now, string id)
        {
            CheckOracle(a, plan, host, now, 1);
            var n = a.RuntimeChart.AllNotes.Single(n => n.Id == a.RuntimeIdsBySourceId[id]);
            var center = Position(n, a.Metadata, now, 1);
            Require(host.Touches(center - HalfSize(n), center + HalfSize(n)), id + " fixture really touches the Control");
            Require(plan.Bodies.Any(p => p.Note.Id == n.Id), id + " body (not just 0..790 travel)");
        }
        MustSee(new(3200, 1080, 350, 75), 0, "wide");        // in horizontal letterbox beyond design x=1920-PanX
        MustSee(new(1920, 3000, 30, 120), 0, "tall");        // in vertical letterbox above design y=-40-PanY
        MustSee(new(1920, 1080, 0, -1600), 1, "past");       // translated behind the rail, not a playback spawn window
        MustSee(new(1280, 720), 0, "slow-future");
        MustSee(new(1920, 1080), 0, "halo");                 // centre is above y=0; material pad still touches
        var halo = a.RuntimeChart.AllNotes.Single(n => n.Id == a.RuntimeIdsBySourceId["halo"]);
        Require(new Host(1920, 1080).Transform(Position(halo, a.Metadata, 0, 1)).Y < -12,
            "halo fixture body itself is above the viewport");
        var tinyWindow = EditorStaticViewport.FromControl(1920, 1080, 0, 40, 1, .02f);
        Require(tinyWindow.Left < -199 && tinyWindow.Right > 2119 &&
            EditorStaticViewport.FromControl(1920, 1080, 0, 40, 1, 0) == EditorStaticViewport.Unbounded,
            "pixel margin expands in a tiny window; undefined projection fails open");
        // Exercise the exact source/head-ID path used to supply marquee candidates, not the
        // display set. A chart-space drag from bar 0 to 2 still finds three now-offscreen heads.
        plan.Refresh(true, new Host(1920, 1080).View, 8, 1);
        var crossScreen = a.Metadata.SourceChart.NotesCenter.Where(n => n.Time >= At(0) && n.Time <= At(2) &&
            n.Center >= 2 && n.Center <= 3).Select(n => a.RuntimeIdsBySourceId[n.Id]).ToHashSet();
        Require(crossScreen.SetEquals(new[] { "past", "halo", "tall" }.Select(id => a.RuntimeIdsBySourceId[id])) &&
            !plan.Bodies.Any(p => crossScreen.Contains(p.Note.Id)) && a.Metadata.SourceChart.AllNotes.Count() == 5,
            "offscreen chart-space range and source identities remain complete");
    }

    private static void DifferentialRatesAndCurves()
    {
        var chart = EditorStaticStageBenchmark.Chart(420);
        var special = new V2Note[] { Path("bezierHold", true, V2PathCurve.EaseInCubic, 4, 8),
            Path("stepMixer", false, V2PathCurve.Hold, 2, 9), Tap("verySlow", At(80), .002),
            Tap("wideOverscan", At(16), 5, 200) with { Center = -40 }, Tap("fast", At(11), 26) };
        var a = V2RuntimeAdapter.Adapt(chart with { FormatMinor = 1, AudioOffsetSec = -.25,
            Bpms = [new(At(0), 210), new(At(6), 135), new(At(12), 280)],
            ScrollSpeeds = [new() { Time = At(0), Value = 2.75, CurveToNext = V2ScrollCurve.Custom, CustomExpr = "t*t" },
                new() { Time = At(6), Value = .125, CurveToNext = V2ScrollCurve.Hold },
                new() { Time = At(9), Value = 1.7 }, new() { Time = At(15), Value = .33 }],
            NotesRight = chart.NotesRight.Concat(special).OrderBy(n => n.Time).ToArray() });
        Require(a.RuntimeChart.AllNotes.Any(n => n.V2Metadata!.IsShapeSample), "real flattening produced hidden control samples");
        var plan = NewPlan(a);
        foreach (var host in new Host[] { new(1920, 1080), new(800, 600, -720, 311), new(2600, 700, 1400, -650),
                     new(450, 1600, -200, 700), new(1, 1) })
        foreach (double speed in new[] { .1, .6, 1, 2 })
        foreach (double now in new[] { -2d, 0, 3.125, 7.75, 14.4375, 27 })
            CheckOracle(a, plan, host, now, speed);
        plan.Refresh(true, EditorStaticViewport.Unbounded, 0, 1);
        Require(plan.Bodies.Count == a.RuntimeIdsBySourceId.Count &&
            plan.Links.Count == a.RuntimeChart.AllNotes.Count(n => n.SubNoteId >= 0), "unbounded fallback is the exact old view, including all tessellated links");
    }

    private static EditorStaticStagePlan NewPlan(V2RuntimeAdapterResult a)
    {
        var result = new EditorStaticStagePlan(); result.SetSource(a.RuntimeChart.AllNotes.ToArray(), a.Metadata); return result;
    }
    private static float Remaining(Note n, V2RuntimeChartMetadata m, double now, double speed) =>
        (float)VisualScrollMath.DistancePixels(n.Second, now, G.BaseFallSpeedPx, m.ScrollMap.RuntimeSpeedAt(n.BarTime), speed,
            n.V2Metadata?.ScrollSpeedMultiplier ?? 1);
    private static Vector2 Position(Note n, V2RuntimeChartMetadata m, double now, double speed) =>
        G.PositionAt(n.Track, n.Position + .5 * n.Width, Remaining(n, m, now, speed));

    // Full static NoteView quad (not just the logical hit box). Its default fall energy makes
    // the actual material pad 64. The plan is free to keep more than this exhaustive reference.
    private static Vector2 HalfSize(Note n)
    {
        float pad = n.Type == NoteType.BarLine ? 0 : 64;
        Vector2 size = n.Track == Track.Center ? new(G.CenterWidthPx(n.Width), n.Type switch
            { NoteType.BarLine => 6, NoteType.HoldHead or NoteType.HoldNode => 26, _ => 24 }) :
            n.Type == NoteType.BarLine ? new(10, Math.Max(12, (float)n.Width * G.SidePositionUnitPx * G.NoteVisualScale))
                : new(17, Math.Max(12, (float)n.Width * G.SideNoteLengthUnitPx * G.NoteVisualScale));
        return size * .5f + new Vector2(pad);
    }

    private static void CheckOracle(V2RuntimeAdapterResult a, EditorStaticStagePlan plan, Host host, double now, double speed)
    {
        plan.Refresh(true, host.View, now, speed);
        var bodies = plan.Bodies.ToDictionary(p => p.Note.Id);
        var links = plan.Links.ToDictionary(l => l.From.Note.Id);
        var notes = a.RuntimeChart.AllNotes.ToArray();
        var byId = notes.ToDictionary(n => n.Id);
        Require(plan.Bodies.Select(p => p.Note).SequenceEqual(notes.Where(n => bodies.ContainsKey(n.Id))) &&
            plan.Links.Select(l => l.From.Note).SequenceEqual(notes.Where(n => links.ContainsKey(n.Id))), "retained painter order");
        foreach (var n in notes)
        {
            var p = Position(n, a.Metadata, now, speed);
            bool authored = a.RuntimeIdsBySourceId.ContainsKey(n.V2Metadata!.SourceId);
            var half = HalfSize(n);
            if (authored && host.Touches(p - half, p + half)) Require(bodies.ContainsKey(n.Id), $"missed body {n.Id} {host} now={now} speed={speed}");
            if (bodies.TryGetValue(n.Id, out var visible)) Require(authored && visible.Remaining == Remaining(n, a.Metadata, now, speed), "authored body + unchanged travel");
            if (n.SubNoteId < 0) continue;
            var tail = byId[n.SubNoteId];
            var q = Position(tail, a.Metadata, now, speed);
            // Independent sufficient coverage test: AABB of the entire uncut ribbon includes
            // the clipped polygon and its outline. Crossing the judgement line only shortens it.
            float radius = (float)Math.Max(n.Width, tail.Width) * (n.Track == Track.Center ? G.CenterUnitPx : G.SideNoteLengthUnitPx) / 2 + 8;
            var fringe = n.Track == Track.Center ? new Vector2(radius, 2) : new Vector2(2, radius);
            if (host.Touches(Vector2.Min(p, q) - fringe, Vector2.Max(p, q) + fringe))
                Require(links.TryGetValue(n.Id, out var seg) && seg.To.Note == tail && seg.From.Remaining == Remaining(n, a.Metadata, now, speed) &&
                    seg.To.Remaining == Remaining(tail, a.Metadata, now, speed), $"missed/retimed path {n.Id}->{tail.Id} {host}");
        }
    }

    private static void SnapshotAndPool()
    {
        var a = V2RuntimeAdapter.Adapt(EditorStaticStageBenchmark.Chart(1_000));
        var b = V2RuntimeAdapter.Adapt(EditorStaticStageBenchmark.Chart(1_000, true));
        var many = V2RuntimeAdapter.Adapt(Blank with { NotesCenter = Enumerable.Range(0, 6000)
            .Select(i => (V2Note)Tap($"dense{i:D5}", At(10))).ToArray() });
        var plan = NewPlan(a);
        var view = new Host(1920, 1080).View;
        Require(!plan.Refresh(false, view, 10, 1) && plan.IndexBuilds == 0, "hidden cold load does not build an index");
        plan.Refresh(true, view, 10, 1);
        var slots = new EditorStaticStageBenchmark.ModelSlots();
        int initial = slots.Apply(plan);
        Require(initial == slots.Created && slots.Destroyed == 0 && initial < EditorStaticStageBenchmark.LegacyNodeDemand(a.RuntimeChart.AllNotes.ToArray(), a.Metadata),
            "cold demand is the visible geometry, including child and outline nodes");
        Require(!plan.Refresh(true, view, 10, 1), "duplicate size/speed/clock does not resubmit");
        plan.SetSource(many.RuntimeChart.AllNotes.ToArray(), many.Metadata);
        Require(!plan.Refresh(false, view, 2, .1) && plan.IndexBuilds == 1, "never built intermediate hidden snapshot");
        plan.SetSource(b.RuntimeChart.AllNotes.ToArray(), b.Metadata);
        Require(plan.Refresh(true, view, 10, 1) && plan.IndexBuilds == 2, "reveal uses latest snapshot");
        Require(slots.Apply(plan) == initial && slots.Created == 0 && slots.Destroyed == 0,
            "single visible note edit reuses all compatible nodes");
        var moved = plan.Bodies.Single(p => p.Note.Id == b.RuntimeIdsBySourceId["p000160"]).Note;
        Require(b.RuntimeChart.AllNotes.Contains(moved) && !a.RuntimeChart.AllNotes.Contains(moved), "slots receive the revised model, not an old runtime ID");
        plan.SetSource(many.RuntimeChart.AllNotes.ToArray(), many.Metadata); plan.Refresh(true, view, 10, 1);
        Require(plan.Bodies.Count == 6000 && slots.Apply(plan) == 12000, "all co-visible notes retained, no giant-chart hard cap");
        var empty = V2RuntimeAdapter.Adapt(Blank, requireMainJudgement: false);
        plan.SetSource([], empty.Metadata); plan.Refresh(true, view, 10, 1);
        Require(slots.Apply(plan) == 0 && slots.Created == 0 && slots.Destroyed >= 2 * (6000 - 4), "empty revision clears display and releases oversized idle pools");
    }
}
