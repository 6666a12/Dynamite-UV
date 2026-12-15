using System.Buffers.Binary;
using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

// Compare the public compiled output, not the two emitters' spelling, layout or declaration order.
internal static class ParityProbe
{
    private static readonly StoryboardImage Left = new("atlas", new(0, 0, 4, 4));
    private static readonly StoryboardImage Right = new("atlas-alias", new(4, 0, 4, 4));
    private static readonly StoryboardImage Particle = new("particle", new(2, 0, 4, 4));
    private static readonly StoryboardImage BranchCrop = new("particle", new(0, 0, 2, 2));
    private static readonly StoryboardImage UnusedTemplateCrop = new("template-only", new(4, 0, 2, 2));
    private static readonly StoryboardImage SheetZero = new("atlas", new(1, 0, 1, 1));
    private static readonly StoryboardImage SheetFour = new("atlas", new(3, 2, 1, 1));
    private static readonly StoryboardHudStyle StockHud = new(1, null);

    internal static int Verify(string managed, string native, string chartId)
    {
        try
        {
            var a = Load(managed, chartId);
            var b = Load(native, chartId);
            Check(a.Binding == b.Binding, "binding working-set metadata");
            Check(a.Sampler.MaxDrawItems == b.Sampler.MaxDrawItems, "compiled drawable count");
            Check(a.Sampler.Gradients.Count == 1 && b.Sampler.Gradients.Count == 1, "compiled gradient count");
            Check(a.Duration == 12 && b.Duration == a.Duration, "recording duration");

            var imagesA = a.Sampler.BuildImageUsage(a.Duration).ToDictionary(x => x.Image, x => x.Intervals);
            var imagesB = b.Sampler.BuildImageUsage(b.Duration).ToDictionary(x => x.Image, x => x.Intervals);
            Check(imagesA.Count == 6 && imagesA.ContainsKey(Left) && imagesA.ContainsKey(Right) &&
                imagesA.ContainsKey(Particle) && imagesA.ContainsKey(BranchCrop) &&
                imagesA.ContainsKey(SheetZero) && imagesA.ContainsKey(SheetFour) && imagesB.Count == 6 &&
                imagesA.All(p => imagesB.TryGetValue(p.Key, out var times) && p.Value.SequenceEqual(times)),
                "sprite, root particle and reachable template crops have matching half-open image usage");
            Check(!imagesB.ContainsKey(UnusedTemplateCrop) &&
                imagesB[BranchCrop].Any(x => x.From <= 2.4375 && x.Until >= 2.6875),
                "a delayed branch contributes its crop to image usage; unreachable definitions do not");
            var texturesA = a.Sampler.BuildTextureUsage(a.Duration).ToDictionary(x => x.Path, x => x.Intervals);
            var texturesB = b.Sampler.BuildTextureUsage(b.Duration).ToDictionary(x => x.Path, x => x.Intervals);
            Check(texturesA.Count == 2 && texturesA.ContainsKey("assets/art/atlas.PNG") &&
                texturesA.ContainsKey("assets/art/particle.png") && texturesB.Count == 2 &&
                texturesA.All(p => texturesB.TryGetValue(p.Key, out var times) && p.Value.SequenceEqual(times)),
                "texture usage coalesces atlas aliases and includes the particle PNG with no soft-dot file");
            Check(imagesB[Particle].Any(x => x.From <= 1.45 && x.Until > 1.45), "particle image usage covers the death tail");

            // Sweep the recording, supplementing with exact and just-before boundaries for short fades,
            // zero-width clipping, video cuts, note lifetimes, repeat frames, the BPM change and particle events.
            double[] boundaries = [0, .062, .063, .064, .1565, .2, .25, .35, .5, .5625, .6, .75, .8, .9,
                1, 1.2, 1.4, 1.45, 1.8125, 2.0625, 2.1, 2.1875, 2.26, 2.3125, 2.4375, 2.5625, 2.6875,
                .6875, 2.9, 2.95, 3, 3.25, 3 + 7d / 12, 4.5,
                4.125, 4.125 + 1d / 12, 4.25, 4.5625, 4.625, 5.125,
                5.5625, 8.3125, 8.5625, 8.75, 8.9375, 9.0625];
            var samples = Enumerable.Range(0, 601).Select(i => i / 50d)
                .Concat(boundaries.SelectMany(x => new[] { Math.BitDecrement(x), x, Math.BitIncrement(x) }))
                .Distinct().Order().ToArray();
            var drawsA = new List<StoryboardDrawItem>(a.Sampler.MaxDrawItems);
            var drawsB = new List<StoryboardDrawItem>(b.Sampler.MaxDrawItems);
            var hudTargets = Enum.GetValues<StoryboardHudTarget>();
            foreach (double time in samples)
            {
                a.Sampler.Sample(time, drawsA);
                b.Sampler.Sample(time, drawsB);
                Check(drawsA.Count == drawsB.Count, $"draw count at {time:R}s");
                for (int i = 0; i < drawsA.Count; i++)
                {
                    var x = drawsA[i];
                    var y = drawsB[i];
                    var where = $"draw {i} ({x.Id}) at {time:R}s";
                    if (x.StageSample is { } stage)
                    {
                        var other = y.StageSample ?? throw new InvalidDataException(where);
                        Check(stage.Stage.Parts.Count == other.Stage.Parts.Count && stage.LocalSeconds == other.LocalSeconds, where);
                        for (int p = 0; p < stage.Stage.Parts.Count; p++)
                        {
                            var left = stage.Stage.Parts[p];
                            var right = other.Stage.Parts[p];
                            Check(left.Kind == right.Kind && left.Id == right.Id && left.Shader == right.Shader &&
                                left.Model == right.Model && left.Animation == right.Animation &&
                                left.Parent == right.Parent && left.Surface == right.Surface && left.Definition == right.Definition &&
                                left.ImageWidth == right.ImageWidth && left.Billboard == right.Billboard && left.Albedo == right.Albedo &&
                                left.Pbr == right.Pbr && left.Slots.SequenceEqual(right.Slots) &&
                                left.Vertices.SequenceEqual(right.Vertices) && left.Indices.SequenceEqual(right.Indices) &&
                                left.Textures.SequenceEqual(right.Textures) && left.Channels.SequenceEqual(right.Channels), where);
                            for (int j = 0; j < left.Channels.Count; j++) Check(stage.Value(p, j) == other.Value(p, j), where);
                        }
                    }
                    else Check(y.StageSample == null, where);
                    Check((x with { Gradient = null, ClipStart = 0, StageSample = null }) ==
                          (y with { Gradient = null, ClipStart = 0, StageSample = null }),
                        $"draw identity, image, blend, transform and color of {where}");
                    Check(a.Sampler.Clips.Skip(x.ClipStart).Take(x.ClipCount).SequenceEqual(
                        b.Sampler.Clips.Skip(y.ClipStart).Take(y.ClipCount)), $"ancestor clips of {where}");
                    Check(x.Gradient is { } g ? y.Gradient is { } h && g.From == h.From && g.To == h.To &&
                        g.Stops.SequenceEqual(h.Stops) : y.Gradient is null, $"fill of {where}");
                }
                foreach (var target in hudTargets)
                    Check(a.Sampler.SampleHud(target, time) == b.Sampler.SampleHud(target, time), $"HUD {target} at {time:R}s");
            }

            // Known outputs guard against a comparison that only happens to sample stock/empty scenes.
            b.Sampler.Sample(.2, drawsB);
            Check(drawsB.All(x => x.Id != "static-sprite"), "zero clip width at its start hides the sprite");
            b.Sampler.Sample(.5, drawsB);
            Check(drawsB.Single(x => x.Id == "world").StageSample!.Value(1, 0) == 1 &&
                drawsB.Single(x => x.Id == "panel").StageSample!.Value(0, 0) == .75f, "animation peak and shader parameter");
            var sprite = drawsB.Single(x => x.Id == "static-sprite");
            Check(sprite.Image == Left && sprite.Opacity == .4f && sprite.Blend == StoryboardBlend.Add &&
                sprite.Sampling == StoryboardSampling.Nearest && sprite.ClipCount == 1,
                $"right-hand fade value, atlas crop, nearest sampling and additive clipping: {sprite}");
            foreach (var (time, image, repeat) in new[] { (4.126, Right, 0), (4.209, Left, 0), (4.626, Right, 1), (5.126, Right, 2) })
            {
                b.Sampler.Sample(time, drawsB);
                var frame = drawsB.Single(x => x.Id == "loop-sprite");
                Check(frame.Image == image && frame.Instance == new StoryboardInstance("pulse-repeat", repeat),
                    $"phased rational frame and placement identity at {time}s");
            }
            b.Sampler.Sample(.5625, drawsB);
            Check(drawsB.Where(x => x.Id == "note-light").Select(x => x.Instance).SequenceEqual(new StoryboardInstance?[]
            {
                new("note-anchor:b-hold", 0), new("note-anchor:a-line", 0),
            }), "coincident note anchors keep original IDs, independent draws and explicit order after input reversal");
            b.Sampler.Sample(.6875, drawsB);
            Check(drawsB.All(x => x.Id != "note-light"), "anchor placement neither repeats nor extends its fragment");
            b.Sampler.Sample(2.9, drawsB);
            Check(drawsB.Single(x => x.Id == "tick-light").Instance == new StoryboardInstance("typed:exact", 0),
                "explicit media anchor retains its key inside a group");
            foreach (var (time, image) in new[] { (3d, SheetFour), (Math.BitDecrement(3.25), SheetFour),
                (3.25, SheetZero), (3.584, SheetFour), (4.49, SheetFour) })
            {
                b.Sampler.Sample(time, drawsB);
                Check(drawsB.Single(x => x.Id == "sheet-sequence").Image == image,
                    $"nonlinear/reused grid crop and phased fractional once-hold sampling at {time:R}s");
            }
            b.Sampler.Sample(8.3125, drawsB);
            Check(drawsB.Single(x => x.Id == "note-light").Instance == new StoryboardInstance("beat-anchor:4+1/8", 0),
                "canonical exact beat key and pre-BPM fragment");
            b.Sampler.Sample(8.5625, drawsB);
            Check(drawsB.Single(x => x.Id == "beat-light").Instance == new StoryboardInstance("beat-anchor:4+1/4", 0),
                "anchor at the exact BPM cut uses the caller-selected fragment");
            var path = drawsB.Single(x => x.Id == "gradient-path");
            var centre = Vector2.Transform(new Vector2(path.Width / 2, path.Height / 2), path.Transform);
            Check(centre == new Vector2(480, 420) && path.Gradient is not null,
                $"cubic path knot and gradient survive the bound chart BPM change: centre={centre}");
            Check(drawsB.Count(x => x.Id == "bar-dots" && x.Kind == StoryboardDrawKind.SoftParticle &&
                x.Image is null && x.Opacity == 1 && x.Tint == Vector3.One && x.Width == 8 && x.Height == 8) == 3,
                "exact bar-clock burst at the BPM change draws three asset-free default-life dots");
            b.Sampler.Sample(Math.BitDecrement(8.5625), drawsB);
            Check(drawsB.All(x => x.Id != "bar-dots"), "bar burst is absent immediately before its exact boundary");
            b.Sampler.Sample(9.0625, drawsB);
            Check(drawsB.All(x => x.Id != "bar-dots"), "bar burst ends after exactly 500 media milliseconds");
            b.Sampler.Sample(1.45, drawsB);
            Check(drawsB.Any(x => x.Id == "atlas-sparks" && x.Image == Particle && x.Blend == StoryboardBlend.Add &&
                x.Opacity > 0 && x.Opacity < 1 && x.Tint != Vector3.One),
                "textured particle survives active end with additive blend and interpolated life appearance");
            b.Sampler.Sample(2.1875, drawsB);
            var spark = drawsB.Single(x => x.Id == "branch-spark");
            var sparkCenter = Vector2.Transform(new(spark.Width / 2, spark.Height / 2), spark.Transform);
            Check(spark.Image is null && spark.ParticleShape == StoryboardParticleShape.Spark &&
                spark.ParticleGlow == new StoryboardParticleGlow(4, .75f, Vector3.UnitY) &&
                spark.Transform.GetDeterminant() > 1 && spark.Transform.M12 != 0 && sparkCenter.X > 605 && sparkCenter.Y < 540,
                $"spark shape, colored glow, spin, stretch and the two acceleration fields: {sparkCenter}");
            b.Sampler.Sample(2.3125, drawsB);
            Check(drawsB.All(x => x.ParticleShape != StoryboardParticleShape.Spark && x.Image != BranchCrop) &&
                drawsB.Count(x => x.ParticleShape == StoryboardParticleShape.Ring && x.Blend == StoryboardBlend.Add &&
                    x.ParticleGlow == new StoryboardParticleGlow(2, .5f, null)) == 2,
                "the undelayed branch emits two additive rings exactly when the spark dies");
            b.Sampler.Sample(Math.BitDecrement(2.4375), drawsB);
            Check(drawsB.All(x => x.Image != BranchCrop), "the textured branch is absent before its delayed birth");
            b.Sampler.Sample(2.4375, drawsB);
            var branchDraws = drawsB.Where(x => x.ParticleShape == StoryboardParticleShape.Ring || x.Image == BranchCrop).ToArray();
            Check(branchDraws.Length == 3 && branchDraws[0].ParticleShape == StoryboardParticleShape.Ring &&
                branchDraws[1].ParticleShape == StoryboardParticleShape.Ring && branchDraws[2].Image == BranchCrop,
                "overlapping branches appear in authored route order");
            var child = branchDraws[2];
            Check(child.ParticleGlow == new StoryboardParticleGlow(2, .5f, Vector3.UnitX),
                "independent colored glow survives on the delayed textured branch");
            b.Sampler.Sample(2.5625, drawsB);
            var movingChild = drawsB.Single(x => x.Image == BranchCrop);
            Check(movingChild.Transform.M31 > child.Transform.M31, "the delayed branch inherits part of its parent's velocity");
            Check(drawsB.All(x => x.ParticleShape != StoryboardParticleShape.Ring) &&
                drawsB.Count(x => x.ParticleShape == StoryboardParticleShape.Shard && x.Transform.M12 < 0) == 2,
                "template death emits negatively rotated second-generation shards");
            b.Sampler.Sample(2.6875, drawsB);
            Check(drawsB.All(x => x.Image != BranchCrop), "the delayed branch ends after its template lifetime");
            Check(b.Sampler.SampleHud(StoryboardHudTarget.JudgmentStats, .062).Opacity == .75f &&
                Math.Abs(b.Sampler.SampleHud(StoryboardHudTarget.JudgmentStats, .1565).Opacity - .4375f) < 1e-6f &&
                b.Sampler.SampleHud(StoryboardHudTarget.JudgmentStats, .25) == StockHud &&
                b.Sampler.SampleHud(StoryboardHudTarget.DifficultyLabel, .064).Tint is not null &&
                b.Sampler.SampleHud(StoryboardHudTarget.BleedHealth, 8.5625).Tint is not null &&
                b.Sampler.SampleHud(StoryboardHudTarget.BleedHealth, 8.75) == StockHud, "HUD timing on both clocks");
            Console.WriteLine($"Shared sampler matched {samples.Length} media-time samples (draws, clip/fill/image, particles and HUD), image usage, backdrop, video and binding metadata.");
            return 0;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Semantic fixture failed: {e.Message}");
            return 1;
        }
    }

    private static (StoryboardChartCheck Binding, StoryboardSampler Sampler, double Duration) Load(string root, string chartId)
    {
        var preflight = StoryboardValidation.CheckPack(root);
        Check(preflight.IsValid && preflight.Diagnostics.Count == 0, $"pack preflight for {root}: {string.Join("; ", preflight.Diagnostics)}");
        var binding = preflight.Charts.Single();
        Check(binding is { Status: StoryboardChartCheckStatus.Valid, ScriptPath: "scene.uvsb", WorkingSet: not null } &&
            binding.ChartId == chartId, $"exact chart binding for {root}");
        var script = Path.Combine(root, "storyboard", binding.ScriptPath!);
        var document = Checked(StoryboardValidation.CheckSource(script));
        Check(document.UsesBarClock && document.Backdrop == new StoryboardBackdrop(StoryboardBackdropMode.Replace, new(16, 19, 26)),
            $"bar-clock and backdrop metadata for {root}");
        Check(document.Assets.Count == 4 && document.Assets.GetValueOrDefault("atlas") == "assets/art/atlas.PNG" &&
            document.Assets.GetValueOrDefault("atlas-alias") == "assets/art/atlas.PNG" &&
            document.Assets.GetValueOrDefault("particle") == "assets/art/particle.png" &&
            document.Assets.GetValueOrDefault("template-only") == "assets/art/template-only.png" &&
            document.Regions.GetValueOrDefault("particle-crop") == Particle &&
            document.Regions.GetValueOrDefault("branch-crop") == BranchCrop &&
            document.Regions.GetValueOrDefault("template-only-crop") == UnusedTemplateCrop,
            $"declared image paths and particle crops for {root}, including the unreachable template");
        Check(document.Regions.Where(p => p.Key.StartsWith("sheet:", StringComparison.Ordinal)).Count() == 2 &&
            document.Regions.GetValueOrDefault("sheet:0") == SheetZero &&
            document.Regions.GetValueOrDefault("sheet:4") == SheetFour,
            $"grid sheet emits only first-use region per selected cell for {root}");
        Check(document.VideoAssets.Values.Single() == new StoryboardVideoAsset("signal", "assets/art/signal.mp4"),
            $"video asset path for {root}");
        var cue = document.VideoClips.Single();
        Check(cue == new StoryboardVideoClip("signal-cue", "signal", 250, 750, 250) && cue.SourceSecondsAt(.5) == .5,
            $"video cue, cutoff and source offset for {root}");

        var pack = V2JsonDecoder.DecodePackFile(Path.Combine(root, "meta.json"));
        var entry = pack.Charts.Single(x => x.Id == chartId);
        var chart = V2JsonDecoder.DecodeChartFile(Path.Combine(root, entry.File));
        var audio = pack.ResolveAudio(entry);
        var duration = V2BuiltInAudioProbe.ProbeFile(Path.Combine(root, audio), audio).DurationSeconds;
        var sizes = document.Assets.ToDictionary(p => p.Key, p => ReadSize(Path.Combine(Path.GetDirectoryName(script)!, p.Value)));
        Check(sizes.Values.All(x => x == new StoryboardTextureSize(8, 4)), $"PNG metadata for {root}");
        var sampler = Checked(StoryboardSampler.Compile(document, sizes, new V2BpmTimeline(chart.Bpms, chart.AudioOffsetSec)));
        Check(sampler.HasHudOverrides, $"compiled HUD overrides for {root}");
        return (binding, sampler, duration);
    }

    private static StoryboardTextureSize ReadSize(string path)
    {
        using var png = File.OpenRead(path);
        Span<byte> header = stackalloc byte[24];
        png.ReadExactly(header); // pack preflight has already validated the PNG header
        return new(BinaryPrimitives.ReadInt32BigEndian(header[16..]), BinaryPrimitives.ReadInt32BigEndian(header[20..]));
    }

    private static T Checked<T>(StoryboardResult<T> result) where T : class =>
        result.Value ?? throw new InvalidDataException(result.Diagnostic?.ToString());

    private static void Check(bool ok, string subject)
    {
        if (!ok) throw new InvalidDataException(subject);
    }
}
