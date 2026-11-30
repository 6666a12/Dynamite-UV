using System.Reflection;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static CoreTests.StoryboardTests;

namespace CoreTests;

internal static class StoryboardFragmentTests
{
    private const string SourceName = "fragment-regression.uvsb";
    private static readonly IReadOnlyDictionary<string, StoryboardTextureSize> NoTextures =
        new Dictionary<string, StoryboardTextureSize>();

    internal static void Run(Action<bool, string> check)
    {
        InlineEquivalence(check);
        ScopedIds(check);
        UnusedDefinitions(check);
        ReusedGradient(check);
        SequenceTableBindings(check);
        SequenceTableWorkload(check);
        RejectedDeclarationsAndPlacements(check);
        PlacementBounds(check);
        ExpansionBudgets(check);
    }

    private static void InlineEquivalence(Action<bool, string> check)
    {
        const string header = """
            storyboard 0
            asset "sheet" file="sheet.png"
            region "left" asset="sheet" x=0 y=0 width=8 height=4
            region "right" asset="sheet" x=8 y=0 width=8 height=4
            """;
        const string stage = """
            group "stage" clock="bar" {
                active from="1" until="3+1/4"
                base "position.y" 30
                clip-rect x=-50 y=-50 width=100 height=100
                @PLACEMENT@
            }
            """;
        const string body = """
            group "@ID@outer" {
                base "position.x" 20
                base "rotation" 90
                clip-rect x=-4 y=2 width=10 height=18 {
                    track "width" { key at="0" value=10; key at="1" value=18 }
                }
                shape "@ID@panel" kind="rect" width=4 height=3 order=-1 { active from="0" until="1" }
                group "@ID@inner" {
                    base "position.y" 5
                    clip-rect x=0 y=0 width=12 height=9
                    sprite "@ID@frame" {
                        active from="0+1/8" until="1"
                        base "pivot" 0 0
                        track "position.x" { key at="0+1/8" value=0; key at="1" value=8 }
                        sequence mode="loop" { frame "left" duration-ms=250; frame "right" duration-ms=250 }
                    }
                }
            }
            """;
        var repeated = """
            clip "beat" use="cue" at="1" { repeat count=2 period="1+1/2" }
            """;
        var references = string.Join('\n', header, stage.Replace("@PLACEMENT@", repeated, StringComparison.Ordinal),
            """clip "z-overlay" use="cue" at="1+1/4" order=-1""",
            $$"""
            fragment "cue" clock="bar" duration="1" {
                {{body.Replace("@ID@", "", StringComparison.Ordinal)}}
            }
            """);
        var expanded = string.Join('\n', header, stage.Replace("@PLACEMENT@", $$"""
            clip "beat" at="1" duration="1" {
                repeat count=2 period="1+1/2"
                {{body.Replace("@ID@", "beat-", StringComparison.Ordinal)}}
            }
            """, StringComparison.Ordinal), $$"""
            clip "z-overlay" clock="bar" at="1+1/4" duration="1" order=-1 {
                {{body.Replace("@ID@", "z-overlay-", StringComparison.Ordinal)}}
            }
            """);

        // The first beat crosses the BPM change; its repeat and the earlier-drawn overlay do not share its media duration.
        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 120), new(new(1, 1, 2), 240)], .125);
        var textures = new Dictionary<string, StoryboardTextureSize> { ["sheet"] = new(16, 4) };
        var reusable = Compile(Parse(references), textures, timeline);
        var inline = Compile(Parse(expanded), textures, timeline);
        var actual = new List<StoryboardDrawItem>();
        var expected = new List<StoryboardDrawItem>();
        foreach (var second in new[] { 5.125, Math.BitDecrement(2.125), 2.125, 3.125, Math.BitDecrement(3.625),
                     3.625, 3.875, 4.0, 4.125, 4.25, Math.BitDecrement(4.875), 4.875, 3.125, 2.375, 2.875, 3.125 })
        {
            reusable.Sample(second, actual);
            inline.Sample(second, expected);
            var same = actual.Count == expected.Count && actual.Zip(expected).All(pair =>
            {
                var (item, equivalent) = pair;
                return item.Instance is { } instance && equivalent.Instance is null &&
                    (item with { Id = $"{instance.ClipId}-{item.Id}", Instance = null, ClipStart = equivalent.ClipStart }) == equivalent &&
                    reusable.Clips.Skip(item.ClipStart).Take(item.ClipCount)
                        .SequenceEqual(inline.Clips.Skip(equivalent.ClipStart).Take(equivalent.ClipCount));
            });
            check(same, $"UVSB fragments: inline-equivalent ordered visual state and clip slices at {second:R}s");
        }

        reusable.Sample(3.125, actual);
        check(actual.Count == 4 && actual.Select(item => item.Id).SequenceEqual(["panel", "frame", "panel", "frame"]) &&
              actual[0].Instance is { ClipId: "z-overlay", RepeatIndex: 0 } &&
              actual[1].Instance == actual[0].Instance && actual[1].ClipCount == 2 &&
              actual[2].Instance is { ClipId: "beat", RepeatIndex: 0 } &&
              actual[3].Instance == actual[2].Instance && actual[3].ClipCount == 3 &&
              reusable.Clips[actual[3].ClipStart + 1].Width == 14,
            "UVSB fragments: placement order, local IDs, nested rects and chart-time interpolation at BPM change");
        reusable.Sample(4, actual);
        check(actual.Count == 0 && reusable.Clips.Count == 0, "UVSB fragments: gap between repeat windows draws nothing");
        reusable.Sample(4.25, actual);
        check(actual.Count == 2 && actual.All(item => item.Instance is { ClipId: "beat", RepeatIndex: 1 }) &&
              actual[1].Image == new StoryboardImage("sheet", new(0, 0, 8, 4)),
            "UVSB fragments: zero-based repeat identity and local sequence restart");
        reusable.Sample(2.375, actual);
        check(actual.Count == 2 && actual.All(item => item.Instance is { ClipId: "beat", RepeatIndex: 0 }),
            "UVSB fragments: backwards seek restores the first repeat identity");

        var imageUses = reusable.BuildImageUsage(4.8);
        var inlineUses = inline.BuildImageUsage(4.8).ToDictionary(use => use.Image, use => use.Intervals);
        check(imageUses.Count == 2 && imageUses.Count == inlineUses.Count && imageUses.All(use =>
            inlineUses.TryGetValue(use.Image, out var intervals) && use.Intervals.SequenceEqual(intervals) &&
            use.Intervals.All(interval => interval.Until <= 3.875 || interval.From >= 4.25)),
            "UVSB fragments: cropped sequence usage matches inline placement through BPM, ancestor active bounds, gaps and media trim");
    }

    private static void ScopedIds(Action<bool, string> check)
    {
        var sampler = Compile(Parse("""
            storyboard 0
            asset "pulse" file="low.png"; asset "high" file="high.png"
            clip "pulse" use="pulse" at=100 order=1
            clip "case-test" use="Pulse" at=100 order=2 {}
            fragment "pulse" clock="media-ms" duration=100 {
                sprite "pixel" asset="pulse" { active from=0 until=100 }
                shape "Pixel" kind="rect" width=1 height=1 { active from=0 until=100 }
            }
            fragment "Pulse" clock="media-ms" duration=100 {
                sprite "pixel" asset="high" { active from=0 until=100 }
            }
            shape "pixel" kind="ellipse" width=1 height=1 clock="media-ms" { active from=100 until=200 }
            """), new Dictionary<string, StoryboardTextureSize> { ["pulse"] = new(1, 1), ["high"] = new(1, 1) });
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(.1, items);
        check(items.Count == 4 && items.Select(item => item.Id).SequenceEqual(["pixel", "Pixel", "pixel", "pixel"]) &&
              items[0].Instance is null && items[1].Instance is { ClipId: "pulse", RepeatIndex: 0 } &&
              items[2].Image?.AssetId == "pulse" && items[3].Image?.AssetId == "high" &&
              items[3].Instance is { ClipId: "case-test", RepeatIndex: 0 },
            "UVSB fragments: ordinal fragment lookup, distinct fragment/image/scene namespaces and definition-local IDs");
        sampler.Sample(.2, items);
        check(items.Count == 0, "UVSB fragments: media clock references use half-open placement windows");
    }

    private static void UnusedDefinitions(Action<bool, string> check)
    {
        var document = Parse("""
            storyboard 0
            asset "unused" file="unused.png"
            fragment "unplaced" clock="bar" duration="1" {
                sprite "image" asset="unused" { active from="0" until="1" }
                shape "gradient" kind="rect" width=4 height=4 {
                    active from="0" until="1"
                    linear-gradient from-x=0 from-y=0 to-x=1 to-y=0 {
                        stop at=0 color="#000000"; stop at=1 color="#FFFFFF"
                    }
                }
            }
            """);
        var sampler = Compile(document, new Dictionary<string, StoryboardTextureSize> { ["unused"] = new(4, 4) });
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(0, items);
        check(!document.UsesBarClock && document.Assets.ContainsKey("unused") && items.Count == 0 &&
              sampler.MaxDrawItems == 0 && sampler.Gradients.Count == 0 && sampler.Clips.Count == 0 &&
              sampler.BuildImageUsage(10).Count == 0 && sampler.BuildTextureUsage(10).Count == 0,
            "UVSB fragments: unused bar definitions need no BPM and create no drawable, gradient or resource use");

        foreach (var body in new[] { """asset="missing" { active from=0 until=10 }""", """
            { active from=0 until=10; sequence mode="loop" { frame "missing" duration-ms=10 } }
            """ })
        {
            var result = ParseResult($$"""
                storyboard 0
                fragment "unused" clock="media-ms" duration=10 {
                    sprite "unbound" {{body}}
                }
                """);
            check(result.Value is null && result.Diagnostic is
                { Code: "UVSB030", SourceName: SourceName, Line: 3, Column: > 0, ObjectId: "unbound", FragmentId: "unused", ClipId: null, RepeatIndex: null },
                "UVSB fragments: unresolved image or sequence frame in unused definition is diagnosed at its source");
        }
    }

    private static void ReusedGradient(Action<bool, string> check)
    {
        var sampler = Compile(Parse("""
            storyboard 0
            fragment "fill" clock="media-ms" duration=100 {
                shape "panel" kind="rect" width=16 height=16 {
                    active from=0 until=100
                    linear-gradient from-x=0 from-y=0 to-x=1 to-y=0 {
                        stop at=0 color="#000000"; stop at=1 color="#FFFFFF"
                    }
                }
            }
            clip "a" use="fill" at=0 { repeat count=2 period=100 }
            clip "b" use="fill" at=50
            """));
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(.125, items);
        check(items.Count == 2 && sampler.Gradients.Count == 1 &&
              ReferenceEquals(items[0].Gradient, sampler.Gradients[0]) && ReferenceEquals(items[1].Gradient, sampler.Gradients[0]),
            "UVSB fragments: multiple active placements share one immutable gradient row");
        var unplaced = BindResult("""
            storyboard 0
            fragment "unused" clock="bar" duration="1" {
                shape "panel" kind="rect" width=16 height=16 {
                    active from="0" until="1"
                    track "scale.x" { key at="0" value=0 ease="back-in"; key at="1" value=1 }
                }
            }
            """);
        check(unplaced.Diagnostic is { Code: "UVSB042", FragmentId: "unused", ClipId: null, ObjectId: "panel" },
            "UVSB fragments: unplaced geometry is validated even without a BPM timeline");
    }

    private static void SequenceTableBindings(Action<bool, string> check)
    {
        var document = Parse("""
            storyboard 0
            asset "a" file="a.png"
            asset "b" file="b.png"
            clip "first" use="cue" at=0
            clip "later" use="cue" at=50 order=-1
            sprite "different" clock="media-ms" order=1 {
                active from=0 until=100
                sequence mode="once-hold" { frame "b" duration-ms=40; frame "a" duration-ms=40 }
            }
            fragment "cue" clock="media-ms" duration=100 {
                sprite "local" {
                    active from=0 until=100
                    sequence mode="once-hold" { frame "a" duration-ms=40; frame "b" duration-ms=40 }
                }
            }
            """);
        var sizes = new Dictionary<string, StoryboardTextureSize> { ["a"] = new(8, 4), ["b"] = new(8, 4) };
        var sampler = Compile(document, sizes);
        var roots = CompiledRoots(sampler).ToDictionary(root => root.Node.Id, root => root.Node);
        var first = roots["first"];
        var later = roots["later"];
        var firstChild = first.Children.Single();
        var laterChild = later.Children.Single();
        var table = firstChild.Frames;
        check(table is not null && ReferenceEquals(table, laterChild.Frames) && !ReferenceEquals(firstChild, laterChild) &&
              !ReferenceEquals(first.Windows![0].Moments, later.Windows![0].Moments),
            "UVSB fragments: identical source and image binding share one frame table but not instance nodes or moments");
        check(!ReferenceEquals(table, roots["different"].Frames),
            "UVSB fragments: identical frame timing with a different ordered image binding does not share a frame table");

        sizes["a"] = sizes["b"] = new(12, 6);
        var rebound = Compile(document, sizes);
        var reboundTable = CompiledRoots(rebound).Single(root => root.Node.Id == "first").Node.Children.Single().Frames;
        check(reboundTable is not null && !ReferenceEquals(table, reboundTable),
            "UVSB fragments: recompiling the same authored sequence with different resolved dimensions does not alias");
        sizes["b"] = new(8, 4);
        check(StoryboardSampler.Compile(document, sizes).Diagnostic is { Code: "UVSB053" },
            "UVSB fragments: recompiling still checks frame dimensions after a successful bind");

        var items = new List<StoryboardDrawItem>();
        var reboundItems = new List<StoryboardDrawItem>();
        sampler.Sample(.06, items);
        rebound.Sample(.06, reboundItems);
        check(items.Count == 3 && items.Select(item => item.Image?.AssetId).SequenceEqual(["a", "b", "a"]) &&
              items.Select(item => item.Id).SequenceEqual(["local", "local", "different"]) &&
              items[0].Instance is { ClipId: "later", RepeatIndex: 0 } &&
              items[1].Instance is { ClipId: "first", RepeatIndex: 0 } && items[2].Instance is null &&
              items.All(item => item is { Width: 8, Height: 4 }) &&
              reboundItems.Select(item => item.Image).SequenceEqual(items.Select(item => item.Image)) &&
              reboundItems.All(item => item is { Width: 12, Height: 6 }),
            "UVSB fragments: sharing retains stable order, placement-local frame selection and rebound dimensions");
    }

    private static void SequenceTableWorkload(Action<bool, string> check)
    {
        const int placementCount = 96, frameCount = 1024, placementStep = 1200;
        var frames = string.Join('\n', Enumerable.Range(0, frameCount).Select(i =>
            $"frame \"{(i % 2 == 0 ? "a" : "b")}\" duration-ms=1"));
        var clips = string.Join('\n', Enumerable.Range(0, placementCount).Select(i =>
            $"clip \"p{i}\" use=\"cue\" at={i * placementStep}"));
        var document = Parse($$"""
            storyboard 0
            asset "a" file="a.png"
            asset "b" file="b.png"
            fragment "cue" clock="media-ms" duration={{frameCount}} {
                sprite "local" {
                    active from=0 until={{frameCount}}
                    sequence mode="loop" {
                        {{frames}}
                    }
                }
            }
            {{clips}}
            """);
        var sampler = Compile(document, new Dictionary<string, StoryboardTextureSize> { ["a"] = new(1, 1), ["b"] = new(1, 1) });
        var roots = CompiledRoots(sampler);
        var shared = roots[0].Node.Children.Single().Frames;
        check(roots.Length == placementCount && shared is not null && shared.Frames.Length == frameCount &&
              roots.All(root => ReferenceEquals(shared, root.Node.Children.Single().Frames)),
            "UVSB fragments: 96 placements retain one 1024-frame table instead of 98,304 compiled frames");

        var items = new List<StoryboardDrawItem>();
        var matches = true;
        for (var i = placementCount - 1; i >= 0; i--)
        {
            sampler.Sample((i * placementStep + 1.5) / 1000, items);
            matches &= items.Count == 1 && items[0] is { Id: "local", Image.AssetId: "b", Instance.RepeatIndex: 0 } &&
                items[0].Instance?.ClipId == $"p{i}";
            sampler.Sample((i * placementStep + frameCount) / 1000d, items);
            matches &= items.Count == 0;
        }
        check(matches, "UVSB fragments: the many-placement workload seeks backwards with independent IDs, starts, and half-open ends");

        var uses = sampler.BuildImageUsage(placementCount * placementStep / 1000d);
        var endMs = (placementCount - 1) * placementStep + frameCount;
        check(uses.Count == 2 && uses.All(use => use.Intervals.Count == placementCount * frameCount / 2) &&
              uses[0].Intervals[0] == new StoryboardTextureInterval(0, .001) &&
              uses[1].Intervals[^1] == new StoryboardTextureInterval((endMs - 1) / 1000d, endMs / 1000d),
            "UVSB fragments: shared storage preserves all 98,304 exact image-usage spans across placements");
    }

    // Reference identity is internal to compilation; do not add a runtime sampler API for the assertion.
    private static SamplerRoot[] CompiledRoots(StoryboardSampler sampler) => (SamplerRoot[])typeof(StoryboardSampler)
        .GetField("_roots", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(sampler)!;

    private static void RejectedDeclarationsAndPlacements(Action<bool, string> check)
    {
        const string definition = """fragment "cue" clock="media-ms" duration=10 { group "content" }""";
        foreach (var (label, placement) in new (string, string)[]
        {
            ("unknown/case-mismatched fragment", """clip "place" use="Cue" at=0"""),
            ("explicit clock even when matching", "clip \"place\" use=\"cue\" at=0 clock=\"media-ms\""),
            ("explicit duration even when matching", """clip "place" use="cue" at=0 duration=10"""),
            ("mixing inline children and repeat", """clip "place" use="cue" at=0 { repeat count=2 period=10; group "inline" }"""),
            ("inherited clock mismatch", """group "parent" clock="bar" { clip "place" use="cue" at="0" }""")
        })
        {
            var rejected = ParseResult($"storyboard 0\n{placement}\n{definition}");
            check(rejected.Value is null && rejected.Diagnostic is
                { Code: "UVSB060", SourceName: SourceName, Line: 2, Column: > 0, ClipId: "place", RepeatIndex: null },
                $"UVSB fragments: {label} is diagnosed at the placement");
        }

        foreach (var (label, declarations, line) in new (string, string, int)[]
        {
            ("duplicate fragment ID", $"{definition}\n{definition}", 3),
            ("nested inline clip", """
                fragment "cue" clock="media-ms" duration=10 {
                    group "g" { group "deep" { clip "nested" at=0 duration=10 {} } }
                }
                """, 3),
            ("nested referenced clip", $$"""
                fragment "outer" clock="media-ms" duration=10 {
                    group "g" { clip "nested" use="cue" at=0 }
                }
                {{definition}}
                """, 3)
        })
        {
            var rejected = ParseResult($"storyboard 0\n{declarations}");
            check(rejected.Value is null && rejected.Diagnostic is
                { Code: "UVSB060", SourceName: SourceName, Column: > 0, FragmentId: not null } diagnostic &&
                diagnostic.Line == line,
                $"UVSB fragments: {label} is diagnosed at the definition");
        }

        foreach (var (label, script) in new (string, string)[]
        {
            ("not declared at root", """group "g" clock="media-ms" { fragment "cue" clock="media-ms" duration=10 {} }"""),
            ("missing definition clock", """fragment "cue" duration=10 {}"""),
            ("nonpositive definition duration", """fragment "cue" clock="media-ms" duration=0 {}"""),
            ("repeated repeat field", $"{definition}\n" +
                """clip "place" use="cue" at=0 { repeat count=2 period=10; repeat count=2 period=20 }"""),
            ("overlapping period", $"{definition}\n" + """clip "place" use="cue" at=0 { repeat count=2 period=9 }"""),
            ("duplicate scene IDs inside a definition", """
                fragment "cue" clock="media-ms" duration=10 { group "same" { group "same" } }
                """),
            ("placed clip IDs still global", $"{definition}\n" + """
                group "scene" clock="media-ms" { clip "same" use="cue" at=0 }
                clip "same" use="cue" at=10
                """)
        })
            check(ParseResult($"storyboard 0\n{script}").Diagnostic is { SourceName: SourceName, Line: > 0, Column: > 0 },
                $"UVSB fragments: reject {label}");

        foreach (var field in new[] { "active from=0 until=11", """track "position.x" { key at=11 value=2 }""",
                     """path { key at=11 x=1 y=0 }""",
                     """clip-rect x=0 y=0 width=1 height=1 { track "width" { key at=11 value=1 } }""" })
        {
            var result = ParseResult($$"""
                storyboard 0
                clip "reference" use="cue" at=0
                fragment "cue" clock="media-ms" duration=10 {
                    group "local" { {{field}} }
                }
                """);
            check(result.Value is null && result.Diagnostic is
                { SourceName: SourceName, Line: 4, Column: > 0, ObjectId: "local", FragmentId: "cue", ClipId: null, RepeatIndex: null },
                $"UVSB fragments: local interval/key outside duration points to its definition ({field})");
        }
    }

    private static void PlacementBounds(Action<bool, string> check)
    {
        const string definition = """
            fragment "cue" clock="media-ms" duration=10 {
                shape "local" kind="rect" width=800000 height=1 {
                    active from=0 until=10; base "scale.x" 2
                }
            }
            """;
        var safe = BindResult("storyboard 0\n" + definition + "\n" + """clip "direct" use="cue" at=0""");
        var overflow = BindResult($$"""
            storyboard 0
            {{definition}}
            group "scaled" clock="media-ms" {
                base "scale.x" 800000
                clip "use-scaled" use="cue" at=0
            }
            """);
        check(safe.Value is not null && overflow.Diagnostic is
            { Code: "UVSB054", SourceName: SourceName, Line: 3, Column: > 0, ObjectId: "local", FragmentId: "cue", ClipId: "use-scaled" },
            "UVSB fragments: world bounds include the placement's parent, while reporting the authored object location");

        var endOverflow = ParseResult($$"""
            storyboard 0
            {{definition}}
            clip "late" use="cue" at=86399990 { repeat count=2 period=10 }
            """);
        check(endOverflow.Diagnostic is
            { Code: "UVSB002", SourceName: SourceName, Line: 7, Column: > 0, FragmentId: "cue", ClipId: "late" },
            "UVSB fragments: series end is bounded with inferred duration and reports the placement");

        const string precision = """
            storyboard 0
            fragment "cue" clock="bar" duration="1" {
                shape "local" kind="rect" width=1 height=1 { active from="0+1/9007199254740991" until="0+1/2" }
            }
            clip "play" use="cue" at="0" @REPEAT@
            """;
        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 120)], 0);
        var singleScript = precision.Replace("@REPEAT@", "", StringComparison.Ordinal);
        var single = Parse(singleScript);
        var repeated = BindResult(precision.Replace("@REPEAT@", """{ repeat count=2 period="999999" }""", StringComparison.Ordinal), timeline);
        check(single.UsesBarClock && StoryboardSampler.Compile(single, NoTextures).Diagnostic is
            { Code: "UVSB052", ClipId: "play", FragmentId: "cue" },
            "UVSB fragments: a root reference infers bar clock and requires a BPM timeline");
        check(StoryboardSampler.Compile(single, NoTextures, timeline).Value is not null && repeated.Diagnostic is
            { Code: "UVSB052", SourceName: SourceName, Line: 3, Column: > 0, ObjectId: "local", FragmentId: "cue", ClipId: "play", RepeatIndex: 1 },
            "UVSB fragments: collapsed absolute boundaries identify the second repeat and its authored local object");
    }

    private static void ExpansionBudgets(Action<bool, string> check)
    {
        const string repeats = """
            storyboard 0
            fragment "cue" clock="media-ms" duration=10 { group "content" }
            clip "a" use="cue" at=0 { repeat count=2000 period=10 }
            clip "b" use="cue" at=0 { repeat count=2095 period=10 }
            clip "inline" clock="media-ms" at=0 duration=10 {}
            """;
        var excessRepeats = ParseResult(repeats + "\n" + """clip "excess" use="cue" at=0""");
        check(ParseResult(repeats).Value is not null && excessRepeats.Diagnostic is
            { Code: "UVSB002", SourceName: SourceName, Line: 6, Column: > 0, ClipId: "excess" },
            "UVSB fragments: 4096 total windows are allowed across references and inline clips, but not 4097");

        // 60 authored nodes per iteration; 2,000 iterations make exactly 120,000, below the compiled timing moment budget.
        var keys = string.Join("; ", Enumerable.Range(0, 58).Select(i => $"key at={i} value={i}"));
        string Work(int secondCount) => $$"""
            storyboard 0
            fragment "dense" clock="media-ms" duration=100 {
                group "animated" { track "position.x" { {{keys}} } }
            }
            clip "first" use="dense" at=0 { repeat count=1000 period=100 }
            clip "second" use="dense" at=100000 { repeat count={{secondCount}} period=100 }
            """;
        check(BindResult(Work(1000)).Value is not null && Rejection(Work(1001)) is
            { Code: "UVSB002", SourceName: SourceName, Line: 6, Column: > 0, FragmentId: "dense", ClipId: "second" },
            "UVSB fragments: the 120,000 expanded-node cap counts nested keys across placements and repeated iterations");

        static string Nest(string prefix, int count, string content, bool rootClock = false) =>
            string.Concat(Enumerable.Range(0, count).Select(i => $"group \"{prefix}{i}\"" +
                (rootClock && i == 0 ? " clock=\"media-ms\"" : "") + " { ")) + content + new string('}', count);
        string Depth(int ancestors) => $$"""
            storyboard 0
            fragment "deep" clock="media-ms" duration=1 {
                {{Nest("local", 7, """shape "leaf" kind="rect" width=1 height=1 { active from=0 until=1 }""")}}
            }
            {{Nest("parent", ancestors, """clip "place" use="deep" at=0""", rootClock: true)}}
            """;
        check(BindResult(Depth(7)).Value is not null && Rejection(Depth(8)) is
            { Code: "UVSB002", SourceName: SourceName, Line: 5, Column: > 0, FragmentId: "deep", ClipId: "place" },
            "UVSB fragments: combined scene depth accepts 16 nodes but rejects 17 across the definition/placement boundary");
    }

    private static StoryboardResult<StoryboardDocument> ParseResult(string source) => StoryboardDocument.Parse(source, SourceName);

    private static StoryboardResult<StoryboardSampler> BindResult(string source, V2BpmTimeline? timeline = null)
    {
        var parsed = ParseResult(source);
        return StoryboardSampler.Compile(parsed.Value ?? throw new InvalidOperationException(parsed.Diagnostic?.ToString()),
            NoTextures, timeline);
    }

    private static StoryboardDiagnostic? Rejection(string source)
    {
        var parsed = ParseResult(source);
        return parsed.Value is { } document ? StoryboardSampler.Compile(document, NoTextures).Diagnostic : parsed.Diagnostic;
    }
}
