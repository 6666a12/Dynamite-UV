using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;
using static CoreTests.CoreTestSupport;

namespace CoreTests;

internal static class V2MixerEndpointTests
{
    internal static void Run()
    {
        static ExactBarTime Bar(long numerator, long denominator = 1) => ExactBarTime.FromFraction(numerator, denominator);
        var head = Bar(1, 10);
        var tails = new[] { Bar(11, 50), Bar(9, 40), Bar(49, 100), Bar(59, 20) };
        foreach (var tail in tails)
        {
            var path = Mixer(head, tail);
            var expected = V2MixerTicks.Enumerate(path).Select(tick => (ExactBarTime?)tick).LastOrDefault();
            Check(V2MixerTicks.LastTick(path) == expected, $"Mixer final tick agrees with enumeration at tail {tail}");
        }
        var longMixer = Mixer(head, head + Bar(1_000_001, 8) + Bar(1, 32));
        Check(V2MixerTicks.TickCount(longMixer) == 1_000_001 &&
              V2MixerTicks.LastTick(longMixer) == head + Bar(1_000_001, 8),
            "Mixer exact endpoint arithmetic has no artificial tick limit");

        var entry = new V2ChartEntry
        {
            Id = "main", Difficulty = V2Difficulty.Hard, Level = 9, Charters = ["Fixture"], File = "main.json",
        };
        var pack = new V2Pack
        {
            Id = "mixer-endpoint", Revision = 1, Title = "Mixer endpoint", Artist = "Fixture", Audio = "fixture.wav", Charts = [entry],
        };
        var chart = new V2Chart
        {
            ChartId = entry.Id, AudioOffsetSec = 0,
            Bpms = [new(Bar(0), 240), new(Bar(1, 4), 120)],
            NotesLeft = [Mixer(head, Bar(49, 100))], NotesCenter = [], NotesRight = [],
        };
        // Last tick: 19/40 bar = .7s under this tempo change; authored visual tail = .73s.
        var resolved = Validate(chart, .65);
        Check(resolved.BpmTimeline.ToSeconds(Bar(19, 40)) == .7 &&
              resolved.BpmTimeline.ToSeconds(Bar(49, 100)) > .70,
            "50 ms codec tolerance is applied to the actual final tick across BPM changes, not the unjudged visual tail");
        Check(Reject(chart, .6499).Contains("last main judgement at 0.7s", StringComparison.Ordinal),
            "a final actual tick after the codec tolerance still rejects the package");
        Check(Reject(chart with { AudioOffsetSec = -.125 }, 1).Contains("at 0+1/10 maps before audio start", StringComparison.Ordinal),
            "Mixer head is the first checked judgement even when all subsequent ticks are after audio start");

        foreach (var version in new[] { V2Format.FormatVersion, V2Format.MotionVersion })
        {
            var other = Mixer(head, Bar(59, 20));
            var mixed = chart with { FormatVersion = version, NotesRight =
                [other with { Id = "Mixer", Nodes = [other.Nodes.Single() with { Id = "other-tail" }] }] };
            var runtime = V2RuntimeAdapter.Adapt(mixed);
            var plan = JudgePlan.Build(runtime.RuntimeChart, JudgeSettings.ForPreset(JudgePreset.Hard));
            var expected = mixed.AllNotes.SelectMany(item =>
                V2MixerTicks.Enumerate((V2PathNote)item.Note).Select(tick =>
                    (runtime.Metadata.BpmTimeline.ToSeconds(tick), item.Track, runtime.RuntimeIdsBySourceId[item.Note.Id])))
                .OrderBy(item => item.Item1);
            Check(plan.Units.Where(u => u.Category == ScoreCategory.MixerHolding)
                    .Select(u => (u.Time, u.Track, u.NoteId)).SequenceEqual(expected) &&
                plan.HeadlineUnitCount == V2SemanticValidator.CountMainJudgements(mixed),
                $"v{version} Mixer ticks keep exact tempo, rail, identity, ties and count across tracks");
        }
        var shortMixer = chart with { NotesLeft = [Mixer(head, Bar(11, 50))] };
        _ = Validate(shortMixer, .051);
        Check(V2SemanticValidator.CountMainJudgements(shortMixer) == 1,
            "a Mixer shorter than an eighth bar checks the head only");

        // The supplied duration is synthetic; this test deliberately never adapts or plays
        // the chart. An enumerating bounds check could not finish over 80 billion ticks.
        var huge = chart with { NotesLeft = [Mixer(head, Bar(10_000_000_000))] };
        var hugeTimeline = new V2BpmTimeline(huge.Bpms, huge.AudioOffsetSec);
        var final = hugeTimeline.ToSeconds(V2MixerTicks.LastTick((V2PathNote)huge.NotesLeft[0])!.Value);
        _ = Validate(huge, final);
        Check(Reject(huge, final - 1).Contains("exceeds audio duration", StringComparison.Ordinal),
            "audio bounds handle a huge sparse Mixer directly without expanding or rejecting its tick count");
        return;

        V2ResolvedChart Validate(V2Chart source, double duration) => V2PackageValidator.ValidateEntry(pack, entry,
            new V2PackageValidationHooks { LoadChart = _ => source, AudioDurationSeconds = _ => duration });
        string Reject(V2Chart source, double duration)
        {
            try { _ = Validate(source, duration); }
            catch (V2DiagnosticException ex) when (ex.SourceName == entry.File && ex.JsonPointer == "/") { return ex.Reason; }
            return "package was accepted";
        }
    }

    private static V2PathNote Mixer(ExactBarTime head, ExactBarTime tail) => new()
    {
        Id = "mixer", Type = V2NoteType.Mixer, Time = head, Center = 2, Width = 1,
        Nodes = [new() { Id = "mixer-tail", Time = tail, Center = 2, Width = 1 }],
    };
}
