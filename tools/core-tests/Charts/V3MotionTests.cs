using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;
using DynamiteUniverse.Shared.Judge;
using static CoreTests.CoreTestSupport;

namespace CoreTests;

internal static class V3MotionTests
{
    internal static void Run()
    {
        Console.WriteLine("[v3] Signed chart travel, lateral tracks, and sustained replay");
        SignedHoldExample();
        TempoWeightedProduct();
        LateralAnchors();
        ContactReplay();
        ComposedSineContact();
    }

    private static void SignedHoldExample()
    {
        var hold = Sustain(V2NoteType.Hold, B(4), B(7));
        var chart = Chart(hold) with { ScrollSpeeds = [Scroll(0, -1), Scroll(5, 1), Scroll(8, 0), Scroll(9, 1, null)] };
        var (map, _, runtime) = Adapt(chart);
        Check(Near(map.Travel(runtime, 4, 5), -1) && Near(map.Travel(runtime, 4, 6), 0) &&
            Near(map.Travel(runtime, 4, 7), 1) && Near(map.Travel(runtime, 4.5, 5), -.5),
            "raw signed travel remains unchanged by Hold visual projection");
        var before = map.HoldProjection(runtime, 3.5)!.Value;
        var atHead = map.HoldProjection(runtime, 4)!.Value;
        var stretched = map.HoldProjection(runtime, 5)!.Value;
        var shrunk = map.HoldProjection(runtime, 6)!.Value;
        Check(Near(before.Origin, -.5) && Near(before.Length, 1) &&
            Near(atHead.Origin, 0) && Near(atHead.Length, 1) && Near(atHead.DistanceAt(5), 1d/3) &&
            Near(stretched.Origin, 0) && Near(stretched.Length, 2) && Near(stretched.DistanceAt(6), 1) &&
            Near(shrunk.Length, 1) && map.HoldProjection(runtime, 7)!.Value.Length == 0,
            "Hold translates rigidly before the nominal head, then grows and shrinks without folding");
        Check(map.HoldProjection(null, 2, 3, 4).Length == 0 &&
            map.HoldProjection(null, 1, 8, 9).Length == 0,
            "negative net travel and a zero-speed path both collapse without drawing a backwards ribbon");
        Check(Near(map.Travel(runtime, 8, 9), 0) && Near(map.Travel(runtime, 7.5, 8.5), .5) &&
            map.SpeedAt(runtime, 5) == 1 && map.SpeedAt(runtime, 8) == 0,
            "step velocity is right-continuous; its integral is continuous and zero-speed interval is stationary");
        Check(V3MotionMap.For(V2RuntimeAdapter.Adapt(Chart(Tap()) with { FormatVersion = 2 }).Metadata) is null,
            "v2 keeps the existing projection contract");
    }

    private static void TempoWeightedProduct()
    {
        var note = Tap() with { Time = B(1), SpeedKeys = [Key(-1, -1), Key(0, 1)] };
        var reverse = note with { Id = "reversed", SpeedKeys = [Key(0, -1)] };
        var chart = Chart(note, reverse) with
        {
            AudioOffsetSec = .25,
            Bpms = [new(B(0), 240), new(B(1, 2), 120)],
            ScrollSpeeds = [Scroll(0, 1, V2ScrollCurve.Linear), Scroll(1, 3, null)],
        };
        var (map, adapted, _) = Adapt(chart);
        var runtime = adapted.RuntimeChart.AllNotes.Single(n => n.V2Metadata?.SourceId == note.Id);
        var other = adapted.RuntimeChart.AllNotes.Single(n => n.V2Metadata?.SourceId == reverse.Id);
        Check(Near(map.Travel(runtime, .25, .75), -1d / 3) && Near(map.Travel(runtime, .75, 1.75), 4d / 3) &&
            Near(map.Travel(runtime, .25, 1.75), 1) && Near(map.Travel(runtime, 1.75, .25), -1),
            "local and global tracks multiply before integration; one tempo change reweights the quadratic exactly");
        Check(Near(map.Travel(other, .25, 1.75), -3.25) && Near(map.Travel(null, .25, 1.75), 3.25),
            "one chart can show independent signed travel for same-time notes");
        var cuts = new List<double>();
        map.AddTravelCuts(runtime, .25, 1.75, cuts, extremaOnly: true);
        Check(cuts.Any(x => Near(x, .75)), "zero at a tempo boundary is retained as a visual extremum");
    }

    private static void LateralAnchors()
    {
        var tap = Tap() with { Time = B(4), PositionKeys = [new() { Offset = B(-1), Value = -1,
            CurveToNext = V2ScrollCurve.EaseInOutSine }, Key(0, 0)] };
        var (map, _, note) = Adapt(Chart(tap));
        Check(Near(map.PositionOffset(note, 2), -1) && Near(map.PositionOffset(note, 3.5), -.5) &&
            Near(map.PositionOffset(note, 4.1), 0), "tap lateral timeline survives early samples and holds its final late-hit position");

        var hold = Sustain(V2NoteType.Hold, B(0), B(1)) with
        {
            PositionKeys = [Key(0, 0), Key(1, 1)],
            HeadPositionKeys = [Key(0, .2)],
            Nodes = [new() { Id = "tail", Time = B(1), Center = 0, Width = .2, Judge = true, JudgeWasExplicit = true,
                PositionKeys = [Key(-1, 0), Key(0, .6)] }],
        };
        var (pathMap, compiled, head) = Adapt(Chart(hold));
        var judge = JudgePlan.Build(compiled.RuntimeChart, JudgeSettings.ForPreset(JudgePreset.Hard));
        var path = judge.Sustains[head.Id];
        Check(Near(pathMap.PositionOffset(head, .5, .25), .725) &&
            Near(pathMap.PositionOffset(head, .5, .75), .775) && Near(path.BoundsAtRuntime(.5).Center, .75),
            "whole and node-relative tracks add; drawing a future point and judging the current point share one evaluator");
    }

    private static void ContactReplay()
    {
        var pulse = new[] { Key(0, 0), new V3MotionKey { Offset = B(1, 8), Value = 1 },
            new V3MotionKey { Offset = B(3, 8), Value = 1 }, new V3MotionKey { Offset = B(1, 2), Value = 0 } };
        var hold = Sustain(V2NoteType.Hold, B(0), B(1)) with { PositionKeys = pulse };
        var (_, compiled, head) = Adapt(Chart(hold));
        var settings = JudgeSettings.ForPreset(JudgePreset.Hard);
        var path = JudgePlan.Build(compiled.RuntimeChart, settings).Sustains[head.Id];
        var pointer = new TouchSample(1, Track.Center, 0, ContactPhase.Stationary);
        var projection = new HoldTouchProjection(pointer, null, null);
        var frame = new HoldContactFrame();
        frame.Seed(1, projection);
        var contact = frame.Observe(path, 0, .4, HoldContactState.Contact, settings, _ => 240, 0);
        Check(path.ReplaysHoldGeometry && contact.ContactLostAt is { } lost && Near(lost, .0125),
            "Hold detects a moving note leaving an unmoved finger at its true subframe instant");

        var mixer = hold with { Type = V2NoteType.Mixer, Nodes = [hold.Nodes[0] with { Judge = null, JudgeWasExplicit = false }] };
        var (_, mixerRuntime, mixerHead) = Adapt(Chart(mixer));
        var mixerPath = JudgePlan.Build(mixerRuntime.RuntimeChart, settings).Sustains[mixerHead.Id];
        var cuts = new List<double>();
        MixerContactGeometry.AddBoundaries(mixerPath, 0, .5, 0, cuts);
        Check(cuts.Any(x => Near(x, .0125, 2e-10)) && cuts.Any(x => Near(x, .4875, 2e-10)),
            "stationary Mixer gets both exit and reentry boundaries within a single update");
        var coarse = Grades([1]);
        var fine = Grades(Enumerable.Range(1, 128).Select(i => i / 128d));
        Check(coarse.Count == 8 && coarse.Contains(JudgeGrade.Miss) && coarse[^1] == JudgeGrade.Perfect &&
            coarse.SequenceEqual(fine), "coarse and fine frames give the same v3 Mixer grace and tick results");

        List<JudgeGrade> Grades(IEnumerable<double> samples)
        {
            var runtime = new MixerRuntime(mixerPath, mixerRuntime.Metadata.BpmTimeline.RuntimeBarAt);
            var grades = new List<JudgeGrade>();
            var ticks = Enumerable.Range(1, 8).Select(i => i / 8d).ToArray();
            var previous = 0d;
            foreach (var sample in samples)
            {
                runtime.AdvanceFrame(sample, [], previous == 0 ? [new(0, 1, 0), new(0, 1, null)] : [],
                    ticks.Where(t => t > previous && t <= sample).ToArray(), (_, g) => grades.Add(g));
                previous = sample;
            }
            return grades;
        }
    }

    private static void ComposedSineContact()
    {
        var shape = Sustain(V2NoteType.Mixer, B(0), B(1));
        shape = shape with { CurveToNext = V2PathCurve.EaseInSine,
            Nodes = [shape.Nodes[0] with { Center = 1 }],
            PositionKeys = [Key(0, 0), Key(1, -1)] };
        var (_, compiled, head) = Adapt(Chart(shape));
        var path = JudgePlan.Build(compiled.RuntimeChart, JudgeSettings.ForPreset(JudgePreset.Normal)).Sustains[head.Id];
        var cuts = new List<double>();
        MixerContactGeometry.AddBoundaries(path, 0, 1, 0, cuts);
        var expected = cuts.Where(t => Math.Abs(1 - Math.Cos(Math.PI * t / 2) - t + .1) < 2e-10)
            .Distinct().Order().ToArray();
        Check(expected.Length == 2 && expected[0] < .5 && expected[1] > .5 &&
            !MixerContactGeometry.CanCatch(path.BoundsAtRuntime(.5), 0),
            "true base sine plus cancelling motion has both interior roots even when identical endpoints are covered");
    }

    private static (V3MotionMap Map, V2RuntimeAdapterResult Adapted, Note First) Adapt(V2Chart chart)
    {
        var compiled = V2RuntimeAdapter.Adapt(chart);
        return (V3MotionMap.For(compiled.Metadata)!, compiled, compiled.RuntimeChart.NotesCenter[0]);
    }
    private static V2Chart Chart(params V2Note[] notes) => new()
    {
        FormatVersion = 3, ChartId = "v3-runtime", AudioOffsetSec = 0, Bpms = [new(B(0), 240)],
        NotesLeft = [], NotesCenter = notes, NotesRight = [],
    };
    private static V2BasicNote Tap() => new() { Id = "tap", Type = V2NoteType.Tap, Time = B(1), Center = 2, Width = 1 };
    private static V2PathNote Sustain(V2NoteType type, ExactBarTime from, ExactBarTime to) => new()
    {
        Id = "sustain", Type = type, Time = from, Center = 0, Width = .2,
        Nodes = [new() { Id = "tail", Time = to, Center = 0, Width = .2,
            Judge = type == V2NoteType.Hold ? true : null, JudgeWasExplicit = type == V2NoteType.Hold }],
    };
    private static V2ScrollEvent Scroll(int time, double value, V2ScrollCurve? curve = V2ScrollCurve.Hold) =>
        new() { Time = B(time), Value = value, CurveToNext = curve };
    private static V3MotionKey Key(int offset, double value) => new() { Offset = B(offset), Value = value };
    private static ExactBarTime B(int n, int d = 1) => ExactBarTime.FromFraction(n, d);
    private static bool Near(double a, double b, double epsilon = 1e-11) => Math.Abs(a - b) <= epsilon;
}
