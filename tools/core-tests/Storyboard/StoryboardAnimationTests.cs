using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static CoreTests.StoryboardTests;

namespace CoreTests;

internal static class StoryboardAnimationTests
{
    private const string Overshoot = "t+4*t*(1-t)";
    private const string Undershoot = "t-4*t*(1-t)";
    private static readonly IReadOnlyDictionary<string, StoryboardTextureSize> NoTextures =
        new Dictionary<string, StoryboardTextureSize>();

    internal static void Run(Action<bool, string> check)
    {
        NamedEasing(check);
        CustomOnBarClock(check);
        OvershotPropertiesAndPaths(check);
        AnimatedClipRects(check);
        ClosingClipPrecision(check);
        PreciseAncestorClipBoundary(check);
        RejectedAnimation(check);
        ActualSizeAndWorldBounds(check);
        CustomExpressionBudget(check);
    }

    private static V2BpmTimeline ChangingTempo() =>
        new([new(ExactBarTime.Zero, 120), new(new(1, 1, 2), 240)], .125);

    private static void NamedEasing(Action<bool, string> check)
    {
        // Independent reference points at t=1/4 and 3/4, not read from the sampler's easing table.
        (string Name, float Quarter, float ThreeQuarters)[] cases =
        [
            ("cubic-in", .015625f, .421875f), ("cubic-out", .578125f, .984375f), ("cubic-in-out", .0625f, .9375f),
            ("quart-in", .00390625f, .31640625f), ("quart-out", .68359375f, .99609375f), ("quart-in-out", .03125f, .96875f),
            ("quint-in", .0009765625f, .2373046875f), ("quint-out", .7626953125f, .9990234375f), ("quint-in-out", .015625f, .984375f),
            ("expo-in", .0055242717f, .1767766953f), ("expo-out", .8232233047f, .9944757283f), ("expo-in-out", .015625f, .984375f),
            ("circ-in", .0317541634f, .3385621722f), ("circ-out", .6614378278f, .9682458366f), ("circ-in-out", .0669872981f, .9330127019f),
            ("back-in", -.0641365625f, .1825903125f), ("back-out", .8174096875f, 1.0641365625f), ("back-in-out", -.0996818437f, 1.0996818437f),
            ("elastic-in", -.0055242717f, .0883883476f), ("elastic-out", .9116116524f, 1.0055242717f), ("elastic-in-out", .0119694444f, .9880305556f),
            ("bounce-in", .02734375f, .52734375f), ("bounce-out", .47265625f, .97265625f), ("bounce-in-out", .1171875f, .8828125f)
        ];
        var script = "storyboard 0\n" + string.Join('\n', cases.Select(test => $$"""
            shape "{{test.Name}}" kind="rect" width=1 height=1 clock="media-ms" {
                active from=0 until=3000
                base "pivot" 0 0
                base "position.x" 2
                track "position.x" { key at=1000 value=0 ease="{{test.Name}}"; key at=2000 value=1 }
            }
            """));
        var sampler = Compile(Parse(script));
        var items = new List<StoryboardDrawItem>();
        var samples = new[] { 1.75, 2, .5, 1, 1.25, 2.5 }
            .Select(second =>
            {
                sampler.Sample(second, items);
                return items.ToDictionary(item => item.Id, item => item.Transform.M31);
            }).ToArray();
        foreach (var (name, quarter, threeQuarters) in cases)
        {
            check(samples.All(sample => sample.ContainsKey(name)) &&
                  MathF.Abs(samples[4][name] - quarter) < 1e-6f && MathF.Abs(samples[0][name] - threeQuarters) < 1e-6f &&
                  samples[2][name] == 2 && samples[3][name] == 0 && samples[1][name] == 1 && samples[5][name] == 1,
                $"UVSB animation: {name} samples both sides of the segment, exact keys and base/hold while seeking");
        }
    }

    private static void CustomOnBarClock(Action<bool, string> check)
    {
        const string expression = "t*t";
        var sampler = Compile(Parse($$"""
            storyboard 0
            shape "bar-curve" kind="rect" width=1 height=1 clock="bar" {
                active from="0" until="3"
                base "pivot" 0 0
                base "position.x" 4
                track "position.x" { key at="1" value=0 ease="custom" custom-expr="{{expression}}"; key at="2" value=1 }
            }
            """), timeline: ChangingTempo());
        var items = new List<StoryboardDrawItem>();
        var curve = CustomCurve.Compile(expression);
        float Sample(double seconds)
        {
            sampler.Sample(seconds, items);
            return items.Single().Transform.M31;
        }
        // 1 bar lasts 2s before the change and 1s afterwards; the offset is 125ms.
        const double first = 2.125, change = 3.125, last = 3.625;
        const double preFraction = 77d / 256, postFraction = 181d / 256;
        var early = Sample(first + 2 * preFraction);
        var later = Sample(change + postFraction - .5);
        check(MathF.Abs(early - (float)curve.Evaluate(preFraction)) < 1e-7f &&
              MathF.Abs(later - (float)curve.Evaluate(postFraction)) < 1e-7f && Sample(change) == .25f,
            "UVSB animation: uses the shared custom polyline and bar progress on both sides of a BPM change");
        check(Sample(last) == 1 && Sample(4) == 1 && Sample(Math.BitDecrement(first)) == 4 && Sample(first) == 0 &&
              Sample(change + postFraction - .5) == later && Sample(first + 2 * preFraction) == early,
            "UVSB animation: custom curve exact endpoints, hold and backwards seek");
        sampler.Sample(4.625, items);
        check(items.Count == 0, "UVSB animation: custom track ends with its half-open active interval");
    }

    private static void OvershotPropertiesAndPaths(Action<bool, string> check)
    {
        foreach (var (expression, progress, angle, saturatedOpacity, saturatedTint, bezier) in
            new (string, float, Vector2, float, Vector2, Vector2)[]
            {
                (Overshoot, 1.5f, Vector2.UnitY, 1, Vector2.UnitY, new(150, 10)),
                (Undershoot, -.5f, new(MathF.Sqrt(3) / 2, -.5f), 0, Vector2.UnitX, new(20, -20))
            })
        {
            var sampler = Compile(Parse($$"""
                storyboard 0
                shape "channels" kind="rect" width=1 height=1 clock="media-ms" {
                    active from=0 until=2000
                    base "pivot" 0 0
                    track "position.x" { key at=0 value=10 ease="custom" custom-expr="{{expression}}"; key at=1000 value=30 }
                    track "rotation" { key at=0 value=0 ease="custom" custom-expr="{{expression}}"; key at=1000 value=60 }
                    track "opacity" { key at=0 value=0.25 ease="custom" custom-expr="{{expression}}"; key at=1000 value=0.875 }
                    track "tint" { key at=0 value="#FF0080" ease="custom" custom-expr="{{expression}}"; key at=1000 value="#00FFC0" }
                }
                shape "line" kind="rect" width=1 height=1 clock="media-ms" {
                    active from=0 until=2000
                    base "pivot" 0 0
                    track "opacity" { key at=0 value=0.25 ease="custom" custom-expr="{{expression}}"; key at=1000 value=0.5 }
                    path { key at=0 x=20 y=40 ease="custom" custom-expr="{{expression}}"; key at=1000 x=120 y=40 }
                }
                shape "bezier" kind="rect" width=1 height=1 clock="media-ms" {
                    active from=0 until=2000
                    base "pivot" 0 0
                    path {
                        key at=0 x=20 y=40 c1-x=20 c1-y=80 c2-x=100 c2-y=60 ease="custom" custom-expr="{{expression}}"
                        key at=1000 x=120 y=40
                    }
                }
                """));
            var items = new List<StoryboardDrawItem>();
            sampler.Sample(.5, items);
            var channels = items.Single(item => item.Id == "channels");
            var blue0 = new StoryboardColor(0, 0, 128).ToLinearRgba().Z;
            var blue1 = new StoryboardColor(0, 0, 192).ToLinearRgba().Z;
            check(MathF.Abs(channels.Transform.M31 - (10 + 20 * progress)) < 1e-6f &&
                  Near(Vector2.TransformNormal(Vector2.UnitX, channels.Transform), angle),
                $"UVSB animation: position and rotation retain progress {progress}");
            var line = items.Single(item => item.Id == "line");
            check(channels.Opacity == saturatedOpacity && line.Opacity == .25f + .25f * progress &&
                  channels.Tint.X == saturatedTint.X && channels.Tint.Y == saturatedTint.Y &&
                  MathF.Abs(channels.Tint.Z - (blue0 + (blue1 - blue0) * progress)) < 1e-6f,
                $"UVSB animation: interpolates first and clamps only final opacity and individual linear tint channels at {progress}");
            check(line.Transform.Translation == new Vector2(20 + 100 * progress, 40) &&
                  Near(items.Single(item => item.Id == "bezier").Transform.Translation, bezier),
                $"UVSB animation: straight path extrapolates and cubic path continues along the endpoint derivative at {progress}");
            sampler.Sample(1, items);
            var ends = items.Where(item => item.Id is "bezier" or "line").All(item => item.Transform.Translation == new Vector2(120, 40));
            sampler.Sample(0, items);
            check(ends && items.Where(item => item.Id is "bezier" or "line").All(item => item.Transform.Translation == new Vector2(20, 40)),
                "UVSB animation: overshooting paths still hit their authored endpoints exactly");
        }
    }

    private static void AnimatedClipRects(Action<bool, string> check)
    {
        var timeline = ChangingTempo();
        var sampler = Compile(Parse("""
            storyboard 0
            asset "image" file="image.png"
            clip "cue" clock="bar" at="1" duration="1+1/2" {
                repeat count=2 period="2"
                group "window" {
                    base "position.x" 100; base "position.y" 200; base "rotation" 90
                    clip-rect x=-4 y=2 width=12 height=10 {
                        track "x" { key at="0+1/4" value=4; key at="0+3/4" value=8 }
                        track "y" { key at="0+1/4" value=6 ease="step"; key at="0+3/4" value=10 }
                        track "width" { key at="0+1/4" value=0 ease="custom" custom-expr="t*t"; key at="0+3/4" value=40 }
                        track "height" { key at="0+1/4" value=12; key at="0+3/4" value=0 }
                    }
                    shape "direct" kind="rect" width=1 height=1 { active from="0" until="1+1/2" }
                    group "nested" {
                        base "position.x" 8; base "position.y" 8; base "rotation" -90
                        clip-rect x=-8 y=-7 width=30 height=40
                        sprite "content" asset="image" {
                            active from="0" until="1+1/2"
                            base "pivot" 0 0
                            base "position.y" 1
                            track "position.x" { key at="0+1/4" value=-4; key at="0+3/4" value=2 }
                        }
                    }
                }
            }
            group "static-zero" clock="bar" order=50 {
                clip-rect x=0 y=0 width=0 height=10
                shape "hidden" kind="rect" width=1 height=1 { active from="0" until="5" }
            }
            shape "outside" kind="rect" width=1 height=1 clock="bar" order=100 { active from="0" until="5" }
            """), new Dictionary<string, StoryboardTextureSize> { ["image"] = new(4, 4) }, timeline);
        var items = new List<StoryboardDrawItem>();
        void Sample(ExactBarTime bar) => sampler.Sample(timeline.ToSeconds(bar), items);

        Sample(new(1, 1, 8));
        var before = items.Single(item => item.Id == "content");
        var baseClip = sampler.Clips[before.ClipStart];
        check(baseClip is { X: -4, Y: 2, Width: 12, Height: 10 } && Near(before.Transform.Translation, new(92, 209)),
            "UVSB animation: clip bases and independent content transform before the first key");
        Sample(new(1, 1, 4));
        var zeroWidth = items.Count == 1 && items[0].Id == "outside" && sampler.Clips.Count == 0;
        Sample(new(1, 3, 4));
        var zeroHeight = items.Count == 1 && items[0].Id == "outside" && sampler.Clips.Count == 0;
        Sample(new(2, 0, 1));
        check(zeroWidth && zeroHeight && items.Count == 1 && items[0].Id == "outside" && sampler.Clips.Count == 0,
            "UVSB animation: zero width or height (static, at a key, or held) suppresses the whole subtree but not siblings");

        Sample(new(1, 1, 2));
        var middle = items.Single(item => item.Id == "content");
        var direct = items.Single(item => item.Id == "direct");
        var outer = sampler.Clips[middle.ClipStart];
        var inner = sampler.Clips[middle.ClipStart + 1];
        check(middle.ClipCount == 2 && direct.ClipCount == 1 && sampler.Clips[direct.ClipStart] == outer &&
              items.Single(item => item.Id == "outside").ClipCount == 0 &&
              outer is { X: 6, Y: 6, Width: 10, Height: 6 } &&
              Near(Vector2.Transform(new(outer.X, outer.Y), outer.Transform), new(94, 206)) &&
              Near(Vector2.Transform(new(outer.X + outer.Width, outer.Y + outer.Height), outer.Transform), new(88, 216)),
            "UVSB animation: clip tracks share the group's bar clock across BPM, remain local and rotate with the group");
        check(inner is { X: -8, Y: -7, Width: 30, Height: 40 } &&
              Near(Vector2.Transform(new(inner.X, inner.Y), inner.Transform), new(84, 201)) &&
              Near(middle.Transform.Translation, new(91, 209)) &&
              Near(Vector2.Transform(new(1, 0), middle.Transform), new(92, 209)),
            "UVSB animation: nested static clip stays distinct from the animated outer clip and moving content");
        Sample(new(3, 1, 2));
        var repeated = items.Single(item => item.Id == "content");
        Sample(new(1, 1, 2));
        check(repeated == middle && items.Single(item => item.Id == "content") == middle &&
              sampler.Clips[middle.ClipStart] == outer && sampler.Clips[middle.ClipStart + 1] == inner,
            "UVSB animation: repeated local clip/content tracks and backwards seek reproduce the same draw state");

        var use = sampler.BuildImageUsage(10).Single();
        check(use.Image.AssetId == "image" && use.Intervals.SequenceEqual([
            new(timeline.ToSeconds(new(1, 0, 1)), timeline.ToSeconds(new(2, 1, 2))),
            new(timeline.ToSeconds(new(3, 0, 1)), timeline.ToSeconds(new(4, 1, 2)))]),
            "UVSB animation: texture residency remains conservative across zero-area clip intervals");
    }

    private static void ClosingClipPrecision(Action<bool, string> check)
    {
        var sampler = Compile(Parse("""
            storyboard 0
            group "window" clock="media-ms" {
                clip-rect x=0 y=0 width=1 height=1 {
                    track "width" { key at=0 value=1; key at=1000 value=0 }
                }
                shape "content" kind="rect" width=1 height=1 { active from=0 until=2000 }
            }
            """));
        var items = new List<StoryboardDrawItem>();
        var before = Math.BitDecrement(1d);
        sampler.Sample(before, items);
        var residual = (float)(1 - before);
        check(items is [{ Id: "content", ClipCount: 1 }] && sampler.Clips is [{ Width: > 0 }] && sampler.Clips[0].Width == residual,
            "UVSB animation: shrinking clip remains open with a positive residual until the exact closing key");
        sampler.Sample(1, items);
        check(items.Count == 0 && sampler.Clips.Count == 0, "UVSB animation: exact zero-width key closes the subtree");
    }

    private static void PreciseAncestorClipBoundary(Action<bool, string> check)
    {
        const string script = """
            storyboard 0
            group "window" clock="bar" {
                clip-rect x=0 y=0 width=10 height=10 { track "width" { key at="@CLOSE@" value=0 } }
                clip "cue" at="7" duration="2" {
                    shape "contents" kind="rect" width=1 height=1 { active from="1" until="2" }
                }
            }
            """;
        var timeline = new V2BpmTimeline([new(ExactBarTime.Zero, 120)], 0);
        var ambiguous = StoryboardSampler.Compile(Parse(script.Replace("@CLOSE@", "8+1/9007199254740991")), NoTextures, timeline);
        var exact = Compile(Parse(script.Replace("@CLOSE@", "8")), NoTextures, timeline);
        var items = new List<StoryboardDrawItem>();
        exact.Sample(16, items);
        check(ambiguous.Diagnostic is { Code: "UVSB052", ObjectId: "contents" } && items.Count == 0,
            "UVSB animation: distinguishes an ancestor's zero-width key from a rounded-equal clip child, but permits exact simultaneity");
    }

    private static void RejectedAnimation(Action<bool, string> check)
    {
        foreach (var (label, body) in new (string, string)[]
        {
            ("missing expression", """track "position.x" { key at=0 value=0 ease="custom"; key at=1000 value=1 }"""),
            ("malformed expression", """track "position.x" { key at=0 value=0 ease="custom" custom-expr="t+"; key at=1000 value=1 }"""),
            ("undefined inside segment", """track "position.x" { key at=0 value=0 ease="custom" custom-expr="t/(2*t-1)"; key at=1000 value=1 }"""),
            ("wrong endpoint", """track "position.x" { key at=0 value=0 ease="custom" custom-expr="t+1"; key at=1000 value=1 }"""),
            ("expression with implicit linear", """track "position.x" { key at=0 value=0 custom-expr="t"; key at=1000 value=1 }"""),
            ("expression with named easing", """track "position.x" { key at=0 value=0 ease="cubic-in" custom-expr="t"; key at=1000 value=1 }"""),
            ("boolean track", """track "visible" { key at=0 value=#true ease="custom" custom-expr="t"; key at=1000 value=#false }"""),
            ("custom on final key", """track "position.x" { key at=0 value=0; key at=1000 value=1 ease="custom" custom-expr="t" }"""),
            ("expression on final path key", """path { key at=0 x=0 y=0; key at=1000 x=1 y=0 custom-expr="t" }""")
        })
        {
            var diagnostic = Rejection(Shape(body));
            check(diagnostic is { Code: "UVSB042", ObjectId: "size", Line: > 0, Column: > 0 },
                $"UVSB reject animation: {label} has a source-located custom easing diagnostic");
        }

        foreach (var (label, script) in new (string, string)[]
        {
            ("negative static width", Group("clip-rect x=0 y=0 width=-1 height=10")),
            ("negative authored height", Group("""clip-rect x=0 y=0 width=10 height=10 { track "height" { key at=0 value=-1 } }""")),
            ("negative authored scale", Shape("""track "scale.y" { key at=0 value=-1 }""")),
            ("unknown clip property", Group("""clip-rect x=0 y=0 width=10 height=10 { track "rotation" { key at=0 value=10 } }""")),
            ("duplicate clip property", Group("""clip-rect x=0 y=0 width=10 height=10 { track "x" { key at=0 value=1 }; track "x" { key at=5 value=2 } }""")),
            ("clip key before active start", Group("""active from=1 until=10; clip-rect x=0 y=0 width=10 height=10 { track "width" { key at=0 value=1 } }""")),
            ("local clip key after enclosing interval", """
                storyboard 0; clip "cue" at=0 duration=10 clock="media-ms" {
                    group "window" { clip-rect x=0 y=0 width=10 height=10 { track "height" { key at=11 value=10 } } }
                }
                """)
        })
            check(Rejection(script) is { Line: > 0, Column: > 0 }, $"UVSB reject animation: {label}");
    }

    private static void ActualSizeAndWorldBounds(Action<bool, string> check)
    {
        var invalidScale = Shape($$"""track "scale.x" { key at=0 value=0.25 ease="custom" custom-expr="{{Undershoot}}"; key at=1000 value=1 }""");
        var invalidWidth = Group("""
            clip-rect x=0 y=0 width=10 height=10 { track "width" { key at=0 value=1 ease="back-out"; key at=1000 value=0 } }
            """);
        var invalidHeight = Group($$"""
            clip-rect x=0 y=0 width=10 height=10 {
                track "height" { key at=0 value=0.25 ease="custom" custom-expr="{{Undershoot}}"; key at=1000 value=1 }
            }
            """);
        foreach (var (label, script) in new[] { ("scale", invalidScale), ("clip width", invalidWidth), ("clip height", invalidHeight) })
            check(Rejection(script) is { Code: "UVSB042", ObjectId: "size" },
                $"UVSB reject animation: positive authored keys can interpolate to negative {label}");

        var sampler = Compile(Parse(Shape($$"""
            track "scale.x" { key at=0 value=9 ease="custom" custom-expr="{{Undershoot}}"; key at=1000 value=25 }
            track "scale.y" { key at=0 value=1 ease="custom" custom-expr="{{Overshoot}}"; key at=1000 value=2 }
            """)));
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(.375, items); // 4t²-3t has its minimum (-9/16) exactly here: 9 + 16*(-9/16) = 0.
        check(items.Single().Transform.M11 == 0, "UVSB animation: overshooting progress is valid when actual scale reaches exactly zero");
        sampler.Sample(.5, items);
        check(items.Single().Transform.M11 == 1 && items.Single().Transform.M22 == 2.5f,
            "UVSB animation: nonnegative scale uses unclamped easing progress on either side of [0,1]");

        const string boundParent = """
            storyboard 0
            group "parent" clock="media-ms" {
                base "scale.x" 800000
                shape "bounded" kind="rect" width=1 height=1 { active from=0 until=2000; @ANIMATION@ }
            }
            """;
        const string boundClip = """
            storyboard 0
            group "bounded" clock="media-ms" {
                base "scale.x" 800000
                clip-rect x=0 y=0 width=1 height=1 { @ANIMATION@ }
            }
            """;
        foreach (var (label, template, animation) in new[]
        {
            ("position", boundParent, """track "position.x" { key at=0 value=0 @EASE@; key at=1000 value=1000000 }"""),
            ("cubic continuation", boundParent, """
                path { key at=0 x=0 y=0 c1-x=0 c1-y=0 c2-x=0 c2-y=0 @EASE@; key at=1000 x=1000000 y=0 }
                """),
            ("clip width", boundClip, """track "width" { key at=0 value=0 @EASE@; key at=1000 value=1000000 }""")
        })
        {
            var script = template.Replace("@ANIMATION@", animation, StringComparison.Ordinal);
            check(Rejection(script.Replace("@EASE@", "", StringComparison.Ordinal)) is null &&
                  Rejection(script.Replace("@EASE@", $"ease=\"custom\" custom-expr=\"{Overshoot}\"", StringComparison.Ordinal))
                      is { Code: "UVSB054", ObjectId: "bounded" },
                $"UVSB reject animation: safe authored geometry exceeds world bounds only with {label} overshoot");
        }
    }

    private static void CustomExpressionBudget(Action<bool, string> check)
    {
        static string Script(int distinct) => "storyboard 0\n" + string.Join('\n', Enumerable.Range(0, distinct).Select(i => $$"""
            shape "curve-{{i}}" kind="rect" width=1 height=1 clock="media-ms" {
                active from=0 until=10
                track "position.x" { key at=0 value=0 ease="custom" custom-expr="t+0*{{i}}"; key at=10 value=1 }
            }
            """));
        check(Rejection(Script(64)) is null && Rejection(Script(65)) is { Code: "UVSB002" },
            "UVSB animation: allows 64 distinct simple custom formulas, rejects the 65th");
    }

    private static string Shape(string body) => $$"""
        storyboard 0
        shape "size" kind="rect" width=1 height=1 clock="media-ms" { active from=0 until=2000; base "pivot" 0 0; {{body}} }
        """;

    private static string Group(string body) => $$"""
        storyboard 0
        group "size" clock="media-ms" { {{body}} }
        """;

    private static StoryboardDiagnostic? Rejection(string source)
    {
        var parsed = StoryboardDocument.Parse(source, "animation.uvsb");
        return parsed.Value is { } document ? StoryboardSampler.Compile(document, NoTextures).Diagnostic : parsed.Diagnostic;
    }

    private static bool Near(Vector2 actual, Vector2 expected) => Vector2.Distance(actual, expected) < 1e-4f;
}
