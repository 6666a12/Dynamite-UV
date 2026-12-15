using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Sdk;
using Ease = DynamiteUniverse.Storyboard.Sdk.Ease;
using Frame = DynamiteUniverse.Storyboard.Sdk.Frame;
using Sequence = DynamiteUniverse.Storyboard.Sdk.Sequence;

const string ChartId = "pulse";
const ulong Seed = 0x1234_5678_9abc_def0UL;

if (args is ["prepare", var pack])
{
    PrepareChart(pack);
    return 0;
}
if (args is ["verify", var managed, var native]) return ParityProbe.Verify(managed, native, ChartId);
if (args is not ["build", var project, var inputPack, var destination])
{
    Console.Error.WriteLine("Usage: ParityManaged prepare <pack> | build <project> <pack> <new-output> | verify <managed-pack> <cpp-pack>");
    return 2;
}
var result = StoryboardBuild.Run(new(project, destination, Seed, new(inputPack, ChartId)), Author);
foreach (var diagnostic in result.Diagnostics)
    Console.Error.WriteLine($"{diagnostic.Phase}: {diagnostic.Detail}");
if (result.Output is not { } output) return 1;
Console.WriteLine($"{output.Scope}: {Path.Combine(output.RootDirectory, output.ScriptRelativePath)}");
return 0;

static void Author(BuildContext ctx, SceneBuilder scene)
{
    var chart = ctx.Chart ?? throw new InvalidOperationException("Expected a bound chart.");
    Check(chart.Id == ChartId, "chart ID");
    var notes = chart.NotesIn(B(0, 1, 4), B(1, 1, 4));
    Check(notes.Select(n => n.Id).SequenceEqual(["a-line", "b-hold", "z-mine", "m-tap"]) &&
          notes[1] == new PlannedNote("b-hold", V2NoteType.Hold, Track.Left, B(0, 1, 4), B(0, 7, 8)) &&
          notes[3] == new PlannedNote("m-tap", V2NoteType.Tap, Track.Center, B(1), B(1)),
          "half-open note window, tie ordering and hold tail");
    var grid = chart.BeatGrid(B(4, 1, 10), B(4, 1, 2), 2);
    Check(grid.SequenceEqual([B(4, 1, 8), B(4, 1, 4), B(4, 3, 8)]), "exact beat grid");
    var bpmBefore = chart.BpmAt(grid[0]);
    var bpmAfter = chart.BpmAt(grid[1]);
    Check(bpmBefore == 120 && bpmAfter == 160, "BPM change boundary");
    var floor = chart.ToMediaMs(B(0), Rounding.Floor);
    var ceiling = chart.ToMediaMs(B(0), Rounding.Ceiling);
    var tieDown = chart.ToMediaMs(B(0), Rounding.NearestEven);
    var tieUp = chart.ToMediaMs(B(0, 1, 2000), Rounding.NearestEven);
    Check(floor == M(62) && ceiling == M(63) && tieDown == M(62) && tieUp == M(64) &&
          chart.ToMediaMs(B(4, 1, 2), Rounding.Floor) == M(8937), "media rounding and late chart offset");

    const double Unit = 1.0 / (1UL << 53);
    const string Key = "lane:\u03b1";
    var stream = ctx.Random.ForKey(Key);
    var first = stream.NextUnit();
    _ = ctx.Random.ForKey("unrelated").NextUnit();
    var second = stream.NextUnit();
    Check(first == 8398930210502858d * Unit && second == 3649522271145114d * Unit &&
          ctx.Random.ForKey(Key).NextUnit() == first && ctx.Random.ForKey("Lane:\u03b1").NextUnit() != first,
          "independent, case-sensitive UTF-8 RNG streams");

    var image = ctx.Assets.Register("atlas", "art/atlas.PNG");
    var alias = ctx.Assets.Register("atlas-alias", "art/atlas.PNG");
    var unused = ctx.Assets.Register("unused", "art/unused.png");
    Check(ctx.Assets.Info(image) == new ImageInfo(8, 4) && ReferenceEquals(ctx.Assets.Image("atlas"), image),
          "registered PNG lookup and dimensions");
    var left = scene.Region("left-frame", image, 0, 0, 4, 4);
    var right = scene.Region("right-frame", alias, 4, 0, 4, 4);
    _ = scene.Region("unused-crop", unused, 0, 0, 1, 1);

    var video = ctx.Assets.RegisterVideo("signal", "art/signal.mp4");
    Check(ctx.Assets.Info(video) == new VideoInfo(StoryboardVideoCodec.H264, 16, 16, 4, 1, 4), "video metadata");
    scene.Backdrop(Backdrop.Replace(new(16, 19, 26)));
    scene.Video("signal-cue", video, M(250), M(750), sourceIn: M(250));

    scene.Media.Rect("panel", 320, 180).Active(M(0), M(1000)).Material("art/panel.GDSHADER")
        .Texture("tile", "art/atlas.PNG").Uniform("amount", .75);
    var world = scene.Media.Rect("world", 400, 300).Active(M(0), M(1000)).Scene3D();
    world.Camera("lens").Position(0, 0, 5);
    world.Model("moving", "art/move.GLB", "Move")
        .Progress(t => t.Key(M(0), 0).Key(M(500), 1).Key(M(1000), 0));

    var window = scene.Media.Group("window", order: 1).Active(M(200), M(900)).Position(500, 320).Rotation(10);
    world.Node("rig").Rotation(0, 12, 0);
    world.Surface("glaze").Pbr(.2, .4, .6, .1, .5);
    world.DefineModel("actor", "art/move.GLB");
    world.Instances("copy", "actor", 2, (i, item) => item.Parent("rig").Set("progress", i).Slot(0, "glaze"), "Move");
    world.ImagePlane("icon", "art/atlas.PNG", 2).Billboard();
    world.DefineMesh("tri").Vertex(0,0,0,0,0,0,0,1).Vertex(1,0,0,1,0,0,0,1).Vertex(0,1,0,0,1,0,0,1).Triangle(0,1,2);
    world.Instance("flag", "tri").Paint("glaze").Set("blue", 1);
    window.Filter("first", "art/panel.GDSHADER").Uniform("amount", .25);
    window.Filter("last", "art/panel.GDSHADER").Uniform("amount", .5);
    window.ClipRect(-60, -35, 120, 70).Track(ClipProps.Width, t => t.Key(M(200), 0, Ease.QuadOut).Key(M(800), 120));
    window.Sprite("static-sprite", left).Active(M(200), M(900)).Position(15, -5).Scale(16, 16)
        .Pivot(.5, .5).Sampling(SamplingMode.Nearest)
        .Fade(M(200), M(500), .25, 1, Ease.SineOut).Fade(M(500), M(800), .4, .7)
        .Track(Props.PositionX, t => t.Segment(M(200), M(500), 5, 30, Ease.QuadIn, .25, .75)
            .Segment(M(500), M(900), 15, -5, Ease.QuadOut))
        .Track(Props.Blend, t => t.Key(M(350), BlendMode.Add).Key(M(600), BlendMode.Normal));
    scene.Media.Ellipse("seed-point", 12, 12).Active(M(0), M(900)).Position(first * 600, second * 400);

    var fade = Ease.Custom("t*t");
    scene.Bars.Rect("gradient-path", bpmAfter / 2, bpmBefore / 3, order: 2).Active(grid[0], B(4, 1, 2))
        .Fill(Gradient.Linear(new(0, 0), new(1, 1),
            new(0, new(15, 20, 35, 255)), new(.5, new(88, 137, 196, 192)), new(1, new(240, 200, 90, 128))))
        .Path(p => p.Start(grid[0], new(410, 440)).LineTo(grid[1], new(480, 420))
            .CubicTo(grid[2], new(610, 440), new(510, 400), new(550, 480), fade))
        .Fade(grid[0], grid[2], .25, 1, fade);

    var quarter = BarDuration.Fraction(1, 4);
    var sequence = Sequence.Loop(SequenceMs.Fraction(250, 3),
        Frame.Of(left, SequenceMs.Fraction(125, 3)), Frame.Of(right, MsDuration.Of(125)));
    var frames = scene.Bars.Fragment("pulse-frames", quarter, body => body.AnimatedSprite("loop-sprite", sequence)
        .Active(B(0, 1, 32), B(0, 1, 4)).Position(770, 400).Scale(8, 8).Sampling(SamplingMode.Nearest));
    scene.Bars.Place("pulse-repeat", frames, B(2)).Repeat(3, quarter);

    var anchorLength = BarDuration.Fraction(1, 16);
    var noteMark = scene.Bars.Fragment("note-mark", anchorLength, body =>
        body.Rect("note-light", 11, 11).Active(B(0), B(0, 1, 16)));
    var offbeat = scene.Bars.Fragment("offbeat-mark", anchorLength, body =>
        body.Ellipse("beat-light", 10, 10).Active(B(0), B(0, 1, 16)));
    scene.Bars.PlaceAnchors("note-anchor", notes.Where(n => n.Type != V2NoteType.Mine)
        .Select(n => new AnchoredPlacement<BarTime>(PlacementAnchor.Note(n), noteMark, n.Id == "a-line" ? 8 : -8)));
    scene.Bars.PlaceAnchors("beat-anchor", grid.Select(t => new AnchoredPlacement<BarTime>(PlacementAnchor.Beat(t),
        chart.BpmAt(t) == 120 ? noteMark : offbeat)));
    var tick = scene.Media.Fragment("media-tick", MsDuration.Of(50), body =>
        body.Rect("tick-light", 7, 7).Active(M(0), M(50)));
    scene.Media.Group("tick-group").PlaceAnchors("typed", tick, [new("exact", M(2900))], order: 7);

    var sheet = scene.GridSequence("sheet", image, new GridSheet(1, 0, 1, 1, 3, 2, 1, 1), [4, 0, 4],
        SequenceMs.Fraction(1000, 3), SequencePlayback.OnceHold, SequenceMs.Fraction(250, 3));
    scene.Media.AnimatedSprite("sheet-sequence", sheet, order: 3).Active(M(3000), M(4500));
    scene.Bars.Rect(notes[1].Id, 10, 20).Active(notes[1].Time, notes[1].EndTime);
    scene.Bars.Ellipse(notes[3].Id, 18, 18).Active(notes[3].Time, notes[3].Time + BarDuration.Fraction(1, 8));

    scene.Hud(StoryboardHudTarget.JudgmentStats, floor, M(250)).Opacity(.75).Tint(new(200, 225, 255))
        .TrackOpacity(t => t.Key(ceiling, .25, fade).Key(M(250), 1));
    scene.Hud(StoryboardHudTarget.DifficultyLabel, tieDown, M(200))
        .TrackTint(t => t.Key(tieUp, new(80, 100, 160), Ease.Linear).Key(M(200), new(180, 200, 240)));
    scene.Hud(StoryboardHudTarget.BleedHealth, grid[0], grid[2]).Tint(new(250, 150, 88));

    var particle = ctx.Assets.Register("particle", "art/particle.png");
    var particleCrop = scene.Region("particle-crop", particle, 2, 0, 4, 4);
    scene.Media.Emitter("atlas-sparks", particleCrop, order: 3, seed: 2147483647, blend: BlendMode.Add)
        .Active(M(1000), M(1400)).Origin(960, 540).AreaRect(80, 20).Velocity(-90, 15, 120, 220)
        .Lifetime(400, 800).Size(8, 16).Physics(0, 200, 0, 0, .5)
        .Life(0, 1, new(255, 255, 255), 1).Life(1, .5, new(255, 136, 51), 0)
        .Rate(20).Burst(M(1000), 4).Burst(M(1200), 3);
    scene.Bars.Emitter("bar-dots", seed: 0).Active(grid[0], grid[2]).Origin(480, 420).AreaCircle(25)
        .Lifetime(500, 500).Size(8, 8).Burst(grid[1], 3);

    // A separate bar-clock case: field windows and branch delays remain in absolute media units.
    scene.Bars.Emitter("branch-spark", order: 4, seed: 73, look: ParticleLook.Spark)
        .Active(B(1), B(1, 1, 8)).Origin(600, 540).Velocity(0, 0, 40, 40)
        .Lifetime(250, 250).Size(12, 12).Spin(15, 15, 90, 90).Stretch(.01, 3).Glow(4, .75, new(0, 255, 0))
        .Field("cross-wind", 600, 540, "40 + 0*x", "sin(age)*40", radius: 256, fromMs: 2100, untilMs: 2260)
        .Field("lift", 600, 540, "0", "-60 - .05*vy", strength: .5)
        .OnDeath("branch-ring", 2).OnDeath("atlas-sparks", 1, delayMs: 125, inheritVelocity: .5)
        .Burst(B(1), 1);
    scene.ParticleTemplate("branch-ring", seed: 9, blend: BlendMode.Add, look: ParticleLook.Ring)
        .Lifetime(250, 250).Size(6, 6).Glow(2, .5).Field("drift", 600, 540, "10", "0").OnDeath("branch-shard", 1);
    scene.ParticleTemplate("branch-shard", look: ParticleLook.Shard).Lifetime(125, 125).Size(4, 4).Spin(-15, -15, -90, -90);
    // The template and an unrelated root emitter deliberately share an ID.
    var branchCrop = scene.Region("branch-crop", particle, 0, 0, 2, 2);
    scene.ParticleTemplate("atlas-sparks", branchCrop).Origin(8, 0).Lifetime(250, 250).Size(6, 6)
        .Glow(2, .5, new(255, 0, 0));
    var templateImage = ctx.Assets.Register("template-only", "art/template-only.png");
    var templateCrop = scene.Region("template-only-crop", templateImage, 4, 0, 2, 2);
    scene.ParticleTemplate("unused-template", templateCrop).Lifetime(250, 250).Size(6, 6);
}

// Media bytes are supplied by the runner. Use the existing v2 writer for metadata and chart syntax.
static void PrepareChart(string pack)
{
    Directory.CreateDirectory(Path.Combine(pack, "charts"));
    var entry = new V2ChartEntry
    {
        Id = ChartId, Difficulty = V2Difficulty.Casual, Unrated = true,
        Charters = ["Fixture"], File = $"charts/{ChartId}.json"
    };
    WriteNew(Path.Combine(pack, "meta.json"), V2JsonEncoder.EncodePack(new V2Pack
    {
        Id = "storyboard.cpp-parity", Revision = 1, Title = "Synthetic parity fixture",
        Artist = "Fixture", Audio = "silence.wav", Charts = [entry]
    }));
    var tie = new ExactBarTime(0, 1, 4);
    WriteNew(Path.Combine(pack, entry.File), V2JsonEncoder.EncodeChart(new V2Chart
    {
        ChartId = ChartId, AudioOffsetSec = .0625,
        Bpms = [new(ExactBarTime.Zero, 120), new(new(4, 1, 4), 160)],
        NotesLeft = [new V2PathNote
        {
            Id = "b-hold", Type = V2NoteType.Hold, Time = tie, Center = 2, Width = 1,
            Nodes = [new() { Id = "hold-tail", Time = new(0, 7, 8), Center = 2.5, Width = 1, Judge = true, JudgeWasExplicit = true }]
        }],
        NotesCenter = [Basic("z-mine", V2NoteType.Mine, tie), Basic("m-tap", V2NoteType.Tap, new(1, 0, 1))],
        NotesRight = [Basic("a-line", V2NoteType.BarLine, tie), Basic("end", V2NoteType.Drag, new(1, 1, 4))]
    }));

    static V2BasicNote Basic(string id, V2NoteType type, ExactBarTime time) => new()
        { Id = id, Type = type, Time = time, Center = 2.5, Width = 1 };

    static void WriteNew(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        stream.Write(bytes);
    }
}

static BarTime B(long bar, long numerator = 0, long denominator = 1) => BarTime.At(bar, numerator, denominator);
static MediaMs M(int time) => MediaMs.At(time);
static void Check(bool condition, string subject)
{
    if (!condition) throw new InvalidOperationException($"Parity fixture: unexpected {subject}.");
}
