using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Game;

/// <summary>One padded draw command composites each particle's halo and body in its original slot.</summary>
internal sealed class StoryboardParticleGlowDrawing : IDisposable
{
    // Styles are immutable authored emitter settings, not per-particle states or texture keys.
    private readonly Dictionary<GlowStyle, ShaderMaterial> _materials = new();
    private Shader? _normal, _add;
    private readonly record struct GlowStyle(StoryboardBlend Blend, StoryboardParticleShape? Shape,
        float Strength, System.Numerics.Vector3? Color);

    internal ShaderMaterial Material(StoryboardBlend blend, StoryboardParticleShape? shape, StoryboardParticleGlow glow)
    {
        var style = new GlowStyle(blend, shape, glow.Strength, glow.Color);
        if (_materials.TryGetValue(style, out var material)) return material;
        var shader = blend == StoryboardBlend.Add ? _add ??= CreateShader(blend) : _normal ??= CreateShader(blend);
        material = new() { Shader = shader };
        material.SetShaderParameter("particle_shape", StoryboardParticleTextures.ShapeId(shape));
        material.SetShaderParameter("glow_strength", glow.Strength);
        if (glow.Color is { } color)
        {
            material.SetShaderParameter("has_glow_color", true);
            material.SetShaderParameter("glow_color", new Color(StoryboardCanvas.Encode(color.X),
                StoryboardCanvas.Encode(color.Y), StoryboardCanvas.Encode(color.Z)));
        }
        _materials.Add(style, material);
        return material;
    }

    public void Dispose()
    {
        foreach (var material in _materials.Values) material.Dispose();
        _materials.Clear();
        _normal?.Dispose();
        _add?.Dispose();
    }

    internal static bool TryGet(in StoryboardDrawItem item, out StoryboardParticleGlow glow)
    {
        // Emitters are root-only. Keep ordinary sprites and the clipped geometry path unchanged.
        if (item.ClipCount == 0 && item.ParticleGlow is { Width: > 0f, Strength: > 0f } active)
        {
            glow = active;
            return true;
        }
        glow = default;
        return false;
    }

    internal static Shader CreateShader(StoryboardBlend blend) => new()
    {
        Code = "shader_type canvas_item;\nrender_mode unshaded, " +
            (blend == StoryboardBlend.Add ? "blend_add;\n" : "blend_mix;\n") +
            StoryboardParticleTextures.DistanceShader + "\n" + GlowShader,
    };

    internal static void Draw(CanvasItem target, in StoryboardDrawItem item, Texture2D texture, float pad)
    {
        // The four corners carry the same overhang about UV center. The shader recovers the
        // UV radius from those corners without a per-particle material or instancing buffer.
        var u = MathF.Min(pad / item.Width, 1e6f);
        var v = MathF.Min(pad / item.Height, 1e6f);
        Span<Vector2> corners = [new(-pad, -pad), new(item.Width + pad, -pad),
            new(item.Width + pad, item.Height + pad), new(-pad, item.Height + pad)];
        Span<Vector2> uv = [new(-u, -v), new(1f + u, -v), new(1f + u, 1f + v), new(-u, 1f + v)];
        // A Canvas primitive retains one command and stays on Godot's batched triangle path,
        // unlike a polygon command that triangulates and builds resources for every particle.
        target.DrawPrimitive(corners, [StoryboardCanvas.Modulation(item)], uv, texture);
    }

    private static readonly string GlowShader = $$"""
        uniform int particle_shape = 0;
        uniform float glow_strength = 1.0;
        uniform bool has_glow_color = false;
        uniform vec4 glow_color : source_color = vec4(1.0);
        varying vec4 particle_tint;
        varying vec2 radius_uv;

        void vertex() {
            particle_tint = COLOR;
            radius_uv = max(abs(UV - vec2(0.5)) - vec2(0.5), vec2(0.0));
        }

        bool inside_uv(vec2 uv) {
            return all(greaterThanEqual(uv, vec2(0.0))) && all(lessThanEqual(uv, vec2(1.0)));
        }

        float falloff(float t) {
            return 1.0 - smoothstep(0.0, 1.0, t);
        }

        float texture_halo(sampler2D mask, vec2 uv, vec2 radius, float a) {
            if (a >= 0.999 || any(greaterThanEqual(abs(uv - vec2(0.5)) - vec2(0.5), radius))) {
                return 0.0;
            }
            // Finite local dilation of the alpha, not the sprite rectangle. Interleave the
            // angular phase to limit visible spokes; samples beyond this resident crop are zero.
            const vec2 rays[8] = { vec2(1.0, 0.0), vec2(0.707107, 0.707107), vec2(0.0, 1.0), vec2(-0.707107, 0.707107),
                vec2(-1.0, 0.0), vec2(-0.707107, -0.707107), vec2(0.0, -1.0), vec2(0.707107, -0.707107) };
            const mat2 phase = mat2(vec2(0.923880, 0.382683), vec2(-0.382683, 0.923880));
            float dilated = 0.0;
            for (int ring = 0; ring < 4; ring++) {
                float t = 0.15 + 0.24 * float(ring);
                float weight = falloff(t);
                if (dilated >= weight) break;
                for (int spoke = 0; spoke < 8; spoke++) {
                    vec2 ray = rays[spoke];
                    if (ring % 2 != 0) ray = phase * ray;
                    vec2 at = uv + ray * radius * t;
                    if (inside_uv(at)) dilated = max(dilated, textureLod(mask, at, 0.0).a * weight);
                }
            }
            // Opaque interiors never receive the glow, even when particle opacity is fading.
            return max(dilated - a, 0.0);
        }

        float procedural_halo(int shape, vec2 uv, float radius, float a) {
            if (radius <= 0.0 || a >= 0.999) return 0.0;
            float distance = shape_distance(shape, uv - vec2(0.5));
            // The soft dot has a broad intrinsic shoulder. Feather its nominal contour
            // without adding glow through the whole already-translucent body.
            float feather = (shape == {{StoryboardParticleTextures.ShapeId(StoryboardParticleShape.SoftDot)}})
                ? max(0.0078125, min(radius * 0.15, 0.055)) : 0.0078125;
            float rim = smoothstep(-feather, feather, distance);
            return rim * falloff(max(distance, 0.0) / radius) * (1.0 - a);
        }

        void fragment() {
            vec4 source = vec4(0.0);
            if (inside_uv(UV)) source = textureLod(TEXTURE, UV, 0.0);
            float halo = (particle_shape == 0 ? texture_halo(TEXTURE, UV, radius_uv, source.a)
                : procedural_halo(particle_shape, UV, radius_uv.x, source.a)) * glow_strength;
            float coverage = source.a + halo;
            vec3 edge = has_glow_color ? glow_color.rgb : particle_tint.rgb;
            vec3 rgb = (source.rgb * particle_tint.rgb * source.a + edge * halo) / max(coverage, 0.00001);
            COLOR = vec4(rgb, coverage * particle_tint.a);
        }
        """;
}
