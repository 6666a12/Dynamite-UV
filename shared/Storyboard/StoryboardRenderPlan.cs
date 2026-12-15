namespace DynamiteUniverse.Shared.Storyboard;

public enum StoryboardRenderQuality { Economy, Standard, High, Offline }

public readonly record struct StoryboardRenderTarget(int Width, int Height, int Samples);

/// <summary>One allocation per 3D placement. Geometry, camera parameters and UVs stay in authored units.</summary>
public static class StoryboardRenderPlan
{
    internal const int MaxPixels = 3840 * 2160;
    internal const int MaxSide = 4096;

    public static IReadOnlyDictionary<StoryboardStage, StoryboardRenderTarget> Build(
        StoryboardSampler sampler, StoryboardRenderQuality quality, int outputWidth = 1920, int outputHeight = 1080)
    {
        // The game letterboxes a 16:9 canvas. Only its usable pixels contribute to sampling density.
        var native = outputWidth > 0 && outputHeight > 0
            ? Math.Min(outputWidth / 1920d, outputHeight / 1080d) : 1d;
        var density = quality switch
        {
            StoryboardRenderQuality.Economy => 2d / 3,
            StoryboardRenderQuality.High => native,
            StoryboardRenderQuality.Offline => 2 * native,
            _ => 1d
        };
        var samples = quality == StoryboardRenderQuality.Economy ? 2 : 4;
        var worlds = new List<(StoryboardStage Stage, double Scale)>();
        foreach (var pose in sampler.InitialStages)
        {
            var stage = pose.Stage;
            if (!stage.IsWorld) continue;
            var scale = Math.Min(stage.MaxScale * density, MaxSide / (double)Math.Max(stage.Width, stage.Height));
            worlds.Add((stage, scale));
        }

        // Reserve all targets together, including placements that do not overlap in time.
        // A common reduction keeps their relative density and accounts for Godot's 2-pixel minimum.
        static int Pixels(float extent, double scale) => Math.Max(2, (int)Math.Floor(extent * scale + 1e-7));
        long Area(double factor) => worlds.Sum(w => (long)Pixels(w.Stage.Width, w.Scale * factor)
            * Pixels(w.Stage.Height, w.Scale * factor));
        var reduction = 1d;
        if (Area(1) > MaxPixels)
        {
            double low = 0, high = 1;
            for (var i = 0; i < 32; i++)
            {
                var mid = (low + high) / 2;
                if (Area(mid) <= MaxPixels) low = mid;
                else high = mid;
            }
            reduction = low;
        }
        var targets = new Dictionary<StoryboardStage, StoryboardRenderTarget>(ReferenceEqualityComparer.Instance);
        foreach (var (stage, scale) in worlds)
            targets.Add(stage, new(Pixels(stage.Width, scale * reduction), Pixels(stage.Height, scale * reduction), samples));
        return targets;
    }
}
