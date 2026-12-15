using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static CoreTests.StoryboardTests;

namespace CoreTests;

internal static class StoryboardStageTests
{
    private static void CheckRenderPlan(Action<bool, string> check)
    {
        const string source = """
            storyboard 0
            group "zoom" clock="media-ms" {
                track "scale.x" { key at=0 value=1; key at=500 value=1.5 }
                track "scale.y" { key at=0 value=1; key at=500 value=1.5 }
                shape "layer" kind="rect" width=640 height=360 {
                    active from=0 until=1000
                    base "scale.x" 2
                    base "scale.y" 2
                    scene3d { camera "camera" }
                }
            }
            """;
        var sampler = Compile(Parse(source));
        var stage = sampler.InitialStages.Single().Stage;
        var draws = new List<StoryboardDrawItem>();
        sampler.Sample(.25, draws);
        var before = draws.Single();
        StoryboardRenderTarget Target(StoryboardRenderQuality q, int w = 1920, int h = 1080) =>
            StoryboardRenderPlan.Build(sampler, q, w, h)[stage];
        check(Target(StoryboardRenderQuality.Economy) == new StoryboardRenderTarget(1280, 720, 2) &&
              Target(StoryboardRenderQuality.Standard) == new StoryboardRenderTarget(1920, 1080, 4) &&
              Target(StoryboardRenderQuality.High, 3200, 1440) == new StoryboardRenderTarget(2560, 1440, 4) &&
              Target(StoryboardRenderQuality.High, 1920, 1440) == new StoryboardRenderTarget(1920, 1080, 4) &&
              Target(StoryboardRenderQuality.Offline) == new StoryboardRenderTarget(3840, 2160, 4),
              "3D targets include local and animated ancestor scales, letterboxing and offline supersampling");
        sampler.Sample(.75, draws);
        sampler.Sample(.25, draws);
        check(draws.Single() == before && stage.Width == 640 && stage.Height == 360 &&
            before.Width == 640 && before.Height == 360 && before.Transform.M11 == 2.5f,
            "Quality keeps authored geometry, shader size and transforms stable on seek");

        var many = Compile(Parse("""
            storyboard 0
            fragment "world" clock="media-ms" duration=1000 {
                shape "layer" kind="rect" width=1280 height=720 {
                    active from=0 until=1000
                    base "scale.x" 1.5
                    base "scale.y" 1.5
                    scene3d { camera "camera" }
                }
            }
            clip "a" use="world" at=0 { repeat count=2 period=1000 }
            clip "b" use="world" at=500
            clip "c" use="world" at=1000
            clip "d" use="world" at=1500
            """));
        var targets = StoryboardRenderPlan.Build(many, StoryboardRenderQuality.Offline);
        check(targets.Count == 4 && targets.Values.All(v => v == new StoryboardRenderTarget(1920, 1080, 4)),
            "Each placement retains its own target under the aggregate pixel limit, repeats share one");
        var extreme = Compile(Parse(source.Replace("value=1.5", "value=100").Replace("height=360", "height=1")));
        var thin = StoryboardRenderPlan.Build(extreme, StoryboardRenderQuality.High, 7680, 4320).Values.Single();
        check(thin is { Width: 4096, Height: >= 2 }, "Very wide targets stay within side limits");
    }

    private static void CheckStageBounds(Action<bool, string> check)
    {
        static string Scene(string parts) => $$"""
            storyboard 0
            shape "world" kind="rect" width=32 height=32 clock="media-ms" {
                active from=0 until=1000
                scene3d {
                    camera "lens"
                    {{parts}}
                }
            }
            """;
        const string root = """node "root" { base "sx" -1000000 }""";
        const string arm = """node "arm" { parent "root"; base "sy" 1000000 }""";
        Compile(Parse(Scene(root + "; " + arm)));
        var chain = root + string.Concat(Enumerable.Range(0, 6).Select(i =>
            $$"""; node "n{{i}}" { parent "{{(i == 0 ? "root" : "n" + (i - 1))}}"; base "sx" 1000000 }"""));
        foreach (var (parts, id) in new[]
        {
            (chain, "n1"),
            (root + "; " + arm + """; box "far" { parent "arm"; base "z" -2 }""", "far"),
            (root + """
                ; box "bounce" {
                    parent "root"
                    track "sz" { key at=0 value=1 ease="back-out"; key at=500 value=990000 }
                }
                """, "bounce")
        })
        {
            var issue = StoryboardDocument.Parse(Scene(parts), "bounds.uvsb").Diagnostic;
            check(issue is { Code: "UVSB054", Line: > 0 } && issue.ObjectId == id,
                $"Reject cumulative 3D overflow at {id}, got {issue}");
        }
    }

    private static void CheckEnsemble(Action<bool, string> check)
    {
        const string source = """
            storyboard 0
            group "grade" clock="media-ms" {
                active from=0 until=1000
                clip-rect x=0 y=0 width=500 height=300
                filter "first" shader="fx.gdshader" { base "u.k" 1 }
                filter "last" shader="fx.gdshader" { base "u.k" 2 }
                group "nested" order=-1 {
                    active from=0 until=500
                    filter "inner" shader="fx.gdshader"
                    shape "world" kind="rect" width=640 height=360 {
                        active from=0 until=1000
                        scene3d {
                            node "root" { track "ry" { key at=0 value=0; key at=500 value=90 } }
                            node "arm" { parent "root"; base "x" 2 }
                            camera "camera" { parent "root" }
                            mesh-def "triangle" {
                                vertex 0 0 0 0 0 0 0 1
                                vertex 0 1 0 0 1 0 0 1
                                vertex 1 0 0 1 0 0 0 1
                                triangle 0 1 2
                            }
                            surface "red" { track "red" { key at=0 value=0; key at=500 value=1 } }
                            instance "a" use="triangle" { parent "arm"; paint "red" }
                            instance "b" use="triangle" { paint "red"; base "red" 1 }
                            plane "image" { albedo "badge.png" width=2; billboard }
                            model-def "actor" file="move.glb"
                            instance "clone" use="actor" animation="jump" { slot 0 "red" }
                        }
                    }
                }
                shape "line" kind="rect" width=10 height=5 { active from=0 until=1000 }
            }
            shape "outer" kind="rect" width=1 height=1 clock="media-ms" { active from=0 until=1000 }
            """;
        var sampler = Compile(Parse(source));
        List<StoryboardDrawItem> items = [];
        sampler.Sample(.25, items);
        check(items.Select(x => x.Id).SequenceEqual(["grade","nested","world","line","outer"]) &&
            items[0].FilterChildCount == 3 && items[1].FilterChildCount == 1 && sampler.MaxDrawItems == 5 &&
            items[0].Width == 1920 && items[0].Height == 1080 && items[0].ClipCount == 1 && items[4].ClipCount == 0,
            "Filtered subtrees retain paint order, logical extent, clip and exact range");
        var fx = items[0].StageSample!;
        var world = items[2].StageSample!;
        var parts = world.Stage.Parts;
        check(fx.Value(0,0) == 1 && fx.Value(1,0) == 2 && fx.Stage.IsFilter &&
            ReferenceEquals(world.Stage.FilterParent?.FilterParent, fx.Stage) && world.Stage.IsWorld &&
            StoryboardRenderPlan.Build(sampler, StoryboardRenderQuality.Standard, 1920, 1080).Count == 1,
            "Filter order and parent links are independent of 3D quality targets");
        check(parts.Count == 8 && parts[1].Parent == "root" && parts[4].Parent == "arm" && world.Value(0,0) == 45 &&
            ReferenceEquals(parts[4].Vertices, parts[5].Vertices) && parts[4].Vertices.Count == 3 &&
            world.Value(4,0) == .5f && world.Value(5,0) == 1 && parts[4].Pbr && parts[6].Billboard &&
            parts[6].ImageWidth == 2 && parts[7].Slots[0] == "red" && parts[7].Model == "move.glb",
            "Local transforms, shared geometry, inherited track and per-instance override, billboard and GLB slot");
        sampler.Sample(.5, items);
        check(items[0].FilterChildCount == 1 && items.Count == 3, "Nested scope ends at its own exclusive boundary");
        foreach (var bad in new[]
        {
            source.Replace("parent \"root\"", "parent \"arm\""),
            source.Replace("use=\"triangle\"", "use=\"red\""),
            source.Replace("paint \"red\"", "paint \"missing\""),
            source.Replace("slot 0 \"red\"", "slot 0 \"red\"; slot 0 \"red\""),
            source.Replace("slot 0", "paint \"red\"; slot 0"),
            source.Replace("billboard", "billboard; billboard"),
            source.Replace("filter \"last\"", "filter \"first\""),
            source.Replace("active from=0 until=500", "")
        })
            check(StoryboardDocument.Parse(bad, "bad-ensemble.uvsb").Diagnostic != null, "Reject invalid ensemble: " + bad);
        var tail = Compile(Parse("""
            storyboard 0
            group "tail" clock="media-ms" {
                active from=0 until=2000
                filter "pass" shader="fade.gdshader"
                shape "short" kind="rect" width=1 height=1 { active from=0 until=50 }
            }
            """));
        tail.Sample(1, items);
        check(tail.PlaybackEndSeconds(.1) == 2 && items is [{ FilterChildCount: 0, StageSample: not null }],
            "Filter clock and transparent input survive the last child");
        var excess = source.Replace("filter \"inner\"", string.Concat(Enumerable.Range(0,6)
            .Select(i => $"filter \"extra{i}\" shader=\"fx.gdshader\"; ")) + "filter \"inner\"");
        check(StoryboardSampler.Compile(Parse(excess), new Dictionary<string, StoryboardTextureSize>()).Diagnostic?.Code == "UVSB002",
            "Reject excessive filter passes before allocating viewports");
    }

    private const string Motion = """
        storyboard 0
        shape "stage" kind="rect" width=640 height=360 clock="bar" {
            active from="1" until="4"
            scene3d {
                camera "lens" { base "z" 6 }
                model "arch" file="gate.glb" animation="Open" {
                    track "progress" {
                        key at="1" value=0
                        key at="2" value=1
                        key at="3" value=1
                        key at="4" value=0
                    }
                }
            }
        }
        """;

    internal static void Run(Action<bool, string> check)
    {
        CheckRenderPlan(check);
        CheckStageBounds(check);
        CheckEnsemble(check);
        var tempo = new V2BpmTimeline([new(ExactBarTime.Zero, 120), new(new(1, 1, 2), 240)], .125);
        var sampler = Compile(Parse(Motion), timeline: tempo);
        var draws = new List<StoryboardDrawItem>();
        StoryboardStageSample At(double seconds)
        {
            sampler.Sample(seconds, draws);
            return draws.Single().StageSample!;
        }
        var middle = At(3.125);
        check(middle.Value(1, 0) == .5f && middle.LocalSeconds == 1 && middle.Seconds == 3.125 &&
            At(3.375).Value(1, 0) == .75f && At(3.625).Value(1, 0) == 1 &&
            At(4.125).Value(1, 0) == 1 && At(4.875).Value(1, 0) == .75f &&
            At(2.125).Value(1, 0) == 0 && At(3.125) == middle && middle.Value(1, 0) == .5f,
            "Stage animation samples bar progress through a BPM change, hold, reverse, and seek");
        sampler.Sample(5.625, draws);
        check(draws.Count == 0, "Stage visibility has an exclusive end");

        const string segment = """
            storyboard 0
            shape "gate" kind="rect" width=100 height=100 clock="media-ms" {
                active from=0 until=2000
                scene3d {
                    camera "cam"
                    model "door" file="door.glb" animation="Open" {
                        track "progress" {
                            segment from=0 until=1000 start-value=0 end-value=1 ease="back-out" progress-until=0.75
                        }
                    }
                }
            }
            """;
        sampler = Compile(Parse(segment));
        check(At(.99).Value(1, 0) == 1 && At(1).Value(1, 0) == 1 && At(1.5).Value(1, 0) == 1,
            "Animation clamps easing overshoot inside the interval and at a trimmed segment end");

        const string placements = """
            storyboard 0
            fragment "pulse" clock="media-ms" duration=1000 {
                shape "light" kind="rect" width=400 height=300 {
                    active from=0 until=1000
                    material "surface" shader="glow.gdshader" {
                        track "u.power" { key at=0 value=0; key at=1000 value=1 }
                    }
                }
            }
            clip "a" use="pulse" at=0 { repeat count=2 period=1000 }
            clip "b" use="pulse" at=500
            """;
        sampler = Compile(Parse(placements));
        sampler.Sample(.75, draws);
        var first = draws[0].StageSample!;
        var second = draws[1].StageSample!;
        check(sampler.InitialStages.Select(s => s.Seconds).SequenceEqual([0, .5]) && !ReferenceEquals(first.Stage, second.Stage) &&
            first.Value(0, 0) == .75f && second.Value(0, 0) == .25f, "Overlapping placements have distinct materials");
        sampler.Sample(1, draws);
        check(ReferenceEquals(draws[0].StageSample!.Stage, first.Stage) && draws[0].StageSample!.LocalSeconds == 0 &&
            draws[0].StageSample!.Value(0, 0) == 0 && draws[1].StageSample!.Value(0, 0) == .5f,
            "Repeats reuse only their own stage and restart local time");
        foreach (var bad in new[]
        {
            Motion.Replace("value=1", "value=1.01"), Motion.Replace("at=\"4\"", "at=\"5\""),
            Motion.Replace("animation=\"Open\"", ""), Motion.Replace("progress", "speed"),
            Motion.Replace("camera \"lens\"", "camera \"extra\"; camera \"lens\""),
            Motion.Replace("camera", "box"), Motion.Replace("gate.glb", "../gate.glb"),
            Motion.Replace("camera", "mesh \"bad\" { triangle 0 1 2 }; camera"),
            placements.Replace("glow.gdshader", "glow.glsl"), placements.Replace("u.power", "u.uv_song_time"),
            placements.Replace("material", "base \"blend\" \"add\"; material"),
            placements.Replace("material", "material \"extra\" shader=\"test.gdshader\"; material")
        })
            check(StoryboardDocument.Parse(bad, "bad-stage.uvsb").Diagnostic != null, "Reject invalid stage: " + bad);
        var oversized = Parse(Motion.Replace("640", "4096").Replace("360", "4096"));
        check(StoryboardSampler.Compile(oversized, new Dictionary<string, StoryboardTextureSize>(), tempo)
            .Diagnostic?.Code == "UVSB002", "Oversized aggregate viewports rejected before allocation");
    }
}
