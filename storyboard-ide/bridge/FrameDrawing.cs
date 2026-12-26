using System.Numerics;
using DynamiteUniverse.Shared.Storyboard;

namespace StoryboardIde.Bridge;

internal static class FrameDrawing
{
    private static string Color(StoryboardColor c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
    public static string Background(StoryboardDocument doc) =>
        doc.Backdrop.Mode == StoryboardBackdropMode.Replace ? Color(doc.Backdrop.Color) : "#10151e";

    private static float[] Matrix(Matrix3x2 m) => [m.M11, m.M12, m.M21, m.M22, m.M31, m.M32];
    private static int Srgb(float v) =>
        (int)Math.Round(255 * Math.Clamp(v < .0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - .055, 0, 1));

    public static object Item(StoryboardDrawItem item, IReadOnlyList<StoryboardClipRect> clips,
        IReadOnlyDictionary<string, string> paths, int node)
    {
        var tint = item.Tint;
        return new
        {
            node, repeat = item.Instance?.RepeatIndex, matrix = Matrix(item.Transform), item.Width, item.Height, item.Opacity,
            stage = item.StageSample != null, filter = item.StageSample?.Stage.IsFilter == true,
            kind = item.Kind.ToString(), add = item.Blend == StoryboardBlend.Add,
            nearest = item.Sampling == StoryboardSampling.Nearest,
            rgb = new[] { Srgb(tint.X), Srgb(tint.Y), Srgb(tint.Z) },
            image = item.Image is { } img ? paths[img.AssetId] : null, item.Image?.Crop,
            particle = item.ParticleShape?.ToString(), glow = item.ParticleGlow != null,
            gradient = item.Gradient is { } g ? new
            {
                points = new[] { g.From.X, g.From.Y, g.To.X, g.To.Y },
                stops = g.Stops.Select(s => new { s.At, color = Color(s.Color) })
            } : null,
            clips = Enumerable.Range(item.ClipStart, item.ClipCount).Select(i =>
            {
                var c = clips[i];
                return new { matrix = Matrix(c.Transform), c.X, c.Y, c.Width, c.Height };
            })
        };
    }
}
