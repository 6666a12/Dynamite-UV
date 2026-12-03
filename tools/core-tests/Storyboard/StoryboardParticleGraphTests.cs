using System.Numerics;
using DynamiteUniverse.Shared.Storyboard;

namespace CoreTests;

internal static class StoryboardParticleGraphTests
{
    public static void Run(Action<bool, string> check)
    {
        Chains(check);
        MillisecondEdges(check);
        FieldsAndLook(check);
        Rejections(check);
    }

    private static void Chains(Action<bool, string> check)
    {
        const string authored = """
            storyboard 0
            asset "debris" file="debris.png"
            region "chip" asset="debris" x=1 y=1 width=2 height=2
            region "unused-chip" asset="debris" x=4 y=1 width=1 height=1
            emitter "launch" clock="media-ms" look="spark" order=10 {
                active from=0 until=1
                origin x=100 y=200
                velocity angle=0 spread=0 speed-min=200 speed-max=200
                lifetime min-ms=1000 max-ms=1000
                size min=8 max=8
                life at=0 size=1 color="#FFFFFF" opacity=0
                burst at=0 count=1
                on-death use="echo" count=1 inherit-velocity=0.5
                on-death use="sparks" count=2 delay-ms=125 inherit-velocity=0.25
            }
            particle-template "echo" look="ring" {
                origin x=5 y=0
                lifetime min-ms=250 max-ms=250
                size min=10 max=10
                on-death use="speck" count=1 inherit-velocity=1
            }
            particle-template "sparks" asset="chip" {
                lifetime min-ms=500 max-ms=500
                size min=7 max=7
                glow width=4 strength=0.5 color="#FF00FF"
            }
            particle-template "speck" look="dot" {
                lifetime min-ms=250 max-ms=250
                size min=6 max=6
            }
            particle-template "unused" asset="unused-chip" { lifetime min-ms=5 max-ms=5; size min=5 max=5; }
            shape "below" kind="rect" width=1 height=1 clock="media-ms" order=5 { active from=0 until=2500; }
            shape "above" kind="rect" width=1 height=1 clock="media-ms" order=15 { active from=0 until=2500; }
            """;
        var sampler = Compile(authored, new Dictionary<string, StoryboardTextureSize> { ["debris"] = new(8, 8) });
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(Math.BitDecrement(1), items);
        check(items.Select(item => item.Id).SequenceEqual(["below", "above"]), "UVSB particle chain: a transparent ancestor still lives until its actual death, with no premature branch");
        sampler.Sample(1, items);
        check(items.Select(item => item.Id).SequenceEqual(["below", "launch", "above"]) && items[1].ParticleShape == StoryboardParticleShape.Ring && Center(items[1]) == new Vector2(305, 200),
            "UVSB particle chain: child appears at the half-open death edge using parent final position plus template offset");
        sampler.Sample(1.125, items);
        check(items.Count == 5 && items[1].ParticleShape == StoryboardParticleShape.Ring && Center(items[1]) == new Vector2(317.5f, 200) &&
              items[2].Image == new StoryboardImage("debris", new StoryboardCrop(1, 1, 2, 2)) &&
              Center(items[2]) == new Vector2(300, 200) && items[2].ParticleGlow is { Width: 4, Strength: .5f },
            "UVSB particle chain: independent delay, inherited velocity, template glow, and root-layer order");
        sampler.Sample(1.25, items);
        var saved = items.ToArray();
        check(items[1].ParticleShape == StoryboardParticleShape.Dot && Center(items[1]) == new Vector2(330, 200) && Center(items[2]) == new Vector2(306.25f, 200),
            "UVSB particle chain: grandchildren perform a second exact death handoff");
        sampler.Sample(2, items);
        sampler.Sample(.1, items);
        sampler.Sample(1.25, items);
        check(items.SequenceEqual(saved), "UVSB particle chain: backward seeks preserve complete draw records");
        var particleOnly = Compile(authored[..authored.IndexOf("shape \"below\"", StringComparison.Ordinal)],
            new Dictionary<string, StoryboardTextureSize> { ["debris"] = new(8, 8) });
        check(particleOnly.PlaybackEndSeconds(1) == 1.625,
            "UVSB outro includes bounded delayed particle descendants, not just the initial birth window");
        var usage = sampler.BuildImageUsage(3);
        check(usage is [var only] && only.Image.Crop == new StoryboardCrop(1, 1, 2, 2) && only.Intervals.SequenceEqual([new(1.125, 1.625)]),
            "UVSB particle chain: only the reachable child crop is prepared in its delayed lifetime window");
    }

    private static void MillisecondEdges(Action<bool, string> check)
    {
        // All expected edges are sums of authored integer milliseconds, not sums of rounded seconds.
        foreach (var (from, delay, schedule) in new[] { (0, 8, "burst at=0 count=1"), (1, 7, "burst at=1 count=1"), (1, 7, "rate per-second=5") })
        {
            var script = $$"""
                storyboard 0
                asset "image" file="child.png"
                emitter "p" clock="media-ms" {
                    active from={{from}} until={{from + 1}}; {{schedule}}
                    lifetime min-ms=1 max-ms=1; size min=1 max=1
                    on-death use="child" count=1 delay-ms={{delay}}
                }
                particle-template "child" asset="image" { lifetime min-ms=18 max-ms=18; size min=1 max=1 }
                """;
            var sampler = Compile(script, new Dictionary<string, StoryboardTextureSize> { ["image"] = new(1, 1) });
            var items = new List<StoryboardDrawItem>();
            bool Draws(double at) { sampler.Sample(at, items); return items.Any(i => i.Image.HasValue); }
            check(!Draws(Math.BitDecrement(.009)) && Draws(.009) && Draws(Math.BitDecrement(.027)) && !Draws(.027) && Draws(.009),
                "UVSB particles: child texture honors exact 9–27ms interval on forward and reverse seeks: " + schedule);
            check(sampler.BuildImageUsage(1) is [var image] && image.Intervals.SequenceEqual([new(.009, .027)]) && sampler.PlaybackEndSeconds(.005) == .027,
                "UVSB particles: residency and outro share authored 9–27ms edges: " + schedule);
        }
        // At 240 BPM this Bar fraction is exactly 1/1000 second, unlike a binary64 audio offset.
        var bar = StoryboardTests.Parse("""
            storyboard 0
            asset "image" file="child.png"
            emitter "p" clock="bar" {
                active from="0+1/1000" until="0+1/500"; burst at="0+1/1000" count=1
                lifetime min-ms=1 max-ms=1; size min=1 max=1; on-death use="child" count=1 delay-ms=7
            }
            particle-template "child" asset="image" { lifetime min-ms=18 max-ms=18; size min=1 max=1 }
            """);
        var bound = StoryboardTests.Compile(bar, new Dictionary<string, StoryboardTextureSize> { ["image"] = new(1, 1) },
            new([new(DynamiteUniverse.Shared.Chart.V2.ExactBarTime.Zero, 240)], 0));
        var atStart = new List<StoryboardDrawItem>();
        bound.Sample(.009, atStart);
        check(atStart is [{ Image: not null }] && bound.BuildImageUsage(1).Single().Intervals.SequenceEqual([new(.009, .027)]) &&
            bound.PlaybackEndSeconds(.005) == .027, "UVSB particles: add integral lifetime offsets to the exact Bar birth before rounding");
    }

    private static void FieldsAndLook(Action<bool, string> check)
    {
        const string source = """
            storyboard 0
            emitter "field" look="shard" blend="add" clock="media-ms" {
                active from=0 until=1
                origin x=100 y=200
                lifetime min-ms=2000 max-ms=2000
                size min=10 max=10
                burst at=0 count=1
                field "local" x=100 y=200 radius=300 ax="20" ay="0"
                field "second" x=0 y=0 strength=0.5 from-ms=0 until-ms=500 ax="120" ay="0"
                field "out-of-range" x=0 y=0 radius=5 ax="30000" ay="30000"
                spin angle-min=15 angle-max=15 speed-min=90 speed-max=90
                stretch factor=0.1 max=3
                glow width=6 strength=0.75
            }
            """;
        var sampler = Compile(source);
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(.5, items);
        var p = items.Single();
        check(Vector2.Distance(Center(p), new(110, 200)) < 1e-4f && Math.Abs(p.Transform.GetDeterminant() - 3) < 1e-5f &&
              p is { ParticleShape: StoryboardParticleShape.Shard, ParticleGlow: { Width: 6, Strength: .75f, Color: null }, Blend: StoryboardBlend.Add },
            "UVSB particle fields: strength and radius combine two fields; full shape, stretched spin and tint-following glow are sampled");
        sampler.Sample(1, items);
        var later = items.Single();
        check(Vector2.Distance(Center(later), new(132.5f, 200)) < .03f && MathF.Abs(later.Transform.M12 - MathF.Sin(105 * MathF.PI / 180)) < .0001f,
            "UVSB particle fields: independent media window, finite acceleration and angular velocity");
        foreach (var t in new[] { 1.99, .43, 0, 1.02, 1 }) sampler.Sample(t, items);
        check(items.Single() == later, "UVSB particle fields: result does not depend on host frame cadence or seek order");
    }

    private static void Rejections(Action<bool, string> check)
    {
        const string body = "lifetime min-ms=1000 max-ms=1000; size min=2 max=2;";
        static string Template(string name, string body) => $"particle-template \"{name}\" {{ {body} }}\n";
        static string Emitter(string body) => $"emitter \"root\" clock=\"media-ms\" {{ active from=0 until=1; burst at=0 count=1; {body} }}\n";
        void Reject(string label, string script, string code) => check(
            StoryboardValidation.CheckSourceText("storyboard 0\n" + script, "graph.uvsb").Diagnostic is { Line: > 0, Column: > 0 } d && d.Code == code,
            "UVSB particle graph preflight: " + label);
        Reject("forward unknown template", Emitter(body + "on-death use=\"absent\" count=1;"), "UVSB090");
        Reject("cycle in unplaced templates", Template("a", body + "on-death use=\"b\" count=1;") + Template("b", body + "on-death use=\"a\" count=1;"), "UVSB090");
        Reject("acyclic expansion exceeds available work", Template("a", body + "on-death use=\"b\" count=4096;") + Template("b", body) + Emitter(body + "on-death use=\"a\" count=2;"), "UVSB002");
        Reject("template cannot schedule active births", Template("a", body + "active from=0 until=1;"), "UVSB020");
        Reject("unplaced template asset references must validate", "particle-template \"t\" asset=\"bad\" { " + body + " }", "UVSB030");
        Reject("field invalid expression rejects at author time", Emitter(body + "field \"f\" x=0 y=0 ax=\"System.Run(1)\" ay=\"0\";"), "UVSB090");
        Reject("field integration cost is separate from draw count", "emitter \"root\" clock=\"media-ms\" { active from=0 until=1; burst at=0 count=4096; lifetime min-ms=60000 max-ms=60000; size min=2 max=2; field \"f\" x=0 y=0 ax=\"sin(x)\" ay=\"cos(y)\"; }", "UVSB002");
        Reject("asset and procedural shape conflict", "particle-template \"t\" asset=\"bad\" look=\"ring\" { " + body + " }", "UVSB090");
    }

    private static StoryboardSampler Compile(string source, IReadOnlyDictionary<string, StoryboardTextureSize>? sizes = null)
    {
        var doc = StoryboardValidation.CheckSourceText(source, "graph.uvsb");
        if (doc.Value is not { } value) throw new InvalidOperationException(doc.Diagnostic?.ToString());
        var sampler = StoryboardSampler.Compile(value, sizes ?? new Dictionary<string, StoryboardTextureSize>());
        return sampler.Value ?? throw new InvalidOperationException(sampler.Diagnostic?.ToString());
    }

    private static Vector2 Center(StoryboardDrawItem item) => Vector2.Transform(new(item.Width * .5f, item.Height * .5f), item.Transform);
}
