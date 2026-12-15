using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

/// <summary>Exercise transparent 3D output against a non-black 2D destination, before video encoding.</summary>
internal static class StageQualityCheck
{
    public static async Task Run(Node owner)
    {
        const string source = """
            storyboard 0
            shape "panel" kind="rect" width=240 height=180 clock="media-ms" {
                active from=0 until=5000
                base "position.x" 120
                base "position.y" 90
                track "opacity" {
                    key at=0 value=1
                    key at=1000 value=0.5
                    key at=2000 value=1
                    key at=3000 value=0.5
                    key at=4000 value=0
                }
                track "blend" { key at=0 value="normal"; key at=2000 value="add" }
                scene3d {
                    camera "lens" { base "z" 2; base "ortho" 2 }
                    plane "sheet" shader="surface.gdshader" { base "rz" 27 }
                }
            }
            """;
        var doc = StoryboardDocument.Parse(source, "blend.uvsb");
        var compiled = StoryboardSampler.Compile(doc.Value ?? throw new InvalidDataException(doc.Diagnostic?.ToString()),
            new Dictionary<string, StoryboardTextureSize>());
        var sampler = compiled.Value ?? throw new InvalidDataException(compiled.Diagnostic?.ToString());
        var view = new SubViewport { Size = new(240, 180), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        owner.AddChild(view);
        view.AddChild(new ColorRect { Size = new(240, 180), Color = new Color(.16f, .23f, .3f) });
        var files = new Dictionary<string, byte[]>
        {
            ["surface.gdshader"] = """
                shader_type spatial;
                render_mode unshaded, cull_disabled;
                void fragment() { ALBEDO = vec3(0.46, 0.13, 0.05); ALPHA = 0.5; }
                """u8.ToArray()
        };
        var grouped = source.Replace("shape \"panel\"", """
            group "glass" clock="media-ms" {
                active from=0 until=5000
                filter "pass" shader="identity.gdshader"
                shape "panel"
            """).Replace("height=180 clock=\"media-ms\"", "height=180") + "\n}";
        var filtered = StoryboardSampler.Compile(StoryboardDocument.Parse(grouped, "glass.uvsb").Value!,
            new Dictionary<string, StoryboardTextureSize>()).Value!;
        files.Add("identity.gdshader", """
            shader_type canvas_item;
            render_mode unshaded, blend_disabled;
            void fragment() { COLOR = texture(TEXTURE, UV); }
            """u8.ToArray());
        foreach (var quality in Enum.GetValues<StoryboardRenderQuality>())
        foreach (var withFilter in new[] { false, true })
        {
            var canvas = new StoryboardCanvas(withFilter ? filtered : sampler, _ => null, stageData: files,
                quality: quality, outputSize: new(2560, 1440));
            view.AddChild(canvas);
            var world = canvas.GetChildren().OfType<SubViewport>().Single();
            if (withFilter)
                world = world.GetChildren().OfType<SubViewport>().Single().GetChildren().OfType<SubViewport>().Single();
            var expectedSize = quality switch
            {
                StoryboardRenderQuality.Economy => new Vector2I(160, 120),
                StoryboardRenderQuality.High => new Vector2I(320, 240),
                StoryboardRenderQuality.Offline => new Vector2I(640, 480),
                _ => new Vector2I(240, 180)
            };
            if (world.Size != expectedSize || world.Msaa3D != (quality == StoryboardRenderQuality.Economy
                    ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X))
                throw new InvalidDataException($"Incorrect render target for {quality}.");
            foreach (var (time, opacity, additive, entry) in new[] { (0, 1f, false, 1f), (1, .5f, false, 1f),
                         (2, 1f, true, 1f), (3, .5f, true, 1f), (4, 0f, true, 1f), (0, 1f, false, .5f),
                         (3, .5f, true, .5f), (0, 1f, false, 1f) })
            {
                canvas.Modulate = new Color(1, 1, 1, entry);
                canvas.Sample(time);
                await owner.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var output = view.GetTexture().GetImage();
                using var raw = world.GetTexture().GetImage();
                var bg = output.GetPixel(4, 4);
                var src = raw.GetPixel(world.Size.X / 2, world.Size.Y / 2);
                if (src.A is < .25f or > .75f || src.R < .1f) throw new InvalidDataException($"Missing plane {src}.");
                var dst = output.GetPixel(120, 90);
                var expected = src * (entry * opacity) + bg * (additive ? 1f : 1f - src.A * entry * opacity);
                if (Math.Abs(dst.R - expected.R) > .02f || Math.Abs(dst.G - expected.G) > .02f ||
                    Math.Abs(dst.B - expected.B) > .02f)
                    throw new InvalidDataException($"{quality} t={time} raw={src} bg={bg} actual={dst} expected={expected}");
            }
            GD.Print($"STAGE_BLEND_OK quality={quality} filter={withFilter} size={world.Size} msaa={world.Msaa3D}");
            canvas.Finish();
            canvas.Free();
        }
        view.Free();
    }
}
