using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

internal static class EnsembleCheck
{
    internal static async Task Run(CaptureScene root, string pack, string directory, string? encoderPath)
    {
        var result = StoryboardValidation.OpenBoundPreview(Path.GetFullPath(pack), "switchyard");
        var preview = result.Preview ?? throw new InvalidDataException(string.Join("\n", result.Check.Diagnostics));
        if (Directory.Exists(directory)) throw new IOException("Use a new checkpoint directory.");
        Directory.CreateDirectory(directory);
        var view = new SubViewport { Size = new(1920,1080), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        root.AddChild(view);
        await CheckTextures(root, view, preview.ScriptDirectory);
        var (canvas, input) = CreateCanvas(preview, view.Size);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        if (input.IsAlive || preview.StageData.Count == 0)
            throw new InvalidDataException("Live canvas retained import bytes or invalidated the preview snapshot.");
        view.AddChild(canvas);
        canvas.Hide();
        while (!canvas.PrimeStages()) await root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        canvas.Show();
        double[] times = [.25, 5.625, 2.125, 15, .25];
        byte[]? first = null;
        for (int i = 0; i < times.Length; ++i)
        {
            await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
            // Multiple timeline changes may arrive before Godot consumes the queued draws.
            if (i == 3) canvas.Sample(3);
            canvas.Sample(times[i]);
            await root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = view.GetTexture().GetImage();
            if (image.IsEmpty() || image.SavePng(Path.Combine(directory, $"ensemble-{i}.png")) != Error.Ok)
                throw new IOException("Cannot read ensemble frame.");
            if (i == 0) first = image.GetData();
            if (i == times.Length - 1 && !image.GetData().SequenceEqual(first!))
                throw new InvalidDataException("Pixels changed after seeking through an inactive group.");
            if (i == 3)
            {
                if (canvas.ActiveDrawItems != 0) throw new InvalidDataException("Inactive group still drawing.");
                canvas.InvalidateTextureCommands();
                continue;
            }
            var axis = image.GetPixel(405,540);
            var outer = image.GetPixel(260,540);
            var gap = image.GetPixel(330,540);
            if (image.GetPixel(938,531).B < .85 || image.GetPixel(970,531).R < .85 ||
                image.GetPixel(938,510).B > .4)
                throw new InvalidDataException("The billboard lost its PNG or 2:1 aspect ratio.");
            if (i <= 1)
            {
                var gold = image.GetPixel(i == 0 ? 970 : 1290, i == 0 ? 202 : 465);
                var ice = image.GetPixel(i == 0 ? 883 : 1259, i == 0 ? 211 : 382);
                var bead = image.GetPixel(i == 0 ? 974 : 1399, i == 0 ? 90 : 440);
                var tinted = image.GetPixel(i == 0 ? 510 : 860, i == 0 ? 526 : 101);
                if (gold.R < .6 || gold.B > .3 || ice.B < .6 || ice.R > .3 ||
                    bead.R < .6 || tinted.R > .25 || tinted.B < .6)
                    throw new InvalidDataException("Parent motion, instanced mesh or material overrides changed.");
            }
            var left = Center(image,834,true);
            var right = Center(image,1086,false);
            GD.Print($"ENSEMBLE_FRAME t={times[i]} axis={axis} outer={outer} gap={gap} centers={left},{right}");
            if (outer.G < .95 || gap.B > .35 || axis.B < .95 || axis.G < .53 || axis.G > .75 ||
                i == 0 && axis.G > .58 || i == 1 && axis.G < .69)
                throw new InvalidDataException("Filter order, clipping or compositor isolation failed.");
            if (i == 0 && (left < 610 || right > 470) || i == 1 && (left > 470 || right < 610))
                throw new InvalidDataException("GLB instances did not animate independently.");
        }
        if (encoderPath != null)
            await root.RecordStage(canvas, view, encoderPath, Path.Combine(pack, preview.AudioRelativePath), directory, "Ensemble");
        canvas.Finish();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (StoryboardCanvas, WeakReference) CreateCanvas(StoryboardBoundPreview preview, Vector2I size)
    {
        var files = preview.StageData.ToDictionary(p => p.Key, p => p.Value.ToArray());
        var input = new WeakReference(files["assets/diamond.glb"]);
        return (new StoryboardCanvas(preview.Sampler, _ => null, stageData: files, outputSize: size), input);
    }

    private static async Task CheckTextures(Node root, SubViewport view, string directory)
    {
        const string source = """
            storyboard 0
            asset "a" file="assets/art/signals.png"
            asset "b" file="assets/art/signals.png"
            region "c" asset="a" x=0 y=0 width=2 height=2
            region "d" asset="b" x=0 y=0 width=2 height=2
            region "e" asset="b" x=2 y=0 width=2 height=2
            group "filtered" clock="media-ms" {
                active from=0 until=1000
                filter "grade" shader="assets/grade.gdshader"
                sprite "first" asset="c" { active from=0 until=500 }
                sprite "alias" asset="d" { active from=0 until=500 }
                sprite "other" asset="e" { active from=0 until=500 }
                sprite "whole" asset="b" { active from=500 until=1000 }
            }
            """;
        var parsed = StoryboardDocument.Parse(source, "texture-check.uvsb");
        var doc = parsed.Value ?? throw new InvalidDataException(parsed.Diagnostic!.ToString());
        using var png = Image.LoadFromFile(Path.Combine(directory, "assets/art/signals.png"));
        var sizes = doc.Assets.Keys.ToDictionary(id => id, _ => new StoryboardTextureSize(png.GetWidth(), png.GetHeight()));
        var compiled = StoryboardSampler.Compile(doc, sizes);
        var sampler = compiled.Value ?? throw new InvalidDataException(compiled.Diagnostic!.ToString());
        using var textures = new ValidationTextures(directory, doc.Assets);
        const string shader = "assets/grade.gdshader";
        var files = new Dictionary<string, byte[]> { [shader] = File.ReadAllBytes(Path.Combine(directory, shader)) };
        var canvas = new StoryboardCanvas(sampler, textures.Resolve, stageData: files);
        view.AddChild(canvas);
        try
        {
            canvas.Sample(0);
            await root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var crop = new StoryboardCrop(0, 0, 2, 2);
            var first = textures.Resolve(new("a", crop));
            if (textures.Count != 2 || !ReferenceEquals(first, textures.Resolve(new("b", crop))))
                throw new InvalidDataException("Texture aliases or distinct crops were grouped incorrectly.");
            textures.EndSample(canvas);
            if (textures.Count != 0 || GodotObject.IsInstanceValid(first))
                throw new InvalidDataException("Previous sample retained a texture.");
            await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
            canvas.Sample(.5);
            await root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (textures.Count != 1) throw new InvalidDataException("Texture window did not advance.");
            canvas.Finish();
            textures.EndSample(canvas);
            GD.Print("VALIDATION_TEXTURES_OK slots=2,0,1,0");
        }
        finally { canvas.Free(); }
    }

    private static int Center(Image image, int cx, bool amber)
    {
        int sum = 0, count = 0;
        for (int y = 330; y <= 750; y += 2)
        for (int x = cx - 42; x <= cx + 42; x += 2)
        {
            var p = image.GetPixel(x,y);
            if (amber ? p.R > .4 && p.B < .35 : p.B > .5 && p.R < .35) { sum += y; count++; }
        }
        if (count < 900) throw new InvalidDataException($"Missing GLB at {cx}.");
        return sum / count;
    }
}
