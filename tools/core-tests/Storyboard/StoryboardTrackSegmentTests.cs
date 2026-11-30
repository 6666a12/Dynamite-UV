using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static CoreTests.StoryboardTests;

namespace CoreTests;

internal static class StoryboardTrackSegmentTests
{
    internal static void Run(Action<bool, string> check)
    {
        Media(check);
        Bars(check);
        MixedBlendAndSequence(check);
        RejectInvalid(check);
    }

    private static void Media(Action<bool, string> check)
    {
        var sampler = Compile(Parse("""
            storyboard 0
            shape "band" kind="rect" width=1 height=1 clock="media-ms" {
                active from=0 until=6000
                base "pivot" 0 0
                base "position.x" -17
                track "position.x" {
                    segment from=500 until=2000 start-value=900 end-value=-300 ease="quad-in"
                    segment from=2000 until=4000 start-value=900 end-value=-300 progress-from=0.25 progress-until=0.75 ease="quad-in"
                    segment from=5000 until=5500 start-value=100 end-value=200 ease="step"
                }
            }
            """));
        var items = new List<StoryboardDrawItem>();
        var samples = new (double Time, float X)[]
        {
            (0, -17), (.499, -17), (.5, 900), (1.25, 600), (Math.BitDecrement(2), -300),
            (2, 825), (3, 600), (Math.BitDecrement(4), 225), (4, 225), (4.999, 225),
            (5, 100), (5.499, 100), (5.5, 200), (5.999, 200)
        };
        check(samples.Concat(samples.Reverse()).All(sample =>
        {
            sampler.Sample(sample.Time, items);
            return Math.Abs(items.Single().Transform.M31 - sample.X) < .02;
        }), "UVSB segments: same-time hard cut preserves the previous curve; clipped easing, gaps, step and reverse seek");
    }

    private static void Bars(Action<bool, string> check)
    {
        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 120), new(new(1, 0, 1), 240)], 0);
        var sampler = Compile(Parse("""
            storyboard 0
            shape "bar" kind="rect" width=1 height=1 clock="bar" {
                active from="0" until="3"
                base "pivot" 0 0
                track "position.x" {
                    segment from="0" until="2" start-value=0 end-value=160 progress-from=0.25 progress-until=0.75 ease="quad-in"
                    segment from="2" until="3" start-value=7 end-value=7
                }
            }
            """), timeline: timeline);
        var items = new List<StoryboardDrawItem>();
        float X(double t) { sampler.Sample(t, items); return items.Single().Transform.M31; }
        check(Math.Abs(X(2) - 40) < .001 && Math.Abs(X(Math.BitDecrement(3)) - 90) < .001 && X(3) == 7 && X(0) == 10,
            "UVSB segments: clipped progress follows bars through a BPM change, then hard cuts at the resolved boundary");
    }

    private static void MixedBlendAndSequence(Action<bool, string> check)
    {
        var sampler = Compile(Parse("""
            storyboard 0
            asset "first" file="a.png"; asset "second" file="b.png"
            sprite "flare" clock="media-ms" order=0 {
                active from=0 until=500
                base "blend" "normal"
                sequence mode="loop" phase-ms=25 { frame "first" duration-ms=100; frame "second" duration-ms=100 }
                track "blend" { key at=130 value="add"; key at=180 value="normal" }
            }
            shape "top" kind="rect" width=2 height=2 clock="media-ms" order=1 {
                active from=0 until=500
                base "blend" "add"
                track "blend" { segment from=100 until=200 start-value="normal" end-value="add" }
            }
            """), new Dictionary<string, StoryboardTextureSize> { ["first"] = new(1, 1), ["second"] = new(1, 1) });
        var items = new List<StoryboardDrawItem>();
        var samples = new (double T, StoryboardBlend Flare, StoryboardBlend Top, string Frame)[]
        {
            (.01, StoryboardBlend.Normal, StoryboardBlend.Add, "first"),
            (.1, StoryboardBlend.Normal, StoryboardBlend.Normal, "second"),
            (.13, StoryboardBlend.Add, StoryboardBlend.Normal, "second"),
            (.18, StoryboardBlend.Normal, StoryboardBlend.Normal, "first"),
            (.2, StoryboardBlend.Normal, StoryboardBlend.Add, "first")
        };
        check(samples.Concat(samples.Reverse()).All(s =>
        {
            sampler.Sample(s.T, items);
            return items is [var flare, var top] && flare.Id == "flare" && top.Id == "top" &&
                flare.Blend == s.Flare && top.Blend == s.Top && flare.Image?.AssetId == s.Frame;
        }), "UVSB blend: normal/add steps preserve sequence phase, order and reverse seek");
    }

    private static void RejectInvalid(Action<bool, string> check)
    {
        var examples = new (string Property, string Nodes, string Code)[]
        {
            ("position.x", "segment from=10 until=20 start-value=1 end-value=2; segment from=19 until=30 start-value=9 end-value=0", "UVSB041"),
            ("position.x", "segment from=10 until=10 start-value=1 end-value=2", "UVSB041"),
            ("position.x", "segment from=0 until=120 start-value=1 end-value=2", "UVSB041"),
            ("position.x", "segment from=0 until=100 start-value=1 end-value=2 progress-from=0.8 progress-until=0.7", "UVSB042"),
            ("position.x", "segment from=0 until=100 start-value=1 end-value=2; key at=15 value=5", "UVSB041"),
            ("blend", "key at=0 value=\"normal\" ease=\"linear\"; key at=15 value=\"add\"", "UVSB042"),
            ("blend", "segment from=0 until=100 start-value=\"add\" end-value=\"normal\" ease=\"quad-in\"", "UVSB042"),
        };
        foreach (var (property, nodes, code) in examples)
        {
            var script = $$"""
                storyboard 0
                shape "bad" kind="rect" width=1 height=1 clock="media-ms" {
                    active from=0 until=100
                    track "{{property}}" { {{nodes}} }
                }
                """;
            check(StoryboardDocument.Parse(script, "segments.uvsb").Diagnostic is { ObjectId: "bad" } d && d.Code == code,
                $"UVSB segments: {code} rejects {nodes}");
        }
        check(StoryboardDocument.Parse("""
            storyboard 0
            group "root" clock="media-ms" { track "blend" { key at=0 value="add" } }
            """, "group.uvsb").Diagnostic is { ObjectId: "root" }, "UVSB blend: group-wide blending is still rejected");
    }
}
