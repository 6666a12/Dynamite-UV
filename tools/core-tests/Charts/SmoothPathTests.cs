using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;

namespace CoreTests;

public static class SmoothPathTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("[17g] Smooth run boundaries, binary64 compatibility and long path");
        TestMixedRuns(check);
        TestNonfiniteSlope(check);
        TestLongRun(check);
    }

    private static void TestMixedRuns(Action<bool, string> check)
    {
        var path = new V2PathNote
        {
            Id = "mixed", Type = V2NoteType.Mixer, Time = Fraction(1, 16), Center = .4, Width = .6,
            CurveToNext = V2PathCurve.Smooth,
            Nodes =
            [
                Node("a", Fraction(1, 5), 1.75, 1.05, V2PathCurve.Smooth),
                Node("b", Fraction(7, 16), 2.8, .8, V2PathCurve.Hold),
                Node("c", Fraction(3, 5), 2.4, 1.7, V2PathCurve.Smooth),
                Node("d", Fraction(5, 6), .05, 1.3, V2PathCurve.Smooth),
                Node("e", Fraction(9, 8), 1.2, .7, V2PathCurve.EaseInQuad),
                Node("f", Fraction(5, 4), 3.65, .9, V2PathCurve.Smooth),
                Node("g", Fraction(3, 2), 2.3, 1.6, null),
            ],
        };
        var evaluator = new V2PathEvaluator(path);
        check(evaluator.IsFiniteAndPositive(out _, out _), "mixed Smooth/hold/easing path validates");

        var times = path.Nodes.Select(node => node.Time).Prepend(path.Time).ToArray();
        foreach (var node in path.Nodes)
        {
            var expected = new V2PathSample(node.Center, node.Width);
            check(evaluator.Evaluate(node.Time) == expected, $"exact sample preserves control point {node.Id}");
        }
        check(evaluator.EvaluateRuntime(Math.BitDecrement(times[3].ToDouble())) == new V2PathSample(2.8, .8),
            "Hold separator retains its left limit before the next Smooth run");
        foreach (var (start, count) in new[] { (0, 3), (3, 3), (6, 2) })
        {
            check(evaluator.CenterSlopesFor(start).Count == count && evaluator.WidthSlopesFor(start).Count == count,
                $"center and width share Smooth run starting at interval {start}");
        }
        var singletonCenter = (2.3 - 3.65) / .25;
        var singletonWidth = (1.6 - .9) / .25;
        check(evaluator.CenterSlopesFor(6).SequenceEqual(new[] { singletonCenter, singletonCenter }) &&
              evaluator.WidthSlopesFor(6).SequenceEqual(new[] { singletonWidth, singletonWidth }),
            "single-segment Smooth run uses only its own secant at both ends");

        // Pre-indexing IEEE 754 fingerprint: slopes, both evaluators, and ordered receiver cuts.
        // This also preserves rounded-runtime interpolation at boundaries (including easing at u=1).
        using var stream = new MemoryStream();
        using var bits = new BinaryWriter(stream);
        foreach (var start in new[] { 0, 3, 6 })
        {
            foreach (var slope in evaluator.CenterSlopesFor(start)) bits.Write(slope);
            foreach (var slope in evaluator.WidthSlopesFor(start)) bits.Write(slope);
        }
        WriteSample(Fraction(0, 1));
        for (var i = 0; i + 1 < times.Length; i++)
            foreach (var u in new[] { Fraction(0, 1), Fraction(1, 7), Fraction(1, 2), Fraction(5, 6) })
                WriteSample(times[i] + (times[i + 1] - times[i]) * u);
        WriteSample(times[^1]);
        WriteSample(Fraction(2, 1));
        foreach (var receiver in new[] { .4, 1.35, 2.1, 3.65 })
        {
            var cuts = new List<double>();
            evaluator.AddReceiverBoundaries(.1, 1.48, receiver, cuts, receiverHalfWidth: .03125);
            bits.Write(cuts.Count);
            foreach (var cut in cuts) bits.Write(cut);
        }
        bits.Flush();
        var fingerprint = V2GameplayDigest.Sha256Hex(stream.ToArray());
        check(fingerprint == "21c44293e6c68954fb5a86935a4be23b7dc9681a8285547fd887ca0da005d2a4",
            $"mixed Smooth sample and receiver bits match baseline: {fingerprint}");

        var chart = new V2Chart
        {
            ChartId = "smooth-cache", AudioOffsetSec = 0,
            Bpms = [new V2BpmEvent(ExactBarTime.Zero, 120)],
            NotesLeft = [path], NotesCenter = [], NotesRight = [],
        };
        var digest = V2GameplayDigest.Compute(chart, JudgePreset.Hard, V2GameplayDigest.Sha256Hex([])).Sha256;
        check(digest == "f18a7354a9b9605783fc3578c87673560e177ab51f538dbb5076ee4f4f227a81",
            $"mixed Smooth chart gameplay Digest is unchanged: {digest}");

        var runtimeChart = V2RuntimeAdapter.Adapt(chart).RuntimeChart;
        var plan = JudgePlan.Build(runtimeChart, JudgeSettings.ForPreset(JudgePreset.Hard));
        var sustain = plan.Sustains.Values.Single();
        var ticks = plan.Units.Where(unit => unit.Category == ScoreCategory.MixerHolding).Select(unit => unit.Time).ToArray();
        var runtime = new MixerRuntime(sustain, sustain.V2BpmTimeline!.RuntimeBarAt);
        var grades = new List<JudgeGrade>();
        runtime.AdvanceFrame(sustain.EndTime, [],
            [new(sustain.StartTime, 1, .4), new(.15, 1, null), new(1.22, 2, 2.4), new(1.23, 2, null)],
            ticks, (_, grade) => grades.Add(grade));
        var gradeSequence = string.Concat(grades.Select(grade => grade switch
        {
            JudgeGrade.Perfect => 'P', JudgeGrade.Miss => 'M', _ => '?',
        }));
        check(gradeSequence == "PMMMPMMMMPP", $"mixed Smooth Mixer grade replay matches baseline: {gradeSequence}");

        void WriteSample(ExactBarTime time)
        {
            var exact = evaluator.Evaluate(time);
            var rounded = evaluator.EvaluateRuntime(time.ToDouble());
            bits.Write(exact.Center);
            bits.Write(exact.Width);
            bits.Write(rounded.Center);
            bits.Write(rounded.Width);
        }
    }

    private static void TestNonfiniteSlope(Action<bool, string> check)
    {
        var path = new V2PathNote
        {
            Id = "slope-overflow", Type = V2NoteType.Mixer, Time = ExactBarTime.Zero, Center = 0, Width = 1,
            Nodes =
            [
                Node("a", Fraction(1, 2), 0, 1, V2PathCurve.Smooth),
                Node("b", Fraction(3, 4), 1, 1, V2PathCurve.Smooth),
                Node("c", Fraction(1, 1), 1e308, 1, null),
            ],
        };
        var evaluator = new V2PathEvaluator(path);
        check(!evaluator.IsFiniteAndPositive(out var failingInterval, out var reason) &&
              failingInterval == 1 && reason == "pchip-v1 slope is nonfinite",
            "a nonfinite slope anywhere in a Smooth run is reported at its first interval");
    }

    private static void TestLongRun(Action<bool, string> check)
    {
        const int count = 4096;
        var path = MakeLongRun(count);
        var evaluator = new V2PathEvaluator(path);
        check(evaluator.IsFiniteAndPositive(out _, out _) && evaluator.CenterSlopesFor(0).Count == count + 1 &&
              evaluator.WidthSlopesFor(0).Count == count + 1, "long uninterrupted Smooth run validates end to end");

        var midpointsMatch = true;
        for (var i = 1; i < count - 1; i++)
        {
            // Alternating extrema force both endpoint slopes of each interior interval to zero.
            var time = Fraction(2 * i + 1, 128);
            var expected = new V2PathSample(2, 1.5);
            midpointsMatch &= evaluator.Evaluate(time) == expected && evaluator.EvaluateRuntime(time.ToDouble()) == expected;
        }
        check(midpointsMatch, "long Smooth run uses both cached slope pairs for every interior interval");
        var cuts = new List<double>();
        evaluator.AddReceiverBoundaries(path.Time.ToDouble(), path.EndTime.ToDouble(), 2, cuts);
        check(cuts.Count == 4 * count - 2, "long Smooth run retains two crossings per interval and all internal endpoints");
    }

    private static V2PathNote MakeLongRun(int count) => new()
    {
        Id = "long-smooth", Type = V2NoteType.Mixer, Time = ExactBarTime.Zero, Center = 0, Width = 1,
        CurveToNext = V2PathCurve.Smooth,
        Nodes = Enumerable.Range(1, count).Select(i =>
            Node($"n{i}", Fraction(i, 64), i % 2 == 0 ? 0 : 4, 1 + i % 2,
                i == count ? null : V2PathCurve.Smooth)).ToArray(),
    };

    private static ExactBarTime Fraction(int numerator, int denominator) => ExactBarTime.FromFraction(numerator, denominator);

    private static V2PathNode Node(string id, ExactBarTime time, double center, double width, V2PathCurve? curve) => new()
    {
        Id = id, Time = time, Center = center, Width = width, CurveToNext = curve,
    };
}
