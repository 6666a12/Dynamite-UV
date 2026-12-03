using DynamiteUniverse.Shared.Storyboard;

namespace CoreTests;

// Opt-in integration with generated files; default tests don't require Python, fonts or a generated pack.
internal static class StoryboardAuthorSampleTests
{
    internal static void Run(string typePack, string sweepPack, Action<bool, string> check)
    {
        var type = Load(typePack, "type-study");
        var entering = Sample(type, .750).Draw.ToDictionary(x => x.Id);
        var settled = Sample(type, 1.350).Draw.ToDictionary(x => x.Id);
        check(new[] { "title-ink", "subtitle-ink" }.All(id => entering.TryGetValue(id, out var start) &&
            settled.TryGetValue(id, out var end) && start.Opacity == 0 && end.Opacity == 1 &&
            end.Transform.M31 - start.Transform.M31 == 120) && Sample(type, 3.3).Draw.Length == 0,
            "Type Study: both title lines fade in and move together, then stop at the exclusive end");

        var first = Sample(type, 3.8);
        var next = Sample(type, 3.980);
        var full = Sample(type, 4.52);
        var reverse = Sample(type, 3.8);
        check(first.Draw.Single().Transform == next.Draw.Single().Transform &&
            Sample(type, 3.979).Clip.Single().Width == first.Clip.Single().Width &&
            first.Clip.Single().Width < next.Clip.Single().Width && full.Clip.Single().Width == full.Draw.Single().Width &&
            first.Draw.SequenceEqual(reverse.Draw) && first.Clip.SequenceEqual(reverse.Clip),
            "Type Study: typewriter keeps position, steps the reveal and seeks backward deterministically");

        var before = Sample(type, 7.399).Draw;
        var after = Sample(type, 7.4).Draw;
        check(before.Length == 4 && after.Length == 4 && before[0].Tint == after[1].Tint &&
            before[1].Tint == after[0].Tint && before[0].Tint != before[1].Tint &&
            before[2].Tint == after[2].Tint && before[3].Tint == after[3].Tint,
            "Type Study: word highlight switches exactly at its cue without recoloring other words");

        var initial = Sample(type, 10.1);
        var mid = Sample(type, 11.025);
        var later = Sample(type, 11.3);
        var again = Sample(type, 11.025);
        var final = Sample(type, 14);
        check(initial.Draw.Single().Id == "karaoke-neutral-ink" && final.Draw.Single().Id == "karaoke-fill-ink" &&
            mid.Draw.Length == 2 && mid.Clip.Length == 2 && mid.Clip[0].X == mid.Clip[1].Width &&
            Math.Abs(mid.Clip.Sum(c => c.Width) - mid.Draw[0].Width) < .001f &&
            later.Clip[1].Width > mid.Clip[1].Width && again.Clip.SequenceEqual(mid.Clip) &&
            Sample(type, 15).Draw.Length == 0,
            "Type Study: karaoke masks are complementary, fill continuously, and stop at the exclusive end");

        var sweep = Load(sweepPack, "switchyard");
        var firstOverlap = Lamps(sweep, 1.48);
        var secondOverlap = Lamps(sweep, 1.60);
        var empty = Lamps(sweep, 1.94);
        check(firstOverlap.Count == 2 && firstOverlap["pulse-study:left"] > .79f && firstOverlap["pulse-study:center"] == 0 &&
            secondOverlap.Count == 3 && secondOverlap.Values.All(v => v > 0) && empty.Count == 0 &&
            firstOverlap.SequenceEqual(Lamps(sweep, 1.48)), "Sweep Study: staggered lamps overlap and can be sampled out of order");
    }

    private static (StoryboardDrawItem[] Draw, StoryboardClipRect[] Clip) Sample(StoryboardSampler sampler, double at)
    {
        var draw = new List<StoryboardDrawItem>();
        sampler.Sample(at, draw);
        return (draw.ToArray(), sampler.Clips.ToArray());
    }

    private static Dictionary<string, float> Lamps(StoryboardSampler sampler, double at) => Sample(sampler, at).Draw
        .Where(d => d.Id.StartsWith("pulse-study:", StringComparison.Ordinal)).ToDictionary(d => d.Id, d => d.Opacity);

    internal static StoryboardSampler Load(string path, string chartId)
    {
        var result = StoryboardValidation.OpenBoundPreview(path, chartId);
        return result.Preview?.Sampler ?? throw new InvalidDataException(
            $"Expected a bound {chartId} sample: {string.Join("; ", result.Check.Diagnostics)}");
    }
}
