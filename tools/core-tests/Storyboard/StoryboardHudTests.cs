using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static CoreTests.StoryboardTests;

namespace CoreTests;

internal static class StoryboardHudTests
{
    private static readonly StoryboardHudStyle Stock = new(1, null);
    private static readonly Dictionary<string, StoryboardTextureSize> NoTextures = new();

    internal static void Run(Action<bool, string> check)
    {
        MediaStyles(check);
        BarStyles(check);
        Overlaps(check);
        InvalidSources(check);
        VisualIsolation(check);
    }

    private static void MediaStyles(Action<bool, string> check)
    {
        var sampler = Compile(Parse("""
            storyboard 0
            hud "judgment-stats" clock="media-ms" { active from=3000 until=3500; base "tint" "#FFFFFF" }
            hud "judgment-stats" clock="media-ms" {
                active from=1000 until=2500
                base "opacity" 0.25
                track "opacity" { key at=1200 value=1 ease="quad-in"; key at=2200 value=0 }
                track "tint" { key at=1500 value="#808080"; key at=2500 value="#FFFFFF" }
            }
            hud "judgment-stats" clock="media-ms" { active from=2600 until=3000; base "opacity" 0.5 }
            hud "bleed-health" clock="media-ms" { active from=0 until=4000; base "tint" "#00FF00" }
            hud "judgment-line-left" clock="media-ms" { active from=0 until=4000; base "opacity" 0.125 }
            hud "judgment-line-center" clock="media-ms" { active from=0 until=4000; base "opacity" 0.25 }
            hud "judgment-line-right" clock="media-ms" { active from=0 until=4000; base "opacity" 0.75 }
            hud "difficulty-label" clock="media-ms" {
                active from=0 until=4000
                base "tint" "#FF0000"
                track "opacity" { key at=2000 value=0 ease="step"; key at=3000 value=0.5 }
                track "tint" { key at=2000 value="#0000FF" }
            }
            """));
        check(sampler.HasHudOverrides && sampler.SampleHud((StoryboardHudTarget)(-1), 1) == Stock,
            "UVSB HUD: compiled overrides and an invalid target fall back safely");
        const StoryboardHudTarget stats = StoryboardHudTarget.JudgmentStats;
        check(sampler.SampleHud(stats, Math.BitDecrement(1)) == Stock && sampler.SampleHud(stats, 1) == new StoryboardHudStyle(.25f, null)
            && sampler.SampleHud(stats, 1.2) == new StoryboardHudStyle(1, null),
            "UVSB HUD: start is inclusive, authored base until first key, and no tint before first tint key");
        var gray = new Vector3(.2158605f); // sRGB 128/255 converted to linear.
        var midpoint = sampler.SampleHud(stats, 1.7);
        check(midpoint.Opacity == .75f && midpoint.Tint is { } tint && Close(tint, Vector3.Lerp(gray, Vector3.One, .2f)) &&
            sampler.SampleHud(stats, 1.7005).Opacity < midpoint.Opacity &&
            sampler.SampleHud(stats, 1.5).Tint is { } firstTint && Close(firstTint, gray),
            "UVSB HUD: named easing and sub-ms sampling, interpolating decoded linear colors rather than sRGB");
        check(sampler.SampleHud(stats, 2.4).Opacity == 0 && sampler.SampleHud(stats, 2.5) == Stock &&
            sampler.SampleHud(stats, 2.55) == Stock && sampler.SampleHud(stats, 2.6) == new StoryboardHudStyle(.5f, null) &&
            sampler.SampleHud(stats, 3) == new StoryboardHudStyle(1, Vector3.One) && sampler.SampleHud(stats, 3.5) == Stock &&
            sampler.SampleHud(stats, 1.7) == midpoint && sampler.SampleHud(stats, double.NaN) == Stock &&
            sampler.SampleHud(stats, double.PositiveInfinity) == Stock && sampler.SampleHud(stats, -1) == Stock,
            "UVSB HUD: hold at last key, no carry across gaps or touching windows, backwards seek deterministic");
        const StoryboardHudTarget label = StoryboardHudTarget.DifficultyLabel;
        check(sampler.SampleHud(StoryboardHudTarget.BleedHealth, 1) == new StoryboardHudStyle(1, Vector3.UnitY) &&
            sampler.SampleHud(StoryboardHudTarget.JudgmentLineLeft, 1).Opacity == .125f &&
            sampler.SampleHud(StoryboardHudTarget.JudgmentLineCenter, 1).Opacity == .25f &&
            sampler.SampleHud(StoryboardHudTarget.JudgmentLineRight, 1).Opacity == .75f &&
            sampler.SampleHud(label, 1) == new StoryboardHudStyle(1, Vector3.UnitX) &&
            sampler.SampleHud(label, 2) == new StoryboardHudStyle(0, Vector3.UnitZ) &&
            sampler.SampleHud(label, Math.BitDecrement(3)) == new StoryboardHudStyle(0, Vector3.UnitZ) &&
            sampler.SampleHud(label, 3) == new StoryboardHudStyle(.5f, Vector3.UnitZ),
            "UVSB HUD: all six targets sample independently; default opacity and base tint before keys, exact step switch");
    }

    private static void BarStyles(Action<bool, string> check)
    {
        var document = Parse("""
            storyboard 0
            hud "judgment-line-center" clock="bar" {
                active from="0" until="3"
                track "opacity" { key at="0" value=0 ease="custom" custom-expr="t*t"; key at="2" value=1 }
                track "tint" { key at="0" value="#000000"; key at="2" value="#FFFFFF" }
            }
            """);
        check(document.UsesBarClock && StoryboardSampler.Compile(document, NoTextures).Diagnostic is
            { Code: "UVSB052", ObjectId: "judgment-line-center" }, "UVSB HUD: bar-only cues require a strict chart timeline");
        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 120), new(ExactBarTime.One, 240)], .5);
        var sampler = Compile(document, timeline: timeline);
        const StoryboardHudTarget target = StoryboardHudTarget.JudgmentLineCenter;
        check(sampler.SampleHud(target, .49) == Stock && sampler.SampleHud(target, .5) == new StoryboardHudStyle(0, Vector3.Zero) &&
            sampler.SampleHud(target, 1.5) == new StoryboardHudStyle(.0625f, new(.25f)) &&
            sampler.SampleHud(target, 2.5) == new StoryboardHudStyle(.25f, new(.5f)) &&
            sampler.SampleHud(target, 3) == new StoryboardHudStyle(.5625f, new(.75f)) &&
            sampler.SampleHud(target, 3.5) == new StoryboardHudStyle(1, Vector3.One) && sampler.SampleHud(target, 4.5) == Stock,
            "UVSB HUD: timeline offset and exact bar progress across a tempo transition before custom/linear easing");

        // Warm both interpolation and stock paths before measuring the hot loop.
        for (var i = 0; i < 2048; i++) sampler.SampleHud(target, (i & 7) * .5);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var total = 0f;
        for (var i = 0; i < 4096; i++) total += sampler.SampleHud(target, (i & 7) * .5).Opacity;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        check(total > 0 && bytes == 0, "UVSB HUD: arbitrary time sampling allocates zero managed bytes");
    }

    private static void Overlaps(Action<bool, string> check)
    {
        foreach (var (first, second) in new[]
        {
            ("""clock="media-ms" { active from=50 until=150; base "opacity" 0 }""",
                """clock="media-ms" { active from=0 until=100; base "tint" "#FFFFFF" }"""),
            ("""clock="bar" { active from="0" until="1+1/2"; base "opacity" 0 }""",
                """clock="bar" { active from="1+1/3" until="2"; base "tint" "#FFFFFF" }""")
        })
        {
            var source = $"storyboard 0\nhud \"bleed-health\" {first}\nhud \"bleed-health\" {second}";
            check(StoryboardValidation.CheckSourceText(source).Diagnostic is { Code: "UVSB080", ObjectId: "bleed-health" },
                "UVSB HUD: same-clock overlaps between separate properties fail at source check");
        }

        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 240)], 0);
        const string mixed = """
            storyboard 0
            hud "bleed-health" clock="media-ms" { active from=8000 until=9000; base "opacity" 0.5 }
            hud "bleed-health" clock="bar" { active from="7" until="@END@"; base "opacity" 0 }
            """;
        var overlap = StoryboardValidation.CheckSourceText(mixed.Replace("@END@", "8+1/2", StringComparison.Ordinal));
        check(overlap.Value is { } document && StoryboardSampler.Compile(document, NoTextures, timeline).Diagnostic is
            { Code: "UVSB080", ObjectId: "bleed-health", Line: 2 },
            "UVSB HUD: cross-clock overlap is deferred from source check to chart compilation");
        var touching = Compile(Parse(mixed.Replace("@END@", "8", StringComparison.Ordinal)), timeline: timeline);
        check(touching.SampleHud(StoryboardHudTarget.BleedHealth, Math.BitDecrement(8)).Opacity == 0 &&
            touching.SampleHud(StoryboardHudTarget.BleedHealth, 8).Opacity == .5f,
            "UVSB HUD: exactly touching windows in different clocks select the later window at the boundary");
        check(StoryboardSampler.Compile(Parse(mixed.Replace("@END@", "8+1/9007199254740991", StringComparison.Ordinal)),
            NoTextures, timeline).Diagnostic is { Code: "UVSB080" },
            "UVSB HUD: an exact mixed-clock overlap smaller than a media-second ULP is still rejected");
        var shifted = new V2BpmTimeline([new(ExactBarTime.Zero, 240)], -Math.ScaleB(1, -53));
        check(StoryboardSampler.Compile(Parse(mixed.Replace("@END@", "8", StringComparison.Ordinal)),
            NoTextures, shifted).Diagnostic is { Code: "UVSB052" },
            "UVSB HUD: distinct mixed-clock edges cannot silently collapse to a touching boundary");
    }

    private static void InvalidSources(Action<bool, string> check)
    {
        const string clock = "clock=\"media-ms\"";
        const string active = "active from=0 until=100";
        const string opacity = "base \"opacity\" 0.5";
        foreach (var (name, node) in new[]
        {
            ("unknown target", $"hud \"score\" {clock} {{ {active}; {opacity} }}"),
            ("case-sensitive target", $"hud \"Judgment-stats\" {clock} {{ {active}; {opacity} }}"),
            ("omitted clock", $"hud \"judgment-stats\" {{ {active}; {opacity} }}"),
            ("unknown root field", Hud($"{active}; {opacity}", "order=0")),
            ("duplicate named field", Hud($"{active}; {opacity}", clock)),
            ("missing active", Hud(opacity)),
            ("repeated active", Hud($"{active}; {active}; {opacity}")),
            ("zero-length active", Hud($"active from=100 until=100; {opacity}")),
            ("common media limit", Hud($"active from=0 until=86400001; {opacity}")),
            ("noncanonical bar time", """hud "judgment-stats" clock="bar" { active from="0+2/4" until="1"; base "opacity" 0 }"""),
            ("no override property", Hud(active)),
            ("duplicate base", Hud($"{active}; {opacity}; {opacity}")),
            ("duplicate track", Hud($"{active}; track \"opacity\" {{ key at=0 value=0 }}; track \"opacity\" {{ key at=0 value=1 }}")),
            ("unknown base property", Hud($"{active}; base \"position.x\" 1")),
            ("unknown track property", Hud($"{active}; track \"visible\" {{ key at=0 value=#false }}")),
            ("unknown key field", Hud($"{active}; track \"opacity\" {{ key at=0 value=1 id=0 }}")),
            ("empty track", Hud($"{active}; track \"opacity\" {{}}")),
            ("out of order keys", Hud($"{active}; track \"opacity\" {{ key at=50 value=0; key at=25 value=1 }}")),
            ("key outside active", Hud($"{active}; track \"tint\" {{ key at=101 value=\"#FFFFFF\" }}")),
            ("alpha hex tint", Hud($"{active}; base \"tint\" \"#FFFFFFFF\"")),
            ("opacity out of bounds", Hud($"{active}; base \"opacity\" 1.01")),
            ("not top-level in group", $"group \"g\" {clock} {{ {Hud($"{active}; {opacity}")} }}"),
            ("not top-level in fragment", $"fragment \"f\" {clock} duration=100 {{ {Hud($"{active}; {opacity}")} }}"),
            ("not top-level in clip", $"clip \"c\" {clock} at=0 duration=100 {{ {Hud($"{active}; {opacity}")} }}")
        })
            check(StoryboardValidation.CheckSourceText("storyboard 0\n" + node).Diagnostic is not null,
                $"UVSB HUD rejects {name}");

        static string Hud(string body, string extra = "") => $"hud \"judgment-stats\" {clock} {extra} {{ {body} }}";
    }

    private static void VisualIsolation(Action<bool, string> check)
    {
        const string scene = """
            storyboard 0
            asset "image" file="image.png"
            sprite "difficulty-label" clock="media-ms" asset="image" { active from=0 until=200 }
            """;
        const string hud = """
            hud "difficulty-label" clock="media-ms" { active from=0 until=100; base "opacity" 0 }
            """;
        var textures = new Dictionary<string, StoryboardTextureSize> { ["image"] = new(32, 32) };
        var sources = new Dictionary<string, StoryboardPngSource> { ["image"] = new("image.png", 80, new(32, 32)) };
        var plain = Compile(Parse(scene), textures);
        var withHud = Compile(Parse(scene + "\n" + hud), textures);
        var stockDraws = new List<StoryboardDrawItem>();
        var hudDraws = new List<StoryboardDrawItem>();
        plain.Sample(.05, stockDraws);
        var style = withHud.SampleHud(StoryboardHudTarget.DifficultyLabel, .05);
        withHud.Sample(.05, hudDraws);
        check(!plain.HasHudOverrides && plain.SampleHud(StoryboardHudTarget.DifficultyLabel, .05) == Stock &&
            withHud.HasHudOverrides && style.Opacity == 0 && plain.MaxDrawItems == withHud.MaxDrawItems &&
            stockDraws.SequenceEqual(hudDraws) && plain.Gradients.SequenceEqual(withHud.Gradients) &&
            StoryboardTexturePlan.Build(plain, sources, 1).Measure(plain.Gradients.Count) ==
                StoryboardTexturePlan.Build(withHud, sources, 1).Measure(withHud.Gradients.Count),
            "UVSB HUD has a separate target namespace and does not affect drawables, gradients, or the working set");
    }

    private static bool Close(Vector3 actual, Vector3 expected) => Vector3.Distance(actual, expected) < 1e-6f;
}
