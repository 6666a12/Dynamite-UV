using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Sdk;
using Ease = DynamiteUniverse.Storyboard.Sdk.Ease;
using Frame = DynamiteUniverse.Storyboard.Sdk.Frame;
using Sequence = DynamiteUniverse.Storyboard.Sdk.Sequence;

namespace CoreTests;

internal static class StoryboardSdkTests
{
    private const string ChartId = "pulse";

    internal static void Run(Action<bool, string> check)
    {
        var scratch = Directory.CreateTempSubdirectory("du-storyboard-sdk-tests-").FullName;
        try
        {
            var root = BuildDirectories.PhysicalPath(scratch);
            ValuesAndContext(root, check);
            Binding(root, check);
            AssetsAndSequence(root, check);
            StageFiles(root, check);
            AuthoringHelpers(root, check);
            Videos(root, check);
            Hud(root, check);
            StudyParity(root, check);
            FailuresAndCleanup(root, check);
            CallbackFailures(root, check);
            SerializationBudgets(root, check);
            PhysicalDirectories(root, check);
        }
        finally { Directory.Delete(scratch, recursive: true); }
    }

    private static void StageFiles(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "stage-project");
        var shader = Path.Combine(project, "panel.gdshader");
        var tile = Path.Combine(project, "tile.png");
        const string code = "shader_type canvas_item; uniform sampler2D mask;";
        foreach (bool imageFirst in new[] { true, false })
        {
            File.WriteAllText(shader, code);
            File.WriteAllBytes(tile, PngHeader(8, 4));
            var target = Path.Combine(root, "stage-out-" + imageFirst);
            var result = StoryboardBuild.Run(new(project, target), (ctx, scene) =>
            {
                if (imageFirst) ctx.Assets.Register("tile", "tile.png");
                else ctx.Assets.RegisterStageFile("tile.png");
                File.WriteAllBytes(tile, PngHeader(1, 1));
                var image = ctx.Assets.Register("tile", "tile.png");
                scene.Media.Sprite("panel", image).Active(M(0), M(500))
                    .Material("panel.gdshader").Texture("mask", "tile.png");
                File.WriteAllText(shader, "modified");
            });
            check(result.Status == BuildStatus.Succeeded &&
                File.ReadAllText(Path.Combine(target, "assets", "panel.gdshader")) == code &&
                File.ReadAllBytes(Path.Combine(target, "assets", "tile.png")).SequenceEqual(PngHeader(8, 4)),
                "Stage and sprite reuse the first snapshot regardless of registration order");
        }
        foreach (var count in new[] { -1, 3 })
        {
            var target = Path.Combine(root, "failed-instances-" + count);
            var result = StoryboardBuild.Run(new(project, target), (_, scene) =>
            {
                var world = scene.Media.Rect("world", 32, 32).Active(M(0), M(500)).Scene3D();
                world.Camera("lens");
                world.DefineMesh("tri").Vertex(0,0,0,0,0,0,0,1).Vertex(1,0,0,1,0,0,0,1)
                    .Vertex(0,1,0,0,1,0,0,1).Triangle(0,1,2);
                try
                {
                    world.Instances("copy", "tri", count, (i, part) =>
                    {
                        if (i == 1) throw new InvalidOperationException("second instance failed");
                        part.Position(i, 0, 0);
                    });
                }
                catch (Exception e) when (e is StoryboardAuthoringException or InvalidOperationException) { }
            });
            check(result.Status == BuildStatus.Failed && !Directory.Exists(target) &&
                result.Diagnostics is [{ Phase: BuildPhase.Generate, Detail: var issue }] &&
                issue.ObjectId == (count < 0 ? "world" : "copy1") &&
                issue.Message.Contains(count < 0 ? "Negative instance count" : "second instance failed"),
                "Caught instance failure must block publication for count " + count);
        }
        File.WriteAllBytes(Path.Combine(project, "bad.glb"), [0, 1, 2]);
        File.WriteAllText(shader, "#include \"other.gdshaderinc\"");
        foreach (var file in new[] { "bad.glb", "missing.glb", "panel.gdshader" })
        {
            var target = Path.Combine(root, "bad-stage-" + file);
            var result = StoryboardBuild.Run(new(project, target), (ctx, _) => ctx.Assets.RegisterStageFile(file));
            check(result.Status == BuildStatus.Failed && !Directory.Exists(target), "Reject invalid stage input " + file);
        }
    }

    private static void ValuesAndContext(string root, Action<bool, string> check)
    {
        const long limit = 9_007_199_254_740_991L;
        check(default(MediaMs) == M(0) && default(MsDuration) == MsDuration.Of(0) &&
              default(BarTime) == B(0) && default(BarDuration) == BarDuration.Fraction(0, 5) &&
              default(BarTime).Denominator == 1 && default(BarDuration).Denominator == 1 &&
              M(60) + MsDuration.Of(125) == M(185), "UV SDK values: default zero and millisecond addition");
        var fiveQuarters = BarDuration.Fraction(10, 8);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            check(fiveQuarters is { WholeBars: 1, Numerator: 1, Denominator: 4 } &&
                  B(limit - 2, 4, 6) + fiveQuarters == B(limit - 1, 11, 12) &&
                  B(8, 2, 8).ToString() == "8+1/4" && B(limit, 1, limit).Bar == limit,
                "UV SDK values: exact reduced mixed fractions, chart-size limit and culture-independent spelling");
        }
        finally { CultureInfo.CurrentCulture = culture; }
        check(Throws<ArgumentException>(() => B(0, 0, 0)) &&
              Throws<ArgumentException>(() => B(0, 1, 1)) &&
              Throws<ArgumentException>(() => _ = B(limit) + BarDuration.Fraction(1, 1)) &&
              Throws<ArgumentException>(() => _ = M(86_400_000) + MsDuration.Of(1)),
            "UV SDK values: rejects invalid fractions and checked addition beyond public range");

        var project = MakeDirectory(root, "context-project");
        var result = StoryboardBuild.Run(new(project, Path.Combine(root, "context"), 0x123456789abcdef0UL), (ctx, scene) =>
        {
            var stream = ctx.Random.ForKey("lane:α");
            var first = stream.NextUnit();
            _ = ctx.Random.ForKey("unrelated").NextUnit();
            var second = stream.NextUnit();
            check(ctx.Chart is null && first == 8398930210502858 / 9007199254740992.0 &&
                  second == 3649522271145114 / 9007199254740992.0 &&
                  ctx.Random.ForKey("lane:α").NextUnit() == first &&
                  ctx.Random.ForKey("Lane:α").NextUnit() != first,
                "UV SDK context: no implicit chart and independently seeded UTF-8 streams match SHA-256 vectors");
            ctx.ThrowIfCancelled();
            scene.Bars.Rect("bars-without-binding", 1, 1).Active(B(0), B(1));
        });
        check(result is { Status: BuildStatus.Succeeded, Output: { Scope: OutputScope.AttachmentPreflight,
                  ScriptRelativePath: "scene.uvsb", ChartId: null, WorkingSet: null } },
            "UV SDK context: unbound attachment can author bar-clock data without a chart compilation");
    }

    private static void Binding(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "binding-project");
        var pack = NewPack(root, "binding-pack");
        var before = V2PackageLoader.LoadStrict(pack, ChartId).GameplayDigest;
        var destination = Path.Combine(root, "binding-output");
        var result = StoryboardBuild.Run(new(project, destination, Binding: new(pack, ChartId)), (ctx, scene) =>
        {
            var chart = ctx.Chart ?? throw new InvalidOperationException("Expected planned chart input");
            var notes = chart.NotesIn(B(0, 1, 4), B(1, 1, 4));
            check(chart.Id == ChartId && notes.Select(n => n.Id).SequenceEqual(["a-line", "b-hold", "z-mine", "m-tap"]) &&
                  notes[1] == new PlannedNote("b-hold", V2NoteType.Hold, Track.Left, B(0, 1, 4), B(0, 7, 8)) &&
                  notes[2].Type == V2NoteType.Mine && notes[2].EndTime == notes[2].Time &&
                  chart.NotesIn(B(1), B(1)).Count == 0,
                "UV SDK chart: half-open planned parent Note window, exact cross-track tie order and Hold tail");
            check(chart.BeatGrid(B(4, 1, 10), B(4, 1, 2), 2).SequenceEqual([B(4, 1, 8), B(4, 1, 4), B(4, 3, 8)]) &&
                  chart.BeatGrid(B(0), B(3_000)).Count == 12_000 && chart.BeatGrid(B(4), B(4)).Count == 0 &&
                  chart.BpmAt(B(4, 249, 1000)) == 120 && chart.BpmAt(B(4, 1, 4)) == 160,
                "UV SDK chart: anchored exact grid across BPM switch and 12,000-point boundary");
            check(chart.ToMediaMs(B(0), Rounding.Floor) == M(62) && chart.ToMediaMs(B(0), Rounding.Ceiling) == M(63) &&
                  chart.ToMediaMs(B(0), Rounding.NearestEven) == M(62) &&
                  chart.ToMediaMs(B(0, 1, 2000), Rounding.NearestEven) == M(64) &&
                  chart.ToMediaMs(B(4, 1, 2), Rounding.Floor) == M(8937),
                "UV SDK chart: exact signed audio mapping and both directions of nearest-even tie");
            foreach (var note in notes.Where(n => n.Type is not (V2NoteType.Mine or V2NoteType.BarLine)))
                scene.Bars.Ellipse(note.Id, 12, 8).Active(note.Time, note.Time + BarDuration.Fraction(1, 8));
        });
        check(result is { Status: BuildStatus.Succeeded, Output: { Scope: OutputScope.BoundChartPreflight,
                  ScriptRelativePath: "storyboard/scene.uvsb", ChartId: ChartId, WorkingSet: not null } },
            "UV SDK binding: successfully publishes the expected chart preflight and working set");
        if (result.Output is not null)
        {
            var after = V2PackageLoader.LoadStrict(destination, ChartId).GameplayDigest;
            var validated = StoryboardValidation.CheckPack(destination);
            check(after == before && !Directory.Exists(Path.Combine(pack, "storyboard")) &&
                  validated.IsValid && validated.Charts[0] is { ChartId: ChartId, Status: StoryboardChartCheckStatus.Valid } &&
                  validated.Charts[1] is { ChartId: "spare", Status: StoryboardChartCheckStatus.NotBound },
                "UV SDK binding: never mutates source, preserves Gameplay Digest and binds only the selected entry");
        }

        var beatOverflow = StoryboardBuild.Run(new(project, Path.Combine(root, "beat-overflow"), Binding: new(pack, ChartId)),
            (ctx, _) => ctx.Chart!.BeatGrid(B(0), B(3_000, 1, 4)));
        check(IsFailure(beatOverflow, BuildPhase.Generate, "UVSDK002") &&
              beatOverflow.Diagnostics[0].Detail.Message.Contains("12000 points", StringComparison.Ordinal),
            "UV SDK chart: BeatGrid still rejects 12,001 points independently of scene size");

        var invoked = false;
        StoryboardGenerator mark = (_, _) => invoked = true;
        var nestedProject = Path.Combine(project, "nested-output");
        var nestedPack = Path.Combine(pack, "nested-output");
        check(IsFailure(StoryboardBuild.Run(new(project, nestedProject), mark), BuildPhase.Input, "UVSDK001") &&
              IsFailure(StoryboardBuild.Run(new(project, nestedPack, Binding: new(pack, ChartId)), mark), BuildPhase.Input, "UVSDK001") &&
              !invoked && !Directory.Exists(nestedProject) && !Directory.Exists(nestedPack),
            "UV SDK binding: refuses output nested inside either protected input before invoking an author");
        check(IsFailure(StoryboardBuild.Run(new(project, Path.Combine(root, "wrong-case"), Binding: new(pack, "Pulse")), mark),
                  BuildPhase.Input, "UVSDK001") && !invoked,
            "UV SDK binding: case-sensitive chart ID rejects before invoking generator");
        var spare = Path.Combine(pack, "charts", "spare.json");
        File.WriteAllText(spare, "invalid chart JSON");
        var undeep = StoryboardBuild.Run(new(project, Path.Combine(root, "not-deep"), Binding: new(pack, ChartId)), mark);
        check(undeep.Status == BuildStatus.Succeeded && invoked,
            "UV SDK binding: does not deep-validate an unselected chart");
        invoked = false;
        File.Delete(spare);
        var missing = StoryboardBuild.Run(new(project, Path.Combine(root, "missing-spare"), Binding: new(pack, ChartId)), mark);
        check(IsFailure(missing, BuildPhase.Input, "UVSDK001") && !invoked &&
              missing.Diagnostics.Any(d => d.Detail.JsonPointer == "/charts/1/file"),
            "UV SDK binding: checks files for every declared entry and retains the v2 JSON pointer");
        Directory.CreateDirectory(spare);
        var directory = StoryboardBuild.Run(new(project, Path.Combine(root, "directory-spare"), Binding: new(pack, ChartId)), mark);
        check(IsFailure(directory, BuildPhase.Input, "UVSDK001") && !invoked &&
              directory.Diagnostics is [{ Detail: { SourceName: "meta.json", JsonPointer: "/charts/1/file" } }],
            "UV SDK binding: a directory in place of an unselected chart reports its declaring JSON field");
        if (result.Output is not null)
            check(IsFailure(StoryboardBuild.Run(new(project, Path.Combine(root, "already-attached"),
                      Binding: new(destination, ChartId)), mark), BuildPhase.Input, "UVSDK001") && !invoked,
                "UV SDK binding: rejects a package with an existing storyboard rather than merging it");
    }

    private static void AssetsAndSequence(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "asset-project");
        MakeDirectory(project, "art");
        var atlas = Path.Combine(project, "art", "atlas.png");
        var atlasBytes = PngHeader(8, 4);
        File.WriteAllBytes(Path.Combine(project, "art", "unused.png"), PngHeader(1, 1));
        File.WriteAllBytes(Path.Combine(project, "art", "spare.png"), PngHeader(4, 4));
        var pack = NewPack(root, "sequence-pack");
        // Authored transforms fit alone, but the true sprite size pushes the world beyond the pack limit.
        StoryboardGenerator oversized = (ctx, scene) => scene.Media.Group("outer").Scale(900_000, 900_000)
            .Group("inner").Scale(1_000_000, 1_000_000)
            .Sprite("oversized", ctx.Assets.Register("spare", "art/spare.png")).Active(M(0), M(10));
        var attachment = StoryboardBuild.Run(new(project, Path.Combine(root, "unbound-oversized")), oversized);
        var bound = StoryboardBuild.Run(new(project, Path.Combine(root, "bound-oversized"), Binding: new(pack, ChartId)), oversized);
        check(attachment is { Status: BuildStatus.Succeeded, Output.Scope: OutputScope.AttachmentPreflight } &&
              IsFailure(bound, BuildPhase.PackCheck, "UVSB054") &&
              !Directory.Exists(Path.Combine(root, "bound-oversized")),
            "UV SDK preflight scope: context-free attachment is not full texture-aware geometry compilation");

        var first = Build("sequence-first");
        var second = Build("sequence-second");
        if (!Require(first, "sequence-first", check, out var output) ||
            !Require(second, "sequence-second", check, out var repeatOutput)) return;
        var path = Path.Combine(output.RootDirectory, output.ScriptRelativePath);
        var bytes = File.ReadAllBytes(path);
        var text = Encoding.UTF8.GetString(bytes);
        check(bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(repeatOutput.RootDirectory, repeatOutput.ScriptRelativePath))) &&
              output.Assets.SequenceEqual(repeatOutput.Assets) && text.StartsWith("storyboard 0\n", StringComparison.Ordinal) &&
              text.EndsWith("}\n", StringComparison.Ordinal) && !text.Contains('\r') && !text.Contains("\n\n", StringComparison.Ordinal) &&
              !text.Contains(project, StringComparison.Ordinal),
            "UV SDK serialize: deterministic UTF-8 without BOM, LF and no author-project path");
        check(output.Assets.SequenceEqual([
                new OutputAsset("alias", "art/atlas.png", "assets/art/atlas.png"),
                new OutputAsset("atlas", "art/atlas.png", "assets/art/atlas.png"),
                new OutputAsset("spare", "art/spare.png", "assets/art/spare.png")]) &&
              Directory.GetFiles(Path.GetDirectoryName(path)!, "*.png", SearchOption.AllDirectories).Length == 2 &&
              File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(path)!, "assets/art/atlas.png")).SequenceEqual(atlasBytes),
            "UV SDK assets: aliases share original snapshot and physical copy; unused resources pruned except fragment dependencies");

        const string handwritten = """
            storyboard 0
            asset "atlas" file="assets/art/atlas.png"
            asset "alias" file="assets/art/atlas.png"
            region "left" asset="atlas" x=0 y=0 width=4 height=4
            region "right" asset="alias" x=4 y=0 width=4 height=4
            fragment "frames" clock="bar" duration="0+1/4" {
                sprite "signal" {
                    base "sampling" "nearest"
                    active from="0+1/32" until="0+1/4"
                    sequence mode="loop" { frame "left" duration-ms=125; frame "right" duration-ms=125 }
                }
            }
            clip "loop" use="frames" at="4+1/8" {
                repeat count=2 period="0+1/4"
            }
            """;
        var textures = new Dictionary<string, StoryboardTextureSize>
            { ["atlas"] = new(8, 4), ["alias"] = new(8, 4), ["spare"] = new(4, 4) };
        var times = new[] { 8.3125, 8.375, 8.5, 8.5625, 8.625, 8.75, 8.796875, 8.921875, 9.125 };
        Compare("atlas sequence", text, handwritten, Timeline(0.0625), textures, Samples(times, 8.25, 9.25), check);
        var sampler = StoryboardTests.Compile(StoryboardTests.Parse(text), textures, Timeline(0.0625));
        var items = new List<StoryboardDrawItem>();
        sampler.Sample(8.921875, items);
        var boundary = items is [{ Image.AssetId: "alias", Instance: { ClipId: "loop", RepeatIndex: 1 } }];
        sampler.Sample(8.375, items);
        check(boundary && items is [{ Image.AssetId: "atlas", Instance: { ClipId: "loop", RepeatIndex: 0 } }],
            "UV SDK sequence: media-ms frame clock resets with placed repeat and backward seek");

        BuildResult Build(string name)
        {
            File.WriteAllBytes(atlas, atlasBytes);
            return StoryboardBuild.Run(new(project, Path.Combine(root, name), Binding: new(pack, ChartId)), (ctx, scene) =>
            {
                var image = ctx.Assets.Register("atlas", "art/atlas.png");
                check(ReferenceEquals(image, ctx.Assets.Register("atlas", "art/atlas.png")) &&
                      ReferenceEquals(image, ctx.Assets.Image("atlas")) && ctx.Assets.Info(image) == new ImageInfo(8, 4),
                    "UV SDK assets: exact lookup, idempotent registration and metadata dimensions");
                File.WriteAllBytes(atlas, PngHeader(1, 1));
                var alias = ctx.Assets.Register("alias", "art/atlas.png");
                check(ctx.Assets.Info(alias) == new ImageInfo(8, 4), "UV SDK assets: snapshot is per physical path, taken once");
                _ = ctx.Assets.Register("unused", "art/unused.png");
                var spare = ctx.Assets.Register("spare", "art/spare.png");
                _ = scene.Region("discarded-crop", image, 0, 0, 1, 1);
                var left = scene.Region("left", image, 0, 0, 4, 4);
                var right = scene.Region("right", alias, 4, 0, 4, 4);
                var duration = BarDuration.Fraction(1, 4);
                Frame[] frames = [Frame.Of(left, MsDuration.Of(125)), Frame.Of(right, MsDuration.Of(125))];
                var sequence = Sequence.Loop(frames);
                Array.Reverse(frames);
                var fragment = scene.Bars.Fragment("frames", duration, body => body.AnimatedSprite("signal", sequence)
                    .Sampling(SamplingMode.Nearest).Active(B(0, 1, 32), B(0, 1, 4)));
                scene.Bars.Place("loop", fragment, B(4, 1, 8)).Repeat(2, duration);
                scene.Bars.Fragment("unplaced", duration, body => body.Sprite("signal", spare).Active(B(0), B(0, 1, 4)));
            });
        }
    }

    private static void AuthoringHelpers(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "author-helpers-project");
        File.WriteAllBytes(Path.Combine(project, "sheet.png"), PngHeader(8, 4));
        BuildResult Run(string name, StoryboardGenerator generate) =>
            StoryboardBuild.Run(new(project, Path.Combine(root, "author-helper-" + name)), generate);

        var loop = Run("loop", (ctx, scene) =>
        {
            var image = ctx.Assets.Register("image", "sheet.png");
            var sheet = scene.GridSequence("cells", image, new(1, 0, 1, 1, 3, 2, 1, 1), [4, 0, 4],
                SequenceMs.Fraction(1, 3), SequencePlayback.Loop);
            scene.Bars.AnimatedSprite("spark", sheet).Active(B(0), B(1));
        });
        if (loop.Output is { } output)
        {
            var uvsb = File.ReadAllText(Path.Combine(output.RootDirectory, output.ScriptRelativePath));
            check(uvsb.Contains("sequence mode=\"loop\"", StringComparison.Ordinal) &&
                  uvsb.Contains("region \"cells:4\" asset=\"image\" x=3 y=2 width=1 height=1", StringComparison.Ordinal) &&
                  uvsb.Split('\n', StringSplitOptions.TrimEntries).Where(line => line.StartsWith("frame ", StringComparison.Ordinal))
                      .SequenceEqual(["frame \"cells:4\" duration-ms=\"1/3\"", "frame \"cells:0\" duration-ms=\"1/3\"", "frame \"cells:4\" duration-ms=\"1/3\""]) &&
                  !uvsb.Contains("cells:5", StringComparison.Ordinal),
                "UV SDK helpers: nonlinear fractional loop reuses a region and omits unselected cells");
        }
        else check(false, $"UV SDK helpers: grid loop did not build: {string.Join("; ", loop.Diagnostics)}");

        void FailsGrid(string name, GridSheet grid, int[] indices, SequenceMs duration, string text, string file = "sheet.png")
        {
            var result = Run(name, (ctx, scene) =>
            {
                var image = ctx.Assets.Register("image", file);
                try { _ = scene.GridSequence("cells", image, grid, indices, duration, SequencePlayback.Loop); }
                catch (StoryboardAuthoringException) { }
            });
            check(IsFailure(result, BuildPhase.Generate, "UVSDK002") &&
                result.Diagnostics[0].Detail.Message.Contains(text, StringComparison.Ordinal),
                $"UV SDK helpers: grid failure cannot publish ({name})");
        }
        var one = new GridSheet(0, 0, 1, 1, 1, 1);
        FailsGrid("index", one, [0, 1], SequenceMs.Of(1), "index 1 is out of range");
        FailsGrid("negative-index", one, [-1], SequenceMs.Of(1), "index -1 is out of range");
        FailsGrid("bounds", one with { Rows = int.MaxValue, GapY = int.MaxValue }, [0], SequenceMs.Of(1), "does not fit");
        FailsGrid("empty", one, [], SequenceMs.Of(1), "at least one cell");
        FailsGrid("duration", one, [0, 0, 0], SequenceMs.Fraction(86_400_001, 3), "duration limit exceeded");

        var largeGrid = one with { Columns = 512, Rows = 512 };
        File.WriteAllBytes(Path.Combine(project, "large-sheet.png"), PngHeader(512, 512));
        var tinyMs = SequenceMs.Fraction(1, 1000);
        FailsGrid("frame-budget", one, new int[262_145], tinyMs, "262144 frame entries");
        FailsGrid("crop-budget", largeGrid, Enumerable.Range(0, 250_001).ToArray(), tinyMs, "250000 distinct cells", "large-sheet.png");
        var repeated = Run("repeated-grid-boundary", (ctx, scene) =>
        {
            var image = ctx.Assets.Register("image", "large-sheet.png");
            var seq = scene.GridSequence("cells", image, largeGrid, new int[262_144], tinyMs, SequencePlayback.OnceHold);
            check(seq.Frames.Count == 262_144 && ReferenceEquals(seq.Frames[0], seq.Frames[^1]),
                "UV SDK helpers: repeated indices count as frames but refer to only one crop");
        });
        check(repeated.Status == BuildStatus.Succeeded, "UV SDK helpers: inclusive frame boundary with one distinct cell");

        using var stop = new CancellationTokenSource();
        var stoppedInFrameCheck = false;
        var cancelled = StoryboardBuild.Run(new(project, Path.Combine(root, "grid-cancel")), (ctx, scene) =>
        {
            var image = ctx.Assets.Register("image", "sheet.png");
            var seq = scene.GridSequence("cells", image, one, new int[4096], tinyMs, SequencePlayback.Loop);
            stop.Cancel();
            // Call the frame walk directly; a check only at callback exit or in Region is not enough.
            try { scene.CheckSequence(seq, "repeat", null); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { stoppedInFrameCheck = true; throw; }
        }, stop.Token);
        check(stoppedInFrameCheck && cancelled is { Status: BuildStatus.Cancelled, Output: null },
            "UV SDK helpers: cancellation interrupts a repeated-cell sequence walk without publishing");

        var quarter = BarDuration.Fraction(1, 4);
        var duplicate = Run("duplicate", (_, scene) =>
        {
            var mark = scene.Bars.Fragment("mark", quarter, body => body.Rect("box", 2, 2).Active(B(0), B(0, 1, 4)));
            try { scene.Bars.PlaceAnchors("same", mark, [PlacementAnchor.Beat(B(1, 1, 4)), PlacementAnchor.Beat(B(1, 2, 8))]); }
            catch (StoryboardAuthoringException) { }
        });
        check(IsFailure(duplicate, BuildPhase.Generate, "UVSDK002") && duplicate.Diagnostics[0].Detail.ObjectId == "same:1+1/4",
            "UV SDK helpers: duplicate reduced beat key reports the ordinary placement ID and fails the build");

        var failingIterator = Run("iterator", (_, scene) =>
        {
            var mark = scene.Media.Fragment("mark", MsDuration.Of(10), body => body.Rect("box", 2, 2).Active(M(0), M(10)));
            try { scene.Media.PlaceAnchors("batch", mark, FailingAnchors()); }
            catch (InvalidOperationException) { }
        });
        check(IsFailure(failingIterator, BuildPhase.Generate, "UVSDK003") &&
              failingIterator.Diagnostics[0].Detail.Message.Contains("iterator failed", StringComparison.Ordinal),
            "UV SDK helpers: a caught lazy anchor producer exception cannot publish a partial batch");

        var tooMany = Run("anchor-budget", (_, scene) =>
        {
            var mark = scene.Media.Fragment("mark", MsDuration.Of(10), body => body.Rect("box", 2, 2).Active(M(0), M(10)));
            try { scene.Media.PlaceAnchors("batch", mark, Anchors(4097, throwOnExhaustion: true)); }
            catch (StoryboardAuthoringException) { }
        });
        check(IsFailure(tooMany, BuildPhase.Generate, "UVSDK002") &&
              tooMany.Diagnostics[0].Detail.Message.Contains("Total clip repetition limit exceeded", StringComparison.Ordinal),
            "UV SDK helpers: one oversized lazy batch stops at item 4097, even if the author catches the error");
        var atLimit = Run("anchor-boundary", (_, scene) =>
        {
            var mark = scene.Media.Fragment("mark", MsDuration.Of(10), body => body.Rect("box", 2, 2).Active(M(0), M(10)));
            scene.Media.PlaceAnchors("batch", mark, Anchors(4096));
        });
        check(atLimit.Status == BuildStatus.Succeeded, "UV SDK helpers: exactly 4096 anchor placements remain valid");
        var combined = Run("anchor-combined-budget", (_, scene) =>
        {
            var mark = scene.Media.Fragment("mark", MsDuration.Of(10), body => body.Rect("box", 2, 2).Active(M(0), M(10)));
            scene.Media.Place("ordinary", mark, M(0)).Repeat(4096, MsDuration.Of(10));
            scene.Media.PlaceAnchors("batch", mark, Anchors(1));
        });
        check(IsFailure(combined, BuildPhase.SourceCheck, "UVSB002") &&
              combined.Diagnostics[0].Detail.Message.Contains("Total clip repetition limit exceeded", StringComparison.Ordinal),
            "UV SDK helpers: ordinary repeats and a valid batch still share the aggregate decoder budget");

        static IEnumerable<PlacementAnchor<MediaMs>> Anchors(int count, bool throwOnExhaustion = false)
        {
            for (var i = 0; i < count; i++) yield return new(i.ToString(CultureInfo.InvariantCulture), M(i * 10));
            if (throwOnExhaustion) throw new InvalidOperationException("advanced past anchor 4097");
        }

        static IEnumerable<PlacementAnchor<MediaMs>> FailingAnchors()
        {
            yield return new("first", M(100));
            throw new InvalidOperationException("iterator failed");
        }
    }

    private static void Videos(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "video-project");
        var art = MakeDirectory(project, "Art");
        var movie = Path.Combine(art, "movie.MP4");
        var fixture = VideoFixture();
        File.WriteAllBytes(Path.Combine(art, "still.png"), PngHeader(2, 2));
        File.WriteAllBytes(Path.Combine(art, "unused.mp4"), fixture);
        File.WriteAllText(Path.Combine(art, "invalid.mp4"), "not an MP4");
        var pack = NewPack(root, "sdk-video-pack");
        VideoRef? old = null;
        var bound = Build("sdk-video-bound", new(pack, ChartId));
        var attachment = Build("sdk-video-attachment");
        if (Require(bound, "bound video", check, out var boundOutput) &&
            Require(attachment, "unbound video", check, out var attachmentOutput))
        {
            var script = Path.Combine(boundOutput.RootDirectory, boundOutput.ScriptRelativePath);
            var story = Path.GetDirectoryName(script)!;
            var text = File.ReadAllText(script);
            var document = StoryboardValidation.CheckSource(script).Value;
            check(document is { VideoAssets.Count: 2, VideoClips.Count: 2, Assets.Count: 1, Regions.Count: 1 } &&
                  document.Assets.ContainsKey("shared") && document.VideoAssets.ContainsKey("shared") &&
                  document.Regions.ContainsKey("crop") && document.VideoAssets.ContainsKey("crop") &&
                  document.VideoClips.SequenceEqual([new("shared", "shared", 1000, 1500, 500), new("later", "crop", 1500, 2100, 0)]) &&
                  text.Contains("video-asset \"shared\" file=\"assets/Art/movie.MP4\"\n", StringComparison.Ordinal) &&
                  text.Contains("video \"shared\" use=\"shared\" at=1000 until=1500 source-in=500\n", StringComparison.Ordinal) &&
                  text.Contains("video \"later\" use=\"crop\" at=1500 until=2100\n", StringComparison.Ordinal),
                 "UV SDK video: real UVSB declarations, independent image IDs, exact source-in, adjacent cues and canonical order");
            check(boundOutput.Assets.SequenceEqual([
                      new("crop", "Art/movie.MP4", "assets/Art/movie.MP4"),
                      new("shared", "Art/still.png", "assets/Art/still.png"),
                      new("shared", "Art/movie.MP4", "assets/Art/movie.MP4")]) &&
                  boundOutput.Assets.SequenceEqual(attachmentOutput.Assets) &&
                  Directory.GetFiles(story, "*", SearchOption.AllDirectories).Count(file => Path.GetExtension(file).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) == 1 &&
                  File.ReadAllBytes(Path.Combine(story, "assets/Art/movie.MP4")).SequenceEqual(fixture) &&
                  text == File.ReadAllText(Path.Combine(attachmentOutput.RootDirectory, attachmentOutput.ScriptRelativePath)),
                 "UV SDK video: deduplicates snapshot paths, preserves bytes after source mutation, and drops unused registrations");
            var checkedPack = StoryboardValidation.CheckPack(boundOutput.RootDirectory);
            check(checkedPack.IsValid && checkedPack.Charts[0] is { Status: StoryboardChartCheckStatus.Valid, WorkingSet.PeakSlots: 1 } &&
                  checkedPack.Charts[1].Status == StoryboardChartCheckStatus.NotBound &&
                  File.ReadAllBytes(Path.Combine(pack, "meta.json")).SequenceEqual(File.ReadAllBytes(Path.Combine(boundOutput.RootDirectory, "meta.json"))) &&
                  StoryboardAttachmentIndex.Decode(File.ReadAllBytes(Path.Combine(story, "index.json"))) is { Count: 1 } index && index[ChartId] == "scene.uvsb",
                 "UV SDK video: legacy bound output is still checkable and video does not consume a PNG slot");
        }

        File.WriteAllBytes(movie, fixture);
        RejectRegistration("bad-extension", "Art/still.png");
        RejectRegistration("traversal", "Art/../movie.MP4");
        RejectRegistration("absent", "Art/absent.mp4");
        RejectRegistration("invalid-unused", "Art/invalid.mp4");
        Reject("asset-conflict", (ctx, _) =>
        {
            ctx.Assets.RegisterVideo("same", "Art/movie.MP4");
            ctx.Assets.RegisterVideo("same", "Art/unused.mp4");
        }, "same");
        Reject("case-collision", (ctx, _) =>
        {
            ctx.Assets.Register("still", "Art/still.png");
            ctx.Assets.RegisterVideo("case", "art/movie.MP4");
        }, "case");
        Reject("foreign-handle", (_, scene) => scene.Video("foreign", old!, M(0), M(1)), "foreign");
        Reject("foreign-info", (ctx, _) => ctx.Assets.Info(old!), null);
        Reject("empty", (ctx, scene) => scene.Video("empty", Register(ctx), M(10), M(10)), "empty");
        Reject("source-overrun", (ctx, scene) => scene.Video("overrun", Register(ctx), M(0), M(501), sourceIn: M(500)), "overrun");
        Reject("scene-conflict", (ctx, scene) =>
        {
            scene.Video("conflict", Register(ctx), M(0), M(100));
            scene.Bars.Group("group").Rect("conflict", 2, 2);
        }, "conflict");
        Reject("overlap", (ctx, scene) =>
        {
            var clip = Register(ctx);
            scene.Video("late", clip, M(99), M(200));
            scene.Video("early", clip, M(0), M(100));
        }, "late", BuildPhase.SourceCheck, "UVSB070");
        var silentOutro = StoryboardBuild.Run(new(project, Path.Combine(root, "video-silent-outro"), Binding: new(pack, ChartId)),
            (ctx, scene) => scene.Video("past-audio", Register(ctx), M(13_001), M(14_001)));
        check(silentOutro.Status == BuildStatus.Succeeded, "UV SDK video: pack-bound video can outlast silent audio");

        StoryboardGenerator Limits(int assetCount, int clipCount) => (ctx, scene) =>
        {
            var videos = Enumerable.Range(0, assetCount)
                .Select(i => ctx.Assets.RegisterVideo(FormattableString.Invariant($"asset-{i}"), "Art/movie.MP4")).ToArray();
            var png = ctx.Assets.Register("asset-0", "Art/still.png");
            scene.Media.Sprite("png", png).Active(M(0), M(10));
            for (var i = 0; i < clipCount; i++)
                scene.Video(FormattableString.Invariant($"clip-{i}"), videos[i % videos.Length], M(i), M(i + 1));
        };
        var max = StoryboardBuild.Run(new(project, Path.Combine(root, "video-budget-max")), Limits(64, 512));
        check(max is { Status: BuildStatus.Succeeded, Output.Assets.Count: 65 }, "UV SDK video: accepts 64 video assets and 512 cues alongside PNGs");
        Reject("asset-limit", Limits(65, 1), "asset-64");
        Reject("clip-limit", Limits(1, 513), "clip-512");

        using var canceled = new CancellationTokenSource();
        var before = Directory.GetFileSystemEntries(root).Order(StringComparer.Ordinal).ToArray();
        var cancelled = StoryboardBuild.Run(new(project, Path.Combine(root, "video-cancelled")), (ctx, _) =>
        {
            Register(ctx);
            canceled.Cancel();
        }, canceled.Token);
        check(cancelled is { Status: BuildStatus.Cancelled, Output: null } &&
              before.SequenceEqual(Directory.GetFileSystemEntries(root).Order(StringComparer.Ordinal)),
             "UV SDK video: cancellation prevents publication and removes private snapshots");

        BuildResult Build(string name, ChartBinding? binding = null)
        {
            File.WriteAllBytes(movie, fixture);
            return StoryboardBuild.Run(new(project, Path.Combine(root, name), Binding: binding), (ctx, scene) =>
            {
                var image = ctx.Assets.Register("shared", "Art/still.png");
                var region = scene.Region("crop", image, 0, 0, 1, 1);
                var reel = Register(ctx);
                old = reel;
                check(ReferenceEquals(reel, Register(ctx)) && ctx.Assets.Info(reel) == new VideoInfo(StoryboardVideoCodec.H264, 16, 16, 4, 1, 4),
                    "UV SDK video: exact idempotence and metadata-only info");
                File.WriteAllText(movie, "replaced after snapshot");
                var alias = ctx.Assets.RegisterVideo("crop", "Art/movie.MP4");
                ctx.Assets.RegisterVideo("unused-file", "Art/unused.mp4");
                ctx.Assets.RegisterVideo("unused-alias", "Art/movie.MP4");
                scene.Video("later", alias, M(1500), M(2100));
                scene.Video("shared", reel, M(1000), M(1500), sourceIn: M(500));
                scene.Media.Sprite("still", region).Active(M(0), M(2000));
            });
        }

        static VideoRef Register(BuildContext ctx) => ctx.Assets.RegisterVideo("shared", "Art/movie.MP4");
        void RejectRegistration(string label, string path) => Reject(label, (ctx, _) => ctx.Assets.RegisterVideo(label, path), label);
        void Reject(string label, StoryboardGenerator generate, string? objectId, BuildPhase phase = BuildPhase.Generate,
            string code = "UVSDK002", ChartBinding? binding = null)
        {
            var destination = Path.Combine(root, "video-" + label);
            var result = StoryboardBuild.Run(new(project, destination, Binding: binding), generate);
            check(IsFailure(result, phase, code) && result.Diagnostics.Any(d => d.Detail.ObjectId == objectId) && !Directory.Exists(destination),
                $"UV SDK video: rejects {label} without publishing ({string.Join(", ", result.Diagnostics.Select(d => d.Detail))})");
        }
    }

    // Synthetic container metadata only; the four sample bytes are not a decodable bitstream.
    private static byte[] VideoFixture()
    {
        var ftyp = Box("ftyp", "isom"u8.ToArray(), U32(0), "mp42"u8.ToArray());
        var movieHeader = new byte[100];
        Put(movieHeader, 12, 1000); Put(movieHeader, 16, 1000);
        Put(movieHeader, 36, 0x10000); Put(movieHeader, 52, 0x10000); Put(movieHeader, 68, 0x40000000);
        var trackHeader = new byte[84];
        Put(trackHeader, 0, 3); Put(trackHeader, 12, 1); Put(trackHeader, 20, 1000);
        Put(trackHeader, 40, 0x10000); Put(trackHeader, 56, 0x10000); Put(trackHeader, 72, 0x40000000);
        Put(trackHeader, 76, 16 << 16); Put(trackHeader, 80, 16 << 16);
        var visual = new byte[78];
        BinaryPrimitives.WriteUInt16BigEndian(visual.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16BigEndian(visual.AsSpan(24), 16);
        BinaryPrimitives.WriteUInt16BigEndian(visual.AsSpan(26), 16);
        var dataRef = Box("dinf", Box("dref", U32(0, 1), Box("url ", U32(1))));
        var sampleTable = Box("stbl",
            Box("stsd", U32(0, 1), Box("avc1", visual, Box("avcC", Convert.FromHexString("0142001EFFE100016701000168")))),
            Box("stts", U32(0, 1, 4, 250)), Box("stsz", U32(0, 1, 4)), Box("stsc", U32(0, 1, 1, 4, 1)),
            Box("stco", U32(0, 1, (uint)ftyp.Length + 8)));
        var media = Box("mdia", Box("mdhd", U32(0, 0, 0, 1000, 1000, 0)),
            Box("hdlr", U32(0, 0), "vide"u8.ToArray(), new byte[13]),
            Box("minf", Box("vmhd", U32(1, 0, 0)), dataRef, sampleTable));
        // A legal padding box forces the snapshot copy to loop across multiple chunks.
        return [.. ftyp, .. Box("mdat", new byte[4]), .. Box("moov", Box("mvhd", movieHeader), Box("trak", Box("tkhd", trackHeader), media)),
            .. Box("free", new byte[256 * 1024])];

        static byte[] Box(string type, params byte[][] items) =>
            [.. U32((uint)items.Sum(item => item.Length) + 8), .. Encoding.ASCII.GetBytes(type), .. items.SelectMany(item => item)];
        static byte[] U32(params uint[] values)
        {
            var bytes = new byte[4 * values.Length];
            for (var i = 0; i < values.Length; i++) Put(bytes, 4 * i, values[i]);
            return bytes;
        }
        static void Put(byte[] bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), value);
    }

    private static void Hud(string root, Action<bool, string> check)
    {
        var project = BuildDirectories.PhysicalPath(AuthorSourceDirectory());
        var pack = NewPack(root, "sdk-hud-pack");
        var binding = new ChartBinding(pack, ChartId);
        const StoryboardHudTarget Stats = StoryboardHudTarget.JudgmentStats;
        const string StatsName = "judgment-stats";
        const string shape = "storyboard 0\nshape \"judgment-stats\" kind=\"rect\" width=2 height=3 clock=\"media-ms\" {\n" +
                             "    active from=0 until=100\n}\n";
        const string windows = """
            hud "bleed-health" clock="bar" {
                active from="0+1/4" until="1"
                track "tint" {
                    key at="0+1/4" value="#010203" ease="step"
                    key at="1" value="#FF8000"
                }
            }
            hud "judgment-stats" clock="media-ms" {
                active from=0 until=125
                base "opacity" 0.75
                base "tint" "#ABCDEF"
                track "opacity" {
                    key at=25 value=0.25 ease="custom" custom-expr="t*t"
                    key at=125 value=1
                }
                track "tint" {
                    key at=25 value="#0F0A05" ease="cubic-out"
                    key at=125 value="#010002"
                }
            }
            hud "judgment-stats" clock="media-ms" {
                active from=500 until=600
                base "opacity" 0.5
            }
            hud "judgment-stats" clock="bar" {
                active from="0+1/32" until="0+1/8"
                base "tint" "#00FF10"
            }
            """;
        var first = Run("canonical-unbound", (_, scene) => Author(scene, reverse: false));
        var second = Run("canonical-bound", (_, scene) => Author(scene, reverse: true), binding);
        if (Require(first, "HUD attachment", check, out var unbound) &&
            Require(second, "HUD bound", check, out var bound))
        {
            var a = File.ReadAllBytes(Path.Combine(unbound.RootDirectory, unbound.ScriptRelativePath));
            var b = File.ReadAllBytes(Path.Combine(bound.RootDirectory, bound.ScriptRelativePath));
            var validated = StoryboardValidation.CheckPack(bound.RootDirectory);
            var expected = shape + windows.ReplaceLineEndings("\n") + "\n";
            check(a.SequenceEqual(Encoding.UTF8.GetBytes(expected)),
                "UV SDK HUD: canonical dual-clock UVSB uses UTF-8 and LF");
            check(a.SequenceEqual(b), "UV SDK HUD: script bytes are identical across authoring order and scope");
            check(unbound is { Scope: OutputScope.AttachmentPreflight, Assets.Count: 0 } &&
                  bound is { Scope: OutputScope.BoundChartPreflight, Assets.Count: 0 } && validated.IsValid &&
                  validated.Charts[0] is { ChartId: ChartId, Status: StoryboardChartCheckStatus.Valid } &&
                  !Directory.Exists(Path.Combine(pack, "storyboard")),
                "UV SDK HUD: touching mixed-clock windows bind without assets");

            var sampler = StoryboardTests.Compile(StoryboardTests.Parse(Encoding.UTF8.GetString(a)), null, Timeline(0.0625));
            var later = sampler.SampleHud(Stats, 0.5);
            var tween = sampler.SampleHud(Stats, 0.075);
            var barStart = sampler.SampleHud(Stats, 0.125);
            var beforeFirstKey = sampler.SampleHud(Stats, 0.01);
            check(later == new StoryboardHudStyle(0.5f, null) && Math.Abs(tween.Opacity - 0.4375f) < .00001f &&
                  tween.Tint is not null && barStart is { Opacity: 1, Tint.Y: 1 } &&
                  beforeFirstKey is { Opacity: 0.75f, Tint: not null } &&
                  sampler.SampleHud(Stats, 0.3125) == new StoryboardHudStyle(1, null),
                "UV SDK HUD: generated base and eased tracks sample independently across half-open windows and backward seeks");
        }
        var ordinary = Run("ordinary-output", (_, scene) => AddShape(scene));
        if (Require(ordinary, "no HUD", check, out var ordinaryOutput))
            check(File.ReadAllBytes(Path.Combine(ordinaryOutput.RootDirectory, ordinaryOutput.ScriptRelativePath))
                    .SequenceEqual(Encoding.UTF8.GetBytes(shape)),
                "UV SDK HUD: no declarations leave non-HUD script bytes unchanged");

        Reject("unknown-target", (_, scene) => scene.Hud((StoryboardHudTarget)99, M(0), M(1)).Opacity(1), id: null);
        Reject("empty-window", (_, scene) => scene.Hud(Stats, M(10), M(10)).Opacity(1));
        Reject("reversed-window", (_, scene) => scene.Hud(Stats, B(1), B(0)).Tint(new(0, 0, 0)));
        Reject("missing-property", (_, scene) => scene.Hud(Stats, M(0), M(10)), BuildPhase.Serialize, "UVSDK004");
        Reject("invalid-base-opacity", (_, scene) => scene.Hud(Stats, M(0), M(10)).Opacity(double.NaN));
        Reject("invalid-key-opacity", (_, scene) => scene.Hud(Stats, M(0), M(10)).TrackOpacity(t => t.Key(M(0), 1.01)));
        Reject("duplicate-base", (_, scene) =>
        {
            var hud = scene.Hud(Stats, M(0), M(10)).Opacity(0.5);
            try { hud.Opacity(1); }
            catch (StoryboardAuthoringException) { }
        }, related: true);
        Reject("duplicate-track", (_, scene) =>
        {
            var hud = scene.Hud(Stats, B(0), B(1)).TrackTint(t => t.Key(B(0), new(0, 0, 0)));
            hud.TrackTint(t => t.Key(B(1), new(255, 255, 255)));
        }, related: true);
        Reject("unordered-key", (_, scene) => scene.Hud(Stats, B(0), B(1))
            .TrackOpacity(t => t.Key(B(0, 2, 4), 0.5).Key(B(0, 1, 2), 1)));
        Reject("empty-track", (_, scene) => scene.Hud(Stats, M(0), M(10)).TrackTint(_ => { }), BuildPhase.Serialize, "UVSDK004");
        Reject("last-key-ease", (_, scene) => scene.Hud(Stats, M(0), M(10))
            .TrackOpacity(t => t.Key(M(5), 1, Ease.Linear)), BuildPhase.Serialize, "UVSDK004");
        Reject("out-of-window-key", (_, scene) =>
        {
            var hud = scene.Hud(Stats, M(10), M(20));
            hud.TrackTint(t => t.Key(M(21), new(0, 0, 0)));
        }, BuildPhase.Serialize, "UVSDK004", related: true);
        var enteredAsync = false;
        Reject("async-callback", (_, scene) =>
        {
            var hud = scene.Hud(Stats, M(0), M(10));
            try { hud.TrackOpacity(async t => { enteredAsync = true; await Task.Yield(); t.Key(M(0), 1); }); }
            catch (StoryboardAuthoringException) { }
        });
        check(!enteredAsync, "UV SDK HUD: async track callback is rejected before invocation, even if caught");
        Reject("same-clock-overlap", (_, scene) =>
        {
            scene.Hud(Stats, M(99), M(120)).Tint(new(255, 0, 0));
            scene.Hud(Stats, M(0), M(100)).Opacity(0.5);
        }, BuildPhase.SourceCheck, "UVSB080");

        var unboundOverlap = Run("unbound-mixed-overlap", MixedOverlap);
        check(unboundOverlap is { Status: BuildStatus.Succeeded, Output.Scope: OutputScope.AttachmentPreflight },
            "UV SDK HUD: attachment preflight defers mixed-clock overlap until chart binding");
        Reject("bound-mixed-overlap", MixedOverlap, BuildPhase.PackCheck, "UVSB080", binding: binding);

        void Author(SceneBuilder scene, bool reverse)
        {
            AddShape(scene);
            Action[] declare =
            [
                () => scene.Hud(StoryboardHudTarget.BleedHealth, B(0, 2, 8), B(1)).TrackTint(t =>
                    t.Key(B(0, 1, 4), new(1, 2, 3), Ease.Step).Key(B(1), new(255, 128, 0))),
                () => scene.Hud(Stats, B(0, 1, 32), B(0, 1, 8)).Tint(new(0, 255, 16)),
                () => scene.Hud(Stats, M(500), M(600)).Opacity(0.5),
                () => scene.Hud(Stats, M(0), M(125)).Tint(new(171, 205, 239)).Opacity(0.75)
                    .TrackTint(t => t.Key(M(25), new(15, 10, 5), Ease.CubicOut).Key(M(125), new(1, 0, 2)))
                    .TrackOpacity(t => t.Key(M(25), 0.25, Ease.Custom("t*t")).Key(M(125), 1))
            ];
            foreach (var emit in reverse ? declare.Reverse() : declare) emit();
        }

        static void AddShape(SceneBuilder scene) => scene.Media.Rect(StatsName, 2, 3).Active(M(0), M(100));

        static void MixedOverlap(BuildContext _, SceneBuilder scene)
        {
            scene.Hud(Stats, M(0), M(126)).Opacity(0.25);
            // B(0+1/32) begins at 125ms for this chart (62.5ms offset plus 62.5ms).
            scene.Hud(Stats, B(0, 1, 32), B(0, 1, 8)).Tint(new(255, 0, 0));
        }

        BuildResult Run(string label, StoryboardGenerator generate, ChartBinding? chart = null) =>
            StoryboardBuild.Run(new(project, Path.Combine(root, "sdk-hud-" + label), Binding: chart), generate);

        void Reject(string label, StoryboardGenerator generate, BuildPhase phase = BuildPhase.Generate,
            string code = "UVSDK002", string? id = StatsName, bool related = false, ChartBinding? binding = null)
        {
            var result = Run(label, generate, binding);
            check(IsFailure(result, phase, code) && result.Diagnostics is [{ AuthorCall: { Line: > 0 } call } diagnostic] &&
                  diagnostic.Detail.ObjectId == id && !Path.IsPathRooted(call.File) &&
                  (!related || diagnostic.RelatedAuthorCall is { Line: > 0 } other && other.Line != call.Line) &&
                  !Directory.Exists(Path.Combine(root, "sdk-hud-" + label)),
                $"UV SDK HUD: rejects {label} with author provenance and no output ({string.Join(", ", result.Diagnostics.Select(d => d.Detail))})");
        }
    }

    private static void StudyParity(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "study-project");
        // Metadata only: no decoding or visual acceptance is implied by sampling either study.
        File.WriteAllBytes(Path.Combine(project, "graticule.png"), PngHeader(520, 360));
        var pack = NewPack(root, "study-pack", 0.6);
        var timeline = Timeline(0.6);
        string? Reconstruct(string name, StoryboardGenerator generate)
        {
            var result = StoryboardBuild.Run(new(project, Path.Combine(root, name), Binding: new(pack, ChartId)), generate);
            return Require(result, name, check, out var output)
                ? File.ReadAllText(Path.Combine(output.RootDirectory, output.ScriptRelativePath)) : null;
        }

        var cross = Reconstruct("cross-bpm-easing", (_, scene) =>
        {
            StudyBackdrop(scene);
            var start = B(3, 3, 4);
            var finish = B(4, 3, 4);
            var until = B(5, 1, 4);
            var overshoot = Ease.Custom("t + 3*t*(1-t)");
            scene.Bars.Ellipse("target", 88, 62).Active(start, until).Position(610, 440).Tint(new(39, 70, 83));
            scene.Bars.Rect("comet", 74, 36, order: 1).Active(start, until)
                .Path(path => path.Start(start, new(410, 440))
                    .CubicTo(finish, new(610, 440), new(450, 400), new(550, 480), overshoot))
                .Rotate(start, finish, 0, 75, Ease.BackOut)
                .Fade(start, finish, .4, 1, overshoot)
                .TintTo(start, finish, new(255, 128, 64), new(70, 235, 255), overshoot);
        });
        if (cross is not null)
            Compare("Motion Study cross-BPM easing", cross, ReadStudy("motion", "cross-bpm-easing"), timeline, null,
                Samples([8.1, 9.1, 9.85, 10.6], 8, 11), check);

        var window = Reconstruct("animated-window", (ctx, scene) =>
        {
            StudyBackdrop(scene);
            var image = ctx.Assets.Register("graticule", "graticule.png");
            var frame = scene.Media.Group("outer-frame").Position(1440, 315).Rotation(24);
            frame.Rect("frame-rim", 444, 188).Active(M(3000), M(12500)).Tint(new(57, 84, 106));
            frame.Rect("frame-inset", 436, 180, order: 1).Active(M(3000), M(12500)).Tint(new(24, 34, 48));
            var fixedClip = frame.Group("fixed-clip", order: 2);
            _ = fixedClip.ClipRect(-218, -90, 436, 180);
            var moving = fixedClip.Group("moving-clip").Rotation(-39);
            moving.ClipRect(-210, -110, 0, 220)
                .Track(ClipProps.X, t => t.Key(M(5200), -210, Ease.SineInOut).Key(M(7000), -70, Ease.Step)
                    .Key(M(10000), -70, Ease.ExpoInOut).Key(M(11200), -180))
                .Track(ClipProps.Y, t => t.Key(M(5500), -110, Ease.QuartInOut).Key(M(7200), -46, Ease.Step)
                    .Key(M(10000), -46, Ease.CircOut).Key(M(11200), -95))
                .Track(ClipProps.Width, t => t.Key(M(4000), 0, Ease.CubicOut).Key(M(5500), 420, Ease.Step)
                    .Key(M(11000), 420, Ease.CubicIn).Key(M(12000), 0))
                .Track(ClipProps.Height, t => t.Key(M(7200), 220, Ease.QuintInOut).Key(M(8000), 0, Ease.Step)
                    .Key(M(9000), 0, Ease.BounceOut).Key(M(10000), 220));
            moving.Sprite("static-graticule", image).Active(M(3000), M(12500));
        });
        if (window is not null)
            Compare("Motion Study nested animated window", window, ReadStudy("motion", "animated-window"), timeline,
                new Dictionary<string, StoryboardTextureSize> { ["graticule"] = new(520, 360) },
                Samples([3, 4, 5.2, 5.5, 7, 7.2, 8, 9, 10, 11, 11.2, 12, 12.5], 3, 12.5), check);

        var fragment = Reconstruct("fragment-refs", (_, scene) =>
        {
            StudyBackdrop(scene);
            var length = BarDuration.Fraction(1, 4);
            var pulse = scene.Bars.Fragment("lamp-pulse", length, body =>
            {
                var shell = body.Group("lamp-shell").Position(292, 320).Rotation(-8);
                shell.Rect("housing", 244, 46).Active(B(0), B(0, 1, 4)).Tint(new(35, 67, 89));
                shell.Ellipse("flare", 100, 22, order: 1).Active(B(0), B(0, 1, 4)).Blend(BlendMode.Add)
                    .Tint(new(255, 176, 110)).MoveX(B(0), B(0, 1, 4), -70, 70)
                    // Calls deliberately out of order; the shared endpoint inherits the second easing.
                    .Fade(B(0, 1, 8), B(0, 1, 4), .9, 0, Ease.SineOut)
                    .Fade(B(0), B(0, 1, 8), .3, .9);
            });
            scene.Bars.Place("chorus-lamps", pulse, B(4, 1, 8), order: 10).Repeat(4, length);
            scene.Bars.Group("right-bank", order: 20).Position(1320, 100).Place("right-lamp", pulse, B(4, 11, 16));
            scene.Bars.Fragment("spare-lamp", length, body => body.Rect("housing", 256, 96)
                .Active(B(0), B(0, 1, 4)).Position(960, 270).Tint(new(255, 57, 213)));
        });
        if (fragment is not null)
        {
            var edges = new ExactBarTime[] { new(4, 1, 8), new(4, 1, 4), new(4, 3, 8), new(4, 5, 8),
                new(4, 11, 16), new(4, 7, 8), new(4, 15, 16), new(5, 1, 8) };
            var samples = Samples(edges.Select(timeline.RuntimeSecondsAt), 8.5, 10.6);
            Compare("Fragment Study handwritten references", fragment, ReadStudy("fragments", "fragment-refs"), timeline, null, samples, check);
            // Independent expansion intentionally renames each child, but draws the same ordered picture.
            Compare("Fragment Study handwritten expansion", fragment, ReadStudy("fragments", "fragment-expanded"), timeline, null,
                samples, check, ignoreIdentity: true);
        }
    }

    private static void FailuresAndCleanup(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "failure-project");
        File.WriteAllBytes(Path.Combine(project, "dot.png"), PngHeader(2, 2));
        string[] Entries() => Directory.GetFileSystemEntries(root).Order(StringComparer.Ordinal).ToArray();
        var before = Entries();
        BuildResult Run(string name, StoryboardGenerator generator, CancellationToken token = default) =>
            StoryboardBuild.Run(new(project, Path.Combine(root, name)), generator, token);

        var conflict = Run("conflict", (_, scene) =>
        {
            var shape = scene.Media.Rect("conflicted", 4, 4).Active(M(0), M(400));
            shape.MoveX(M(0), M(200), 0, 5);
            shape.MoveX(M(100), M(300), 5, 10);
        });
        check(IsFailure(conflict, BuildPhase.Serialize, "UVSDK004") && conflict.Diagnostics.Count == 1,
            "UV SDK diagnostics: overlapping interval helpers fail during track finalization");

        // The compiled generator source is not inside the temporary asset project. Use its real
        // directory for this diagnostic test so the SDK can resolve both relative source lines.
        var duplicate = StoryboardBuild.Run(new(BuildDirectories.PhysicalPath(AuthorSourceDirectory()), Path.Combine(root, "duplicate")), (_, scene) =>
        {
            var shape = scene.Media.Rect("duplicate", 4, 4).Active(M(0), M(400)).Position(8, 9);
            try { shape.Position(8, 9); }
            catch (StoryboardAuthoringException error)
            {
                check(error.Diagnostic.Detail.Code == "UVSDK002", "UV SDK diagnostics: authoring error exposes the build diagnostic");
            }
        });
        check(IsFailure(duplicate, BuildPhase.Generate, "UVSDK002") && duplicate.Diagnostics.Count == 1 &&
              duplicate.Diagnostics[0] is { AuthorCall: { Line: > 0 }, RelatedAuthorCall: { Line: > 0 } } d &&
              d.AuthorCall.Line != d.RelatedAuthorCall.Line && !Path.IsPathRooted(d.AuthorCall.File),
            "UV SDK diagnostics: caught duplicate still poisons the build and reports both relative author lines once");

        var sourceCheck = Run("source-check", (_, scene) => scene.Media.Rect("bad-scale", 1, 2).Active(M(0), M(100))
            .ScaleXTo(M(0), M(100), 0, 1, Ease.BackIn));
        check(sourceCheck is { Status: BuildStatus.Failed, Output: null } &&
              sourceCheck.Diagnostics.Any(d => d is { Phase: BuildPhase.SourceCheck, Detail: { Code: "UVSB042", ObjectId: "bad-scale" } }),
            "UV SDK diagnostics: invalid eased geometry retains the shared source diagnostic");

        var traversal = Run("traversal", (ctx, _) => ctx.Assets.Register("bad", "art/../dot.png"));
        var caseCollision = Run("case-collision", (ctx, _) =>
        {
            ctx.Assets.Register("local", "dot.png");
            ctx.Assets.Register("alias", "Dot.png");
        });
        check(IsFailure(traversal, BuildPhase.Generate, "UVSDK002") && IsFailure(caseCollision, BuildPhase.Generate, "UVSDK002"),
            "UV SDK local files: reject traversal and case-variant registrations even when unused");

        AssetRef? oldAsset = null;
        ShapeBuilder<MediaMs>? oldShape = null;
        var captured = Run("capture", (ctx, scene) =>
        {
            oldAsset = ctx.Assets.Register("dot", "dot.png");
            oldShape = scene.Media.Rect("memo", 2, 2).Active(M(0), M(10));
        });
        check(captured.Status == BuildStatus.Succeeded &&
              IsFailure(Run("foreign-asset", (_, scene) => scene.Media.Sprite("attempt", oldAsset!).Active(M(0), M(10))),
                  BuildPhase.Generate, "UVSDK002") &&
              IsFailure(Run("old-scope", (_, _) => oldShape!.Position(2, 1)), BuildPhase.Generate, "UVSDK002"),
            "UV SDK lifetime: handles and closed builders cannot be reused across builds");
        Exception? workerError = null;
        var offThread = Run("off-thread", (_, scene) =>
        {
            var shape = scene.Media.Rect("wrong-owner", 2, 2).Active(M(0), M(10));
            var worker = new Thread(() =>
            {
                try { shape.Position(2, 1); }
                catch (Exception error) { workerError = error; }
            });
            worker.Start();
            worker.Join();
        });
        check(IsFailure(offThread, BuildPhase.Generate, "UVSDK002") && workerError is StoryboardAuthoringException,
            "UV SDK lifetime: non-authoring thread cannot edit a live builder even when its caller catches the error");

        using var cancellation = new CancellationTokenSource();
        var cancelled = Run("cancelled", (ctx, scene) =>
        {
            scene.Media.Rect("draft", 1, 1).Active(M(0), M(10));
            cancellation.Cancel();
            ctx.ThrowIfCancelled();
        }, cancellation.Token);
        var entered = false;
        var preCancelled = Run("pre-cancelled", (_, _) => entered = true, cancellation.Token);
        check(cancelled is { Status: BuildStatus.Cancelled, Output: null, Diagnostics.Count: 0 } &&
              preCancelled is { Status: BuildStatus.Cancelled, Output: null } && !entered &&
              IsFailure(Run("fake-cancel", (_, _) => throw new OperationCanceledException()), BuildPhase.Generate, "UVSDK003"),
            "UV SDK cancellation: cooperative and pre-cancelled host token differ from an author-thrown cancellation");

        var collision = Path.Combine(root, "publish-race");
        var raced = Run("publish-race", (_, scene) =>
        {
            scene.Media.Rect("generated", 1, 1).Active(M(0), M(10));
            Directory.CreateDirectory(collision);
            File.WriteAllText(Path.Combine(collision, "keep.txt"), "not yours");
        });
        check(IsFailure(raced, BuildPhase.Publish, "UVSDK005") &&
              File.ReadAllText(Path.Combine(collision, "keep.txt")) == "not yours" &&
              IsFailure(Run("publish-race", (_, _) => entered = true), BuildPhase.Input, "UVSDK001") && !entered &&
              Entries().Except(before, StringComparer.Ordinal).Select(Path.GetFileName).SequenceEqual(["capture", "publish-race"]),
            "UV SDK staging: no private remnants or failed outputs; refuses preexisting and concurrently created destinations");
    }

    private static void CallbackFailures(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "callback-project");
        var never = new TaskCompletionSource<bool>();
        var starts = 0;
        StoryboardGenerator asyncGenerator = async (_, _) => { ++starts; await never.Task; };
        StoryboardGenerator chain = (_, _) => ++starts;
        chain += asyncGenerator;
        chain += (_, _) => ++starts;
        check(Rejected(Run("async-generator", asyncGenerator)) && Rejected(Run("async-multicast", chain)) && starts == 0,
            "UV SDK callbacks: async generator and every entry of a multicast generator are checked before invoking any entry");

        var called = new List<int>();
        StoryboardGenerator syncChain = (_, _) => called.Add(1);
        syncChain += (_, _) => called.Add(2);
        check(Run("sync-multicast", syncChain).Status == BuildStatus.Succeeded && called.SequenceEqual([1, 2]),
            "UV SDK callbacks: ordinary synchronous multicast order remains supported");

        WithBody<BodyScope<MediaMs, MsDuration>>("Clip",
            (scene, body) => scene.Media.Clip("owner", M(0), MsDuration.Of(10), body),
            body => body.Rect("part", 1, 1).Active(M(0), M(10)));
        WithBody<BodyScope<MediaMs, MsDuration>>("Fragment",
            (scene, body) => scene.Media.Fragment("owner", MsDuration.Of(10), body),
            body => body.Rect("part", 1, 1).Active(M(0), M(10)));
        WithBody<TrackBuilder<MediaMs, double>>("Track",
            (scene, body) => scene.Media.Group("owner").Track(Props.PositionX, body),
            track => track.Key(M(0), 1));
        WithBody<PathBuilder<MediaMs>>("Path",
            (scene, body) => scene.Media.Group("owner").Path(body),
            path => path.Start(M(0), new(1, 1)).LineTo(M(10), new(2, 2)));
        WithBody<TrackBuilder<MediaMs, double>>("Clip rectangle track",
            (scene, body) => scene.Media.Group("owner").ClipRect(0, 0, 1, 1).Track(ClipProps.Width, body),
            track => track.Key(M(0), 1));
        check(!Directory.EnumerateFileSystemEntries(root, ".uvsb-build-*").Any(),
            "UV SDK callbacks: failures remove all staging and asset snapshots");

        BuildResult Run(string name, StoryboardGenerator generator) => StoryboardBuild.Run(new(project, Path.Combine(root, name)), generator);
        static bool Rejected(BuildResult result) => IsFailure(result, BuildPhase.Generate, "UVSDK002") &&
            result.Diagnostics is [{ Detail.Message: var message }] && message.Contains("async void", StringComparison.Ordinal);

        void WithBody<T>(string name, Action<SceneBuilder, Action<T>> define, Action<T> write)
        {
            var started = 0;
            var slug = name.ToLowerInvariant().Replace(' ', '-');
            Action<T> body = _ => ++started;
            body += async _ => { ++started; await never.Task; };
            body += _ => ++started;
            var rejected = Run($"async-{slug}", (_, scene) =>
            {
                try { define(scene, body); }
                catch (StoryboardAuthoringException) { }
            });
            check(Rejected(rejected) && started == 0 && !Directory.Exists(Path.Combine(root, $"async-{slug}")),
                $"UV SDK callbacks: {name} async-void targets are not invoked even when the generator catches the rejection");

            var deliberate = new InvalidOperationException("deliberate body failure");
            var propagated = false;
            var partial = Run($"partial-{slug}", (_, scene) =>
            {
                try { define(scene, builder => { write(builder); throw deliberate; }); }
                catch (InvalidOperationException error) when (ReferenceEquals(deliberate, error)) { propagated = true; }
            });
            check(propagated && IsFailure(partial, BuildPhase.Generate, "UVSDK003") &&
                  partial.Diagnostics is [{ Detail: { ObjectId: "owner", Message: var message } }] &&
                  message.Contains(deliberate.Message, StringComparison.Ordinal) &&
                  !Directory.Exists(Path.Combine(root, $"partial-{slug}")),
                $"UV SDK callbacks: a caught {name} exception preserves the original exception and prohibits partial publication");
        }
    }

    private static void SerializationBudgets(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "budget-project");
        const string GroupId = "budget-owner";
        const int keyCount = 12_010;
        var padding = Ease.Custom("t" + new string('\u3000', 900)); // Valid three-byte formula whitespace.
        var pack = NewPack(root, "large-script-pack");
        var large = StoryboardBuild.Run(new(project, Path.Combine(root, "large-script"), Binding: new(pack, ChartId)),
            (_, scene) => scene.Media.Group(GroupId).Track(Props.PositionX, track =>
            {
                for (var i = 0; i < keyCount; ++i) track.Key(M(i), 0, i < 900 ? padding : null);
            }));
        string? path = large.Output is { } output ? Path.Combine(output.RootDirectory, output.ScriptRelativePath) : null;
        check(large is { Status: BuildStatus.Succeeded, Output.Scope: OutputScope.BoundChartPreflight } &&
              path is not null && new FileInfo(path).Length > 2 * 1024 * 1024 &&
              File.ReadLines(path).Count(line => line.StartsWith("        key ", StringComparison.Ordinal)) == keyCount,
            "UV SDK serializer: publishes a bound scene above 2 MiB and 12,000 nodes after disk and compiler preflight");

        var quotedBoundary = "t" + new string('\t', (StoryboardLimits.MaxTokenLength - 4) / 2) + " ";
        var exactToken = Emit("escaped-token-limit", 2, Ease.Custom(quotedBoundary));
        var escapedOver = Emit("escaped-token-over", 2, Ease.Custom(quotedBoundary + " "));
        var rawOver = Emit("raw-token-over", 100, Ease.Custom("t" + new string(' ', StoryboardLimits.MaxTokenLength * 16)));
        var invalidUnicode = Emit("invalid-unicode", 2, Ease.Custom("t\uD800"));
        check(exactToken.Status == BuildStatus.Succeeded && Limit(escapedOver, "token length", GroupId) &&
              Limit(rawOver, "token length", GroupId) && Limit(invalidUnicode, "invalid Unicode", GroupId),
            "UV SDK serializer: exact KDL escaped length passes; over-limit raw/escaped tokens and malformed UTF-16 fail at emission");

        var pathPrefix = string.Join('/', Enumerable.Repeat(new string('p', 199), 5)) + "/";
        var pathAtCap = pathPrefix + new string('x', StoryboardLimits.MaxTokenLength - AssetFile.ExportPrefix.Length - 2 - pathPrefix.Length - 4) + ".png";
        var pathOver = pathAtCap.Insert(pathAtCap.Length - 4, "x");
        foreach (var relative in new[] { pathAtCap, pathOver })
        {
            var file = Path.Combine(project, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, PngHeader(1, 1));
        }
        var assetAtCap = Run("asset-token-limit", (ctx, scene) =>
            scene.Media.Sprite("sprite", ctx.Assets.Register("picture", pathAtCap)).Active(M(0), M(1)));
        var assetOver = Run("asset-token-over", (ctx, _) => ctx.Assets.Register("picture", pathOver));
        check(assetAtCap is { Output: { } imageOutput, Status: BuildStatus.Succeeded } &&
              File.Exists(Path.Combine(imageOutput.RootDirectory, AssetFile.ExportPrefix + pathAtCap)) &&
              IsFailure(assetOver, BuildPhase.Generate, "UVSDK002") &&
              assetOver.Diagnostics[0].Detail.Message.Contains("token length", StringComparison.Ordinal) &&
              assetOver.Diagnostics[0].Detail.ObjectId == "picture" &&
              !Directory.Exists(Path.Combine(root, "asset-token-over")),
            "UV SDK assets: an export path on the KDL boundary round-trips; a longer path is rejected on registration even if unused");

        BuildResult Run(string name, StoryboardGenerator generator) => StoryboardBuild.Run(new(project, Path.Combine(root, name)), generator);
        BuildResult Emit(string name, int keyCount, Ease? ease = null) => Run(name, (_, scene) =>
            scene.Media.Group(GroupId).Track(Props.PositionX, track =>
            {
                for (var i = 0; i < keyCount; ++i) track.Key(M(i), 0, i + 1 == keyCount ? null : ease);
            }));
        static bool Limit(BuildResult result, string text, string id) => IsFailure(result, BuildPhase.Serialize, "UVSDK004") &&
            result.Diagnostics is [{ Detail: { ObjectId: var objectId, Message: var message } }] &&
            objectId == id && message.Contains(text, StringComparison.Ordinal);
    }

    private static void PhysicalDirectories(string root, Action<bool, string> check)
    {
        var project = MakeDirectory(root, "physical-author-project");
        var children = MakeDirectory(project, "project-deep-parent");
        if (!OperatingSystem.IsWindows())
        {
            var alias = Path.Combine(root, "link-parent");
            Directory.CreateSymbolicLink(alias, project);
            check(BuildDirectories.PhysicalPath(Path.Combine(alias, Path.GetFileName(children))) == children &&
                  IsFailure(StoryboardBuild.Run(new(alias, Path.Combine(root, "symlink-build")), (_, _) => { }),
                      BuildPhase.Input, "UVSDK001"),
                "UV SDK directories: owned temporary paths resolve linked ancestors without permitting links in build inputs");
            return;
        }

        var pack = NewPack(root, "physical-input-package");
        var packParent = MakeDirectory(pack, "pack-deep-parent");
        var shortProject = ShortAlias(project);
        var shortPack = ShortAlias(packParent);
        var starts = 0;
        StoryboardGenerator start = (_, _) => ++starts;
        if (shortProject is not null)
        {
            var destination = Path.Combine(shortProject, Path.GetFileName(children), "alias-output");
            var result = StoryboardBuild.Run(new(project, destination), start);
            check(IsFailure(result, BuildPhase.Input, "UVSDK001") && !Directory.EnumerateFileSystemEntries(children).Any() &&
                  result.Diagnostics[0].Detail.Message.Contains("inside the author project", StringComparison.Ordinal),
                "UV SDK directories: a short-name ancestor cannot put staging into the author project");
        }
        if (shortPack is not null)
        {
            var destination = Path.Combine(shortPack, "alias-output");
            var result = StoryboardBuild.Run(new(project, destination, Binding: new(pack, ChartId)), start);
            check(IsFailure(result, BuildPhase.Input, "UVSDK001") && !Directory.EnumerateFileSystemEntries(packParent).Any() &&
                  result.Diagnostics[0].Detail.Message.Contains("inside the input package", StringComparison.Ordinal),
                "UV SDK directories: a short-name parent cannot put staging into the input package before copy");
        }
        if (shortProject is null || shortPack is null)
            Console.WriteLine("SKIP: UV SDK 8.3 regression requires a volume that creates short aliases for new directories.");
        check(starts == 0, "UV SDK directories: physical containment failure never invokes the generator");

        File.WriteAllBytes(Path.Combine(project, "dot.png"), PngHeader(1, 1));
        var cleanupRoot = MakeDirectory(root, "locked-staging-parent");
        using var cancellation = new CancellationTokenSource();
        FileStream? locked = null;
        string? lockedDirectory = null;
        try
        {
            var result = StoryboardBuild.Run(new(project, Path.Combine(cleanupRoot, "not-published")), (ctx, _) =>
            {
                ctx.Assets.Register("dot", "dot.png");
                var copy = Directory.EnumerateFiles(cleanupRoot, "0.png", SearchOption.AllDirectories).Single();
                lockedDirectory = Path.GetDirectoryName(copy)!;
                locked = new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read);
                cancellation.Cancel();
            }, cancellation.Token);
            check(result is { Status: BuildStatus.Cancelled, Output: null } && lockedDirectory is not null &&
                  !Directory.Exists(Path.Combine(cleanupRoot, "not-published")) && Directory.Exists(lockedDirectory) &&
                  result.Diagnostics is [{ Phase: BuildPhase.Cleanup, Detail: { Code: "UVSDK006", Severity: StoryboardDiagnosticSeverity.Warning,
                      SourceName: var leftover } }] && leftover == lockedDirectory,
                "UV SDK cleanup: a locked private snapshot reports its leftover directory without masking cancellation");
        }
        finally { locked?.Dispose(); }
    }

    private static string? ShortAlias(string directory)
    {
        var result = new StringBuilder(1024);
        var length = GetShortPathName(directory, result, (uint)result.Capacity);
        if (length == 0 || length >= result.Capacity)
            throw new IOException($"Cannot inspect a Windows short name for '{directory}'. Error: {Marshal.GetLastPInvokeError()}.");
        var alias = result.ToString();
        return alias.Equals(directory, StringComparison.OrdinalIgnoreCase) ? null : alias;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetShortPathNameW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetShortPathName(string directory, StringBuilder shortPath, uint length);

    private static void Compare(string label, string generated, string handwritten, V2BpmTimeline timing,
        IReadOnlyDictionary<string, StoryboardTextureSize>? textures, IEnumerable<double> samples, Action<bool, string> check,
        bool ignoreIdentity = false)
    {
        var ga = StoryboardTests.Parse(generated);
        var ha = StoryboardTests.Parse(handwritten);
        var generatedSampler = StoryboardTests.Compile(ga, textures, timing);
        var handwrittenSampler = StoryboardTests.Compile(ha, textures, timing);
        var a = new List<StoryboardDrawItem>();
        var b = new List<StoryboardDrawItem>();
        check(ga.Backdrop == ha.Backdrop, $"UV SDK parity: {label} backdrop");
        foreach (var time in samples)
        {
            generatedSampler.Sample(time, a);
            handwrittenSampler.Sample(time, b);
            if (a.Count == b.Count && a.Zip(b).All(pair => DrawEquals(pair.First, pair.Second, ignoreIdentity)) &&
                generatedSampler.Clips.SequenceEqual(handwrittenSampler.Clips)) continue;
            check(false, FormattableString.Invariant($"UV SDK parity: {label} differs at {time:R} s ({a.Count} vs {b.Count} draw items)"));
            return;
        }
        check(true, $"UV SDK parity: {label} ordered draws and clip stacks match across samples and seeks");
    }

    private static bool DrawEquals(StoryboardDrawItem a, StoryboardDrawItem b, bool ignoreIdentity)
    {
        if (!ignoreIdentity)
            return a == b;
        // Different local/expanded IDs and tiny affine errors do not change the picture.
        return (a with { Id = b.Id, Instance = b.Instance, Transform = b.Transform, Opacity = b.Opacity }) == b &&
               Vector2.Distance(Vector2.Transform(Vector2.Zero, a.Transform), Vector2.Transform(Vector2.Zero, b.Transform)) < .001f &&
               Vector2.Distance(Vector2.Transform(new(a.Width, 0), a.Transform), Vector2.Transform(new(b.Width, 0), b.Transform)) < .001f &&
               Vector2.Distance(Vector2.Transform(new(0, a.Height), a.Transform), Vector2.Transform(new(0, b.Height), b.Transform)) < .001f &&
               Math.Abs(a.Opacity - b.Opacity) < .00001f;
    }

    private static double[] Samples(IEnumerable<double> boundaries, double from, double until)
    {
        var edges = boundaries.SelectMany(t => new[] { Math.BitDecrement(t), t, Math.BitIncrement(t) }).ToArray();
        return [.. edges, .. Enumerable.Range(0, (int)Math.Round((until - from) * 1000) + 1).Select(i => from + i * .001),
            .. edges.Reverse(), .. edges];
    }

    private static string NewPack(string root, string name, double offset = 0.0625)
    {
        var pack = MakeDirectory(root, name);
        MakeDirectory(pack, "charts");
        V2ChartEntry[] entries = [Entry(ChartId), Entry("spare")];
        File.WriteAllBytes(Path.Combine(pack, "meta.json"), V2JsonEncoder.EncodePack(new V2Pack
        {
            Id = "storyboard.sdk-fixture", Revision = 1, Title = "SDK Fixture", Artist = "Core Tests",
            Audio = "silence.wav", Charts = entries
        }));
        var tail = new ExactBarTime(0, 7, 8);
        var tie = new ExactBarTime(0, 1, 4);
        foreach (var entry in entries)
        {
            File.WriteAllBytes(Path.Combine(pack, entry.File), V2JsonEncoder.EncodeChart(new V2Chart
            {
                ChartId = entry.Id, AudioOffsetSec = offset, Bpms = Bpms(),
                NotesLeft = [new V2PathNote
                {
                    Id = "b-hold", Type = V2NoteType.Hold, Center = 2, Width = 1, Time = tie,
                    Nodes = [new() { Id = "hold-tail", Time = tail, Center = 2.5, Width = 1, Judge = true, JudgeWasExplicit = true }]
                }],
                NotesCenter = [Basic("z-mine", V2NoteType.Mine, tie), Basic("m-tap", V2NoteType.Tap, new(1, 0, 1))],
                NotesRight = [Basic("a-line", V2NoteType.BarLine, tie), Basic("end", V2NoteType.Drag, new(1, 1, 4))]
            }));
        }
        WriteWave(Path.Combine(pack, "silence.wav"));
        return pack;

        static V2ChartEntry Entry(string id) => new()
            { Id = id, Difficulty = V2Difficulty.Casual, Unrated = true, Charters = ["Core Tests"], File = $"charts/{id}.json" };
        static V2BasicNote Basic(string id, V2NoteType type, ExactBarTime time) => new()
            { Id = id, Type = type, Time = time, Center = 2.5, Width = 1 };
    }

    private static void WriteWave(string path)
    {
        const int rate = 8000;
        var samples = new byte[14 * rate * 2];
        using var wave = new BinaryWriter(File.Create(path));
        wave.Write("RIFF"u8);
        wave.Write(36 + samples.Length);
        wave.Write("WAVEfmt "u8);
        wave.Write(16);
        wave.Write((short)1);
        wave.Write((short)1);
        wave.Write(rate);
        wave.Write(rate * 2);
        wave.Write((short)2);
        wave.Write((short)16);
        wave.Write("data"u8);
        wave.Write(samples.Length);
        wave.Write(samples);
    }

    private static byte[] PngHeader(int width, int height)
    {
        var bytes = Convert.FromHexString("89504E470D0A1A0A0000000D494844520000000800000004080600000000000000");
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        // Produce a valid IHDR CRC, intentionally no IDAT/IEND: SDK contract is metadata only.
        var crc = uint.MaxValue;
        foreach (var value in bytes.AsSpan(12, 17))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xedb88320u;
        }
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(29), ~crc);
        return bytes;
    }

    private static void StudyBackdrop(SceneBuilder scene) => scene.Backdrop(Backdrop.Replace(new Rgb(16, 19, 26)));
    private static string ReadStudy(string family, string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "StoryboardStudies", family, name + ".uvsb"));
    private static V2BpmEvent[] Bpms() => [new(ExactBarTime.Zero, 120), new(new(4, 1, 4), 160)];
    private static V2BpmTimeline Timeline(double offset) => new(Bpms(), offset);
    private static string MakeDirectory(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
    private static string AuthorSourceDirectory([CallerFilePath] string source = "") => Path.GetDirectoryName(source)!;
    private static BarTime B(long bar, long numerator = 0, long denominator = 1) => BarTime.At(bar, numerator, denominator);
    private static MediaMs M(int value) => MediaMs.At(value);

    private static bool IsFailure(BuildResult result, BuildPhase phase, string code) =>
        result is { Status: BuildStatus.Failed, Output: null } &&
        result.Diagnostics.Any(d => d.Phase == phase && d.Detail.Code == code);

    private static bool Require(BuildResult result, string label, Action<bool, string> check, out BuildOutput output)
    {
        output = result.Output!;
        var success = result.Status == BuildStatus.Succeeded && result.Output is not null;
        check(success, $"UV SDK build {label}: {result.Status}; {string.Join(", ", result.Diagnostics.Select(d => d.Detail))}");
        return success;
    }

    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return true; }
        return false;
    }
}
