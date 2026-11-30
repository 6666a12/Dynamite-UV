using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static CoreTests.StoryboardTests;

namespace CoreTests;

internal static class StoryboardEmitterTests
{
    private const string SourceName = "emitters.uvsb";
    private const string Common = "lifetime min-ms=500 max-ms=500; size min=10 max=10;";
    private const string Atlas = """
        asset "atlas" file="particles.png"
        region "crop" asset="atlas" x=4 y=7 width=9 height=16
        """;
    private static readonly IReadOnlyDictionary<string, StoryboardTextureSize> Textures =
        new Dictionary<string, StoryboardTextureSize> { ["atlas"] = new(64, 32) };

    internal static void Run(Action<bool, string> check)
    {
        MediaBirths(check);
        BarBirths(check);
        PhysicsAndLife(check);
        RandomAccess(check);
        ImagesAndLayering(check);
        CandidateBudget(check);
        Rejections(check);
    }

    private static void MediaBirths(Action<bool, string> check)
    {
        var sampler = Compile(Parse(Script(Root("p", "active from=1000 until=2000; " + Common +
            "rate per-second=4; burst at=1000 count=2; burst at=1750 count=1"))));
        check(Counts(sampler, (Math.BitDecrement(1), 0), (1, 3), (Math.BitDecrement(1.25), 3), (1.25, 4),
            (Math.BitDecrement(1.5), 4), (1.5, 2), (1.75, 3), (Math.BitDecrement(2), 3), (2, 2),
            (Math.BitDecrement(2.25), 2), (2.25, 0), (1, 3), (double.NaN, 0)),
            "UVSB emitter: rate ordinal zero and bursts start inclusively, no birth at active end, and deaths are half-open");

        var fractional = Compile(Parse(Script(Root("p", "active from=1000 until=1800; " + Common + "rate per-second=2.5"))));
        check(Counts(fractional, (1, 1), (Math.BitDecrement(1.4), 1), (1.4, 2), (1.8, 1)),
            "UVSB emitter: non-integer rate emits at from + i/rate, excluding a birth at until");
        var sparse = Compile(Parse(Script(Root("p", "active from=1000 until=2000; " + Common +
            "rate per-second=0.0000000000001"))));
        check(Counts(sparse, (1, 1), (1.5, 0), (2, 0)), "UVSB emitter: even a very low positive rate has a birth at from");

        var ordered = Compile(Parse(Script(Root("p", """
            active from=1000 until=2000
            burst at=1250 count=1
            rate per-second=2
            lifetime min-ms=1000 max-ms=1000; size min=10 max=10
            velocity angle=0 spread=0 speed-min=100 speed-max=100
            """))));
        var items = new List<StoryboardDrawItem>();
        ordered.Sample(1.75, items);
        check(items.Select(p => Center(p).X).SequenceEqual([75f, 25f, 50f]),
            "UVSB emitter: rate ordinals draw before burst ordinals within the same root");

        foreach (var (life, end) in new[] { (1, .001), (60_000, 60d) })
        {
            var endpoint = Compile(Parse(Script(Root("p", FormattableString.Invariant(
                $"active from=0 until=1; lifetime min-ms={life} max-ms={life}; size min=10 max=10; burst at=0 count=1")))));
            check(Counts(endpoint, (0, 1), (Math.BitDecrement(end), 1), (end, 0)),
                $"UVSB emitter: {life} ms is a valid lifetime and its death boundary is exclusive");
        }
    }

    private static void BarBirths(Action<bool, string> check)
    {
        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 120), new(new(2, 0, 1), 240)], -.5);
        var doc = Parse(Script(Root("bar-p", """
            active from="1" until="3"
            lifetime min-ms=500 max-ms=500; size min=10 max=10
            rate per-second=2
            burst at="2+1/4" count=1; burst at="2+3/4" count=1
            """, "bar")));
        check(doc.UsesBarClock && StoryboardSampler.Compile(doc, Textures).Diagnostic is { Code: "UVSB052", ObjectId: "bar-p" },
            "UVSB emitter: bar clock requires a strict BPM timeline");
        var sampler = Compile(doc, timeline: timeline);
        check(Counts(sampler, (Math.BitDecrement(1.5), 0), (1.5, 1), (2.5, 1), (3.5, 1),
            (Math.BitDecrement(3.75), 1), (3.75, 2), (4.25, 2), (4.5, 1), (4.75, 0)),
            "UVSB emitter: bar births honor BPM changes and offset, but rate and lifetime run in media seconds");
    }

    private static void PhysicsAndLife(Action<bool, string> check)
    {
        // 128 sRGB converts to about 0.21586 linear; interpolation must not take place on byte channels.
        const float gray = .2158605f;
        var first = new Vector3(gray, 0, 0);
        var last = new Vector3(0, 1, gray);
        var items = new List<StoryboardDrawItem>();
        foreach (var drag in new[] { 0d, 1e-9, 1e-5, 2d })
        {
            var sampler = Compile(Parse(Script(Root("p", FormattableString.Invariant($$"""
                active from=0 until=500
                burst at=0 count=1
                origin x=100 y=200
                area shape="point"
                velocity angle=0 spread=0 speed-min=80 speed-max=80
                lifetime min-ms=2000 max-ms=2000
                size min=10 max=10
                physics gravity-x=3 gravity-y=20 wind-x=9 wind-y=-4 drag={{drag:0.#########}}
                life at=0.25 size=0.5 color="#800000" opacity=0.2
                life at=0.75 size=2 color="#00FF80" opacity=0.8
                """)))));
            foreach (var (age, diameter, color, opacity) in new[]
            {
                (0d, 5f, first, .2f), (.5, 5f, first, .2f), (1, 12.5f, (first + last) / 2, .5f),
                (1.5, 20f, last, .8f), (1.75, 20f, last, .8f)
            })
            {
                // At the two tiny drag values, the omitted O(drag²) terms are below float precision.
                var travel = drag == 2 ? (1 - Math.Exp(-drag * age)) / drag : age - drag * age * age / 2;
                var acceleration = drag == 2 ? (age - travel) / drag : age * age / 2 - drag * age * age * age / 6;
                var center = new Vector2((float)(100 + 80 * travel + 12 * acceleration), (float)(200 + 16 * acceleration));
                sampler.Sample(age, items);
                check(items is [var p] && p is { Id: "p", Kind: StoryboardDrawKind.SoftParticle, Image: null,
                        Blend: StoryboardBlend.Normal, ClipCount: 0, Instance: null } &&
                      Near(p.Width, diameter) && Near(p.Height, diameter) &&
                      Near(Vector2.Transform(Vector2.Zero, p.Transform), center - new Vector2(diameter / 2)) &&
                      Near(Vector2.Transform(new(p.Width, p.Height), p.Transform), center + new Vector2(diameter / 2)),
                    $"UVSB emitter: gravity plus wind and closed-form drag {drag} at {age}s give a centered square");
                check(items is [var visual] && Near(visual.Opacity, opacity) && Vector3.Distance(visual.Tint, color) < .0001f,
                    $"UVSB emitter: life keys hold ends and interpolate size, linear RGB and opacity at {age}s");
            }
        }

        var offstage = Compile(Parse(Script(Root("p", "active from=0 until=1; burst at=0 count=1; " + Common +
            "origin x=-2100 y=1300; velocity angle=0 spread=0 speed-min=40 speed-max=40"))));
        offstage.Sample(.25, items);
        check(items is [var outside] && Near(Center(outside), new(-2090, 1300)) && outside.Tint == Vector3.One && outside.Opacity == 1,
            "UVSB emitter: no canvas clamping and default life style remains white and opaque");
        var invisible = Compile(Parse(Script(
            Root("size-zero", "active from=0 until=1; burst at=0 count=1; " + Common + "life at=0 size=0 color=\"#FFFFFF\" opacity=1"),
            Root("opacity-zero", "active from=0 until=1; burst at=0 count=1; " + Common + "life at=0 size=1 color=\"#FFFFFF\" opacity=0"))));
        check(Counts(invisible, (0, 0), (.25, 0)), "UVSB emitter: zero life size or opacity produces no draw item");
    }

    private static void RandomAccess(Action<bool, string> check)
    {
        const string parameters = """
            active from=1000 until=4000
            burst at=1000 count=12; burst at=3000 count=12
            origin x=105 y=205
            area shape="rect" width=12 height=8
            velocity angle=90 spread=20 speed-min=20 speed-max=40
            lifetime min-ms=500 max-ms=1500
            size min=3 max=7
            """;
        var a = Root("a", parameters, properties: "seed=53");
        var b = Root("b", parameters, properties: "seed=53");
        var sampler = Compile(Parse(Script(b, a)));
        var reordered = Compile(Parse(Script(a, b)));
        var aOnly = Compile(Parse(Script(a)));
        var changedSeed = Compile(Parse(Script(Root("a", parameters, properties: "seed=54"))));
        var items = new List<StoryboardDrawItem>();
        StoryboardDrawItem[] At(StoryboardSampler source, double t, string id)
        {
            source.Sample(t, items);
            return items.Where(p => p.Id == id).ToArray();
        }
        var birth = At(sampler, 1, "a");
        check(birth.Length == 12 && birth.All(p => p.Width is >= 3 and <= 7 && p.Width == p.Height &&
                  Center(p) is { X: >= 99 and <= 111, Y: >= 201 and <= 209 }) &&
              birth.Select(Center).Distinct().Count() > 1 && birth.Select(p => p.Width).Distinct().Count() > 1,
            "UVSB emitter: seeded positions and sizes vary within the centered rectangle and diameter ranges");
        var later = At(sampler, 1.25, "a");
        check(later.Length == birth.Length && birth.Zip(later, (p, q) => (Center(q) - Center(p)) / .25f).All(v =>
                v.Length() is >= 19.999f and <= 40.001f && MathF.Abs(MathF.Atan2(v.X, v.Y)) <= 20 * MathF.PI / 180 + .0001f),
            "UVSB emitter: each birth keeps its sampled speed and angle in the authored ranges");
        check(At(sampler, Math.BitDecrement(1.5), "a").Length == 12 && At(sampler, 2.5, "a").Length == 0 &&
              !birth.Select(Center).SequenceEqual(At(sampler, 3, "a").Select(Center)) &&
              !birth.Select(Center).SequenceEqual(At(sampler, 1, "b").Select(Center)) &&
              !birth.SequenceEqual(At(changedSeed, 1, "a")),
            "UVSB emitter: lifetime bounds hold and distinct births, emitter IDs and explicit seeds use different random streams");
        check(new[] { 3.25, 1.25, 2, 1, 4.25, 1.25 }.All(t =>
                At(sampler, t, "a").SequenceEqual(At(aOnly, t, "a")) &&
                At(sampler, t, "a").SequenceEqual(At(reordered, t, "a"))) &&
              birth.SequenceEqual(At(sampler, 1, "a")) && later.SequenceEqual(At(sampler, 1.25, "a")),
            "UVSB emitter: complete draw records match direct and shuffled seeks, independent of unrelated emitters and declaration order");
    }

    private static void ImagesAndLayering(Action<bool, string> check)
    {
        var sampler = Compile(Parse(Script(Atlas, """
            sprite "static" clock="media-ms" order=8 asset="crop" { active from=0 until=5000 }
            shape "mid" clock="media-ms" kind="rect" width=1 height=1 { active from=0 until=5000 }
            """,
            Root("z", "active from=1000 until=2000; burst at=1500 count=1; " + Common +
                "origin x=30 y=40; area shape=\"circle\" radius=5"),
            Root("a", "active from=1000 until=2000; burst at=1500 count=2; " + Common + "origin x=30 y=40",
                properties: "asset=\"crop\" blend=\"add\""),
            Root("whole", "active from=1000 until=2000; burst at=1500 count=1; " + Common,
                properties: "order=-2 asset=\"atlas\""))), Textures);
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(1.5, items);
        var crop = new StoryboardImage("atlas", new(4, 7, 9, 16));
        check(items.Select(p => p.Id).SequenceEqual(["whole", "a", "a", "mid", "z", "static"]),
            "UVSB emitter: draw order remains layer then ordinal root ID, keeping each emitter's particles together");
        check(items is [var whole, var a1, var a2, _, var z, var still] &&
              whole is { Kind: StoryboardDrawKind.Sprite, Width: 10, Height: 10 } && whole.Image == new StoryboardImage("atlas", null) &&
              new[] { a1, a2 }.All(p => p is { Kind: StoryboardDrawKind.Sprite, Blend: StoryboardBlend.Add, Width: 10, Height: 10 } &&
                  p.Image == crop && Center(p) == new Vector2(30, 40)) &&
              z.Kind == StoryboardDrawKind.SoftParticle && z.Image is null && Vector2.Distance(Center(z), new(30, 40)) <= 5.0001f &&
              still.Image == crop && still.Width == 9 && still.Height == 16,
            "UVSB emitter: cropped and whole particles draw as squares without changing the existing image or static crop size");

        var residency = Compile(Parse(Script(Atlas,
            Root("burst", "active from=1000 until=2000; lifetime min-ms=500 max-ms=1000; size min=10 max=10; " +
                "burst at=1500 count=1; burst at=1750 count=1", properties: "asset=\"crop\""),
            Root("continuous", "active from=1000 until=2000; lifetime min-ms=250 max-ms=250; size min=10 max=10; " +
                "rate per-second=2; burst at=1875 count=1", properties: "asset=\"atlas\""),
            Root("soft", "active from=0 until=1000; burst at=0 count=1; " + Common))), Textures);
        var imageUsage = residency.BuildImageUsage(4).ToDictionary(use => use.Image, use => use.Intervals);
        var textureUsage = residency.BuildTextureUsage(2.25);
        check(imageUsage.Count == 2 && imageUsage.TryGetValue(crop, out var cropSpans) && cropSpans.SequenceEqual([new(1.5, 2.75)]) &&
              imageUsage.TryGetValue(new("atlas", null), out var wholeSpans) && wholeSpans.SequenceEqual([new(1, 1.75), new(1.875, 2.125)]) &&
              textureUsage is [var png] && png.Path == "particles.png" && png.Intervals.SequenceEqual([new(1, 2.25)]),
            "UVSB emitter: prefetch covers last possible deaths, merges crops on the same PNG, and trims at media end");
        residency.Sample(2.0625, items);
        check(items.Any(p => p.Id == "continuous" && p.Image == new StoryboardImage("atlas", null)),
            "UVSB emitter: a textured burst is still drawable inside its prefetch tail after active end");
    }

    private static void CandidateBudget(Action<bool, string> check)
    {
        const string dense = "active from=0 until=1000; lifetime min-ms=2000 max-ms=2000; size min=2 max=2; " +
            "rate per-second=4096; burst at=0 count=4096;";
        var limit = Compile(Parse(Script(Root("p", dense))));
        check(limit.MaxDrawItems >= 8192 && Counts(limit, (1, 8192)),
            "UVSB emitter: exactly 8192 simultaneous candidates compile and are not truncated at draw time");
        var overflowScript = Script(Root("p", dense + "burst at=500 count=1"));
        var overflow = Diagnostic(overflowScript);
        check(StoryboardValidation.CheckSourceText(overflowScript, SourceName).Diagnostic is { Code: "UVSB002" },
            "UVSB emitter: standalone source preflight rejects excessive media-clock particle work");
        check(overflow is { Code: "UVSB002", ObjectId: "p", SourceName: SourceName, Line: > 0, Column: > 0 },
            "UVSB emitter: the 8193rd simultaneous candidate reports a bounded, source-located error");
        check(Diagnostic(Script(Root("p", dense), Root("q", "active from=0 until=1000; " + Common +
                  "burst at=750 count=1"))) is { Code: "UVSB002" },
            "UVSB emitter: the simultaneous candidate limit applies across emitters");

        const string burst = "active from=0 until=2000; lifetime min-ms=1000 max-ms=1000; size min=2 max=2; ";
        var disjoint = Compile(Parse(Script(Root("p", burst + "burst at=0 count=4096; burst at=1000 count=1"),
            Root("q", burst + "burst at=0 count=4096"))));
        check(Counts(disjoint, (0, 8192), (Math.BitDecrement(1), 8192), (1, 1), (2, 0)),
            "UVSB emitter: deaths at the next burst boundary do not count toward simultaneous candidates");
        var longRate = Compile(Parse(Script(Root("p", "active from=2000 until=102000; lifetime min-ms=1 max-ms=1; " +
            "size min=2 max=2; rate per-second=200"))));
        check(longRate.MaxDrawItems <= 8192 && Counts(longRate, (101.9955, 1), (101.997, 0), (102, 0), (2, 1)),
            "UVSB emitter: over 8192 song-wide births are valid when their lifetimes do not overlap");
    }

    private static void Rejections(Action<bool, string> check)
    {
        const string active = "active from=0 until=1000; ";
        foreach (var (name, body) in new[]
        {
            ("missing active", Common + "burst at=0 count=1"),
            ("missing lifetime", active + "size min=1 max=1; burst at=0 count=1"),
            ("missing size", active + "lifetime min-ms=1 max-ms=1; burst at=0 count=1"),
            ("no births", active + Common),
            ("zero rate", active + Common + "rate per-second=0; burst at=0 count=1"),
            ("duplicate rate", active + Common + "rate per-second=1; rate per-second=2"),
            ("burst at until", active + Common + "burst at=1000 count=1"),
            ("burst before from", "active from=1 until=1000; " + Common + "burst at=0 count=1"),
            ("equal burst times", active + Common + "burst at=100 count=1; burst at=100 count=1"),
            ("descending burst times", active + Common + "burst at=100 count=1; burst at=0 count=1"),
            ("zero lifetime", active + "lifetime min-ms=0 max-ms=1; size min=1 max=1; burst at=0 count=1"),
            ("lifetime over 60 s", active + "lifetime min-ms=1 max-ms=60001; size min=1 max=1; burst at=0 count=1"),
            ("backwards lifetime range", active + "lifetime min-ms=2 max-ms=1; size min=1 max=1; burst at=0 count=1"),
            ("negative drag", active + Common + "burst at=0 count=1; physics drag=-1"),
            ("inverted speed range", active + Common + "burst at=0 count=1; velocity angle=0 spread=0 speed-min=2 speed-max=1"),
            ("nonpositive radius", active + Common + "burst at=0 count=1; area shape=\"circle\" radius=0"),
            ("life key above one", active + Common + "burst at=0 count=1; life at=1.01 size=1 color=\"#FFFFFF\" opacity=1"),
            ("life key opacity above one", active + Common + "burst at=0 count=1; life at=0 size=1 color=\"#FFFFFF\" opacity=1.01"),
            ("duplicate life key", active + Common + "burst at=0 count=1; " +
                "life at=0 size=1 color=\"#FFFFFF\" opacity=1; life at=0 size=1 color=\"#FFFFFF\" opacity=1"),
            ("ordinary track", active + Common + "burst at=0 count=1; track \"opacity\" { key at=0 value=1 }")
        })
            check(Diagnostic(Script(Root("p", body))) is { Code: "UVSB020", ObjectId: "p", SourceName: SourceName },
                $"UVSB emitter: reject {name}");

        var valid = active + Common + "burst at=0 count=1";
        foreach (var container in new[]
        {
            "group \"g\" clock=\"media-ms\"", "clip \"c\" clock=\"media-ms\" at=0 duration=1000",
            "fragment \"f\" clock=\"media-ms\" duration=1000"
        })
            check(Diagnostic(Script($"{container} {{ {Root("p", valid)} }}")) is not null,
                $"UVSB emitter: cannot use an emitter in {container}");
        check(Diagnostic(Script(Root("p", valid, "seconds"))) is { Code: "UVSB020", ObjectId: "p" } &&
              Diagnostic(Script($"emitter \"p\" {{ {valid} }}")) is { Code: "UVSB020", ObjectId: "p" },
            "UVSB emitter: root clock is explicit and limited to media-ms or bar");
        check(Diagnostic(Script(Root("p", valid, properties: "asset=\"missing\""))) is { Code: "UVSB030", ObjectId: "p" },
            "UVSB emitter: texture must reference an existing PNG or region");
        check(Diagnostic(Script(Root("p", valid), "shape \"p\" clock=\"media-ms\" kind=\"rect\" width=1 height=1 { active from=0 until=1 }"))
                  is { Code: "UVSB020", ObjectId: "p" }, "UVSB emitter: ID shares the root object namespace");
    }

    private static string Root(string id, string body, string clock = "media-ms", string properties = "") =>
        $"emitter \"{id}\" clock=\"{clock}\" {properties} {{ {body} }}";

    private static string Script(params string[] roots) => "storyboard 0\n" + string.Join('\n', roots);

    private static StoryboardDiagnostic? Diagnostic(string script)
    {
        var parsed = StoryboardDocument.Parse(script, SourceName);
        return parsed.Value is { } document ? StoryboardSampler.Compile(document, Textures).Diagnostic : parsed.Diagnostic;
    }

    private static bool Counts(StoryboardSampler sampler, params (double Time, int Count)[] samples)
    {
        var items = new List<StoryboardDrawItem>();
        return samples.All(sample =>
        {
            sampler.Sample(sample.Time, items);
            return items.Count == sample.Count;
        });
    }

    private static Vector2 Center(StoryboardDrawItem item) =>
        Vector2.Transform(new(item.Width / 2, item.Height / 2), item.Transform);
    private static bool Near(float actual, float expected) => MathF.Abs(actual - expected) < .0001f;
    private static bool Near(Vector2 actual, Vector2 expected) => Vector2.Distance(actual, expected) < .0001f;
}
