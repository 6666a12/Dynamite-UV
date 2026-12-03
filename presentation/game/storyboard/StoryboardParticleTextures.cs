using System.Globalization;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Game;

/// <summary>Five immutable procedural masks. The silhouette parameters also drive the analytic glow.</summary>
internal static class StoryboardParticleTextures
{
    private const int Size = 64;
    private const float SoftRadius = .5f, DotRadius = .455f, RingRadius = .3475f, RingHalfWidth = .1075f;
    private static readonly Vector2 SparkTipX = new(.48f, 0f), SparkTipY = new(0f, .47f), SparkNotch = new(.105f, .105f);
    private static readonly Vector2[] Shard = [new(-.43f, -.14f), new(.34f, -.19f), new(.49f, -.025f), new(-.15f, .26f), new(-.43f, .07f)];
    private static readonly Texture2D?[] Textures = new Texture2D?[5]; // At most 80 KiB of RGBA8, independent of the streamed assets.

    // Sampling publishes the immutable masks; a draw callback must never create a texture.
    internal static void Prepare(StoryboardParticleShape shape) => Textures[(int)shape] ??= Create(shape);
    internal static Texture2D? Prepared(StoryboardParticleShape shape) => Textures[(int)shape];

    private static Texture2D Create(StoryboardParticleShape shape)
    {
        var pixels = new byte[Size * Size * 4];
        const float radius = Size * .5f;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var p = new Vector2((x + .5f - radius) / Size, (y + .5f - radius) / Size);
                var alpha = shape == StoryboardParticleShape.SoftDot
                    ? 1f - Smooth(MathF.Min(1f, (p * 2f).Length())) // Legacy soft dot, including its falloff.
                    : 1f - Smooth(Math.Clamp(.5f + Size * Distance(shape, p), 0f, 1f));
                var offset = 4 * (y * Size + x);
                pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = 255;
                pixels[offset + 3] = (byte)MathF.Round(alpha * 255f);
            }
        }
        using var image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static float Distance(StoryboardParticleShape shape, Vector2 p)
    {
        switch (shape)
        {
            case StoryboardParticleShape.Dot:
                return p.Length() - DotRadius;
            case StoryboardParticleShape.Ring:
                return MathF.Abs(p.Length() - RingRadius) - RingHalfWidth;
            case StoryboardParticleShape.Spark:
                p = p.Abs();
                var nearest = MathF.Min(EdgeDistanceSquared(p, SparkTipX, SparkNotch), EdgeDistanceSquared(p, SparkNotch, SparkTipY));
                var inside = EdgeSide(p, SparkTipX, SparkNotch) >= 0 || EdgeSide(p, SparkNotch, SparkTipY) >= 0;
                return MathF.Sqrt(nearest) * (inside ? -1f : 1f);
            case StoryboardParticleShape.Shard:
                var distance = float.PositiveInfinity;
                var inner = true;
                for (var i = 0; i < Shard.Length; i++)
                {
                    var a = Shard[i];
                    var b = Shard[(i + 1) % Shard.Length];
                    distance = MathF.Min(distance, EdgeDistanceSquared(p, a, b));
                    inner &= EdgeSide(p, a, b) >= 0;
                }
                return MathF.Sqrt(distance) * (inner ? -1f : 1f);
            default:
                return p.Length() - SoftRadius;
        }
    }

    private static float EdgeSide(Vector2 p, Vector2 a, Vector2 b) => (b - a).Cross(p - a);

    private static float EdgeDistanceSquared(Vector2 p, Vector2 a, Vector2 b)
    {
        var d = b - a;
        var q = p - a;
        return (q - d * Math.Clamp(q.Dot(d) / d.LengthSquared(), 0f, 1f)).LengthSquared();
    }

    // Keep the analytic boundary in the GPU shader and the no-glow masks on the same contour.
    internal static readonly string DistanceShader = $$"""
        float side_of(vec2 p, vec2 a, vec2 b) {
            vec2 e = b - a;
            vec2 q = p - a;
            return e.x * q.y - e.y * q.x;
        }

        float edge_d2(vec2 p, vec2 a, vec2 b) {
            vec2 e = b - a;
            vec2 q = p - a;
            vec2 d = q - e * clamp(dot(q, e) / dot(e, e), 0.0, 1.0);
            return dot(d, d);
        }

        float shape_distance(int shape, vec2 p) {
            if (shape == {{ShapeId(StoryboardParticleShape.SoftDot)}}) return length(p) - {{Number(SoftRadius)}};
            if (shape == {{ShapeId(StoryboardParticleShape.Dot)}}) return length(p) - {{Number(DotRadius)}};
            if (shape == {{ShapeId(StoryboardParticleShape.Ring)}}) return abs(length(p) - {{Number(RingRadius)}}) - {{Number(RingHalfWidth)}};
            if (shape == {{ShapeId(StoryboardParticleShape.Spark)}}) {
                p = abs(p);
                vec2 a = {{Point(SparkTipX)}}, b = {{Point(SparkNotch)}}, c = {{Point(SparkTipY)}};
                float d = min(edge_d2(p, a, b), edge_d2(p, b, c));
                bool inside = side_of(p, a, b) >= 0.0 || side_of(p, b, c) >= 0.0;
                return sqrt(d) * (inside ? -1.0 : 1.0);
            }
            const vec2 shard[{{Shard.Length}}] = { {{string.Join(", ", Shard.Select(Point))}} };
            float d = 1e20;
            bool inside = true;
            for (int i = 0; i < {{Shard.Length}}; i++) {
                vec2 a = shard[i], b = shard[(i + 1) % {{Shard.Length}}];
                d = min(d, edge_d2(p, a, b));
                inside = inside && side_of(p, a, b) >= 0.0;
            }
            return sqrt(d) * (inside ? -1.0 : 1.0);
        }
        """;

    internal static int ShapeId(StoryboardParticleShape? shape) => shape is { } kind ? (int)kind + 1 : 0;
    private static string Number(float value) => value.ToString("0.0#######", CultureInfo.InvariantCulture);
    private static string Point(Vector2 v) => $"vec2({Number(v.X)}, {Number(v.Y)})";
}
