using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static CoreTests.StoryboardTests;

namespace CoreTests;

internal static class StoryboardSequencePhaseTests
{
    private const string Header = """
        storyboard 0
        asset "a" file="a.png"; asset "b" file="b.png"
        """;
    private static readonly Dictionary<string, StoryboardTextureSize> Sizes = new() { ["a"] = new(1, 1), ["b"] = new(1, 1) };

    internal static void Run(Action<bool, string> check)
    {
        MediaModes(check);
        BarRepeats(check);
        BarMidpoints(check);
        DensePhase(check);
        RejectInvalid(check);
    }

    private static void MediaModes(Action<bool, string> check)
    {
        var loop = Compile(Parse(Media("loop", "\"625/3\"", "\"125/3\"", "\"250/3\"")), Sizes);
        var wrap = 149 / 120d;
        var next = 77 / 60d;
        var usage = Usage(loop, 1.3);
        check(usage["a"].SequenceEqual([new(wrap, next)]) && usage["b"].SequenceEqual([new(1.2, wrap), new(next, 1.3)]),
            "UVSB sequence phase: exact wraps past a whole cycle trim image usage at media end");
        check(Agrees(loop, usage, 1.3), "UVSB sequence phase: draw and residency agree in either seek direction");

        var once = Compile(Parse(Media("once-hold", "\"25/2\"", "\"125/3\"", "\"250/3\"")), Sizes);
        var boundary = 295 / 240d;
        usage = Usage(once, 1.5);
        check(usage["a"].SequenceEqual([new(1.2, boundary)]) && usage["b"].SequenceEqual([new(boundary, 1.5)]) &&
              Agrees(once, usage, 1.5), "UVSB sequence phase: once-hold starts in-frame and holds its last image");
        var held = Compile(Parse(Media("once-hold", "\"625/3\"", "\"125/3\"", "\"250/3\"")), Sizes);
        usage = Usage(held, 1.5);
        check(usage.Count == 1 && usage["b"].SequenceEqual([new(1.2, 1.5)]) && Agrees(held, usage, 1.5),
            "UVSB sequence phase: once-hold phase after the sequence starts held, not wrapped");
    }

    private static void BarRepeats(Action<bool, string> check)
    {
        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 120), new(new(2, 0, 1), 240)], -.5);
        var sampler = Compile(Parse(Header + "\n" + """
            clip "place" clock="bar" at="1" duration="1" {
                repeat count=2 period="1"
                sprite "s" {
                    active from="0+1/4" until="1"
                    sequence mode="loop" phase-ms="175/2" {
                        frame "a" duration-ms="175/2"
                        frame "b" duration-ms="225/2"
                    }
                }
            }
            """), Sizes, timeline);
        var usage = Usage(sampler, 4);
        check(usage["b"].Contains(new(2, 2.1125)) && usage["b"].Contains(new(3.75, 3.8625)) && Agrees(sampler, usage, 4),
            "UVSB sequence phase: each Bar iteration applies the same media offset after resolving its own BPM anchor");
    }

    private static void BarMidpoints(Action<bool, string> check)
    {
        foreach (var (numerator, residual, expected) in new[]
        {
            (985162418487297L, 0d, 8d),
            (985162418487297L, Math.ScaleB(1, -106), Math.BitIncrement(8)),
            (985162418487299L, 0d, Math.BitIncrement(Math.BitIncrement(8)))
        })
        {
            var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 240)], residual);
            var prefix = Header + "\n" + FormattableString.Invariant($$"""
                sprite "s" clock="bar" {
                    active from="7+{{numerator}}/1125899906842624" until="9"
                """);
            var sampler = Compile(Parse(prefix + "\n" + """
                    sequence mode="once-hold" phase-ms="1/2" { frame "a" duration-ms="251/2"; frame "b" duration-ms=125 }
                }
                """), Sizes, timeline);
            var usage = Usage(sampler, 8.5);
            check(usage["a"].Single().Until == expected && usage["b"].SequenceEqual([new(expected, 8.5)]) && Agrees(sampler, usage, 8.5),
                "UVSB sequence phase: exact Bar residual and IEEE midpoint ties affect drawing and residency identically");
            var loop = Compile(Parse(prefix + "\n" + """
                    sequence mode="loop" phase-ms="1/2" { frame "a" duration-ms="125/2"; frame "b" duration-ms=63 }
                }
                """), Sizes, timeline);
            usage = Usage(loop, 8.5);
            check(usage["a"][1].From == expected && usage["b"][0].Until == expected && Agrees(loop, usage, 8.5),
                "UVSB sequence phase: exact midpoint parity also controls a loop cycle boundary");
        }
    }

    private static void DensePhase(Action<bool, string> check)
    {
        var sampler = Compile(Parse(Media("loop", "86400000", "\"1/9007199254740991\"", "\"1/9007199254740991\"", 1000)), Sizes);
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(1, items);
        var first = items.Single().Image?.AssetId;
        sampler.Sample(1.009, items);
        sampler.Sample(1, items);
        var usage = Usage(sampler, 1.01);
        check(first == "b" && items.Single().Image?.AssetId == first && usage.Count == 2 &&
              usage.Values.All(intervals => intervals.SequenceEqual([new(1, 1.01)])),
            "UVSB sequence phase: sub-ULP frames seek across more than Int64 cycles while bounded residency remains conservative");
        var until = Math.BitIncrement(1);
        usage = Usage(sampler, until);
        check(usage.Count == 1 && usage["b"].SequenceEqual([new(1, until)]),
            "UVSB sequence phase: an exact residency window one sample wide omits collapsed frames");
    }

    private static void RejectInvalid(Action<bool, string> check)
    {
        foreach (var (phase, duration) in new[]
        {
            ("-1", "1"), ("\"-1/2\"", "1"), ("\"1/0\"", "1"), ("86400001", "1"), ("0.5", "1"),
            ("0", "0"), ("0", "\"0/1\""), ("0", "\"1/9007199254740992\""), ("0", "\"172800001/2\""),
            ("0", "\"1/2/3\""), ("0", "0.5")
        })
            check(StoryboardDocument.Parse(Media("loop", phase, duration, "1"), "sequence.uvsb").Diagnostic is { Code: "UVSB020", ObjectId: "s" },
                $"UVSB sequence phase: invalid phase {phase} or duration {duration} diagnosed");
        check(StoryboardDocument.Parse(Media("loop", "0", "86400000", "\"1/9007199254740991\""), "sequence.uvsb")
                  .Diagnostic is { Code: "UVSB002", ObjectId: "s" },
            "UVSB sequence phase: positive exact remainder above 24 h fails total range check");
        check(StoryboardDocument.Parse(Media("loop", "0", "86399999", "\"99999999999999/100000000000000\""), "sequence.uvsb")
                  .Value is not null, "UVSB sequence phase: exact sum just below 24 h is valid");
        var document = Parse(Media("loop", "0", "\"1/2\"", "1"));
        check(StoryboardSampler.Compile(document, new Dictionary<string, StoryboardTextureSize> { ["a"] = new(1, 1), ["b"] = new(2, 1) })
                  .Diagnostic is { Code: "UVSB053", ObjectId: "s" },
            "UVSB sequence phase: mixed rational and integer frames still require matching image sizes");
    }

    private static string Media(string mode, string phase, string first, string second, int start = 1200) =>
        Header + "\n" + FormattableString.Invariant($$"""
            sprite "s" clock="media-ms" {
                active from={{start}} until=2000
                sequence mode="{{mode}}" phase-ms={{phase}} { frame "a" duration-ms={{first}}; frame "b" duration-ms={{second}} }
            }
            """);

    private static Dictionary<string, IReadOnlyList<StoryboardTextureInterval>> Usage(StoryboardSampler sampler, double until) =>
        sampler.BuildImageUsage(until).ToDictionary(use => use.Image.AssetId, use => use.Intervals);

    private static bool Agrees(StoryboardSampler sampler, Dictionary<string, IReadOnlyList<StoryboardTextureInterval>> usage, double until)
    {
        var items = new List<StoryboardDrawItem>();
        var samples = usage.Values.SelectMany(intervals => intervals.SelectMany(i => new[]
            { Math.BitDecrement(i.From), i.From, Math.BitIncrement(i.From), Math.BitDecrement(i.Until), i.Until }))
            .Where(t => t >= 0 && t < until).Order().ToArray();
        return samples.Concat(samples.Reverse()).All(t =>
        {
            sampler.Sample(t, items);
            return items.Select(item => item.Image?.AssetId).SequenceEqual(usage.Where(use => use.Value.Any(i => t >= i.From && t < i.Until))
                .Select(use => use.Key));
        });
    }
}
