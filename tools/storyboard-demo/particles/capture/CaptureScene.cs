using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

public partial class CaptureScene : Node2D
{
    private const int Width = 1920, Height = 1080, Fps = 60, TotalFrames = 2160;
    private readonly Dictionary<StoryboardImage, Texture2D> _textures = new();
    private StoryboardCanvas? _canvas;

    public override async void _Ready()
    {
        try
        {
            var args = OS.GetCmdlineUserArgs();
            if (args is ["--validate-render", var root, var chart, var report])
            {
                var issue = await RenderValidation.Run(this, root, chart);
                File.WriteAllText(report, JsonSerializer.Serialize(issue));
                GetTree().Quit(issue == null ? 0 : 1);
                return;
            }
            if (args is ["--ensemble", var ensemble, var folder, ..] && args.Length <= 4)
            {
                using var log = new RenderValidation();
                OS.AddLogger(log);
                try
                {
                    await EnsembleCheck.Run(this, ensemble, folder, args.Length == 4 ? args[3] : null);
                    log.ThrowOnError();
                }
                finally { OS.RemoveLogger(log); }
                GD.Print("ENSEMBLE_OK");
                GetTree().Quit(0);
                return;
            }
            if (args is ["--check-stage-quality"])
            {
                await StageQualityCheck.Run(this);
                GetTree().Quit(0);
                return;
            }
            if (args is ["--stage" or "--stage-standard" or "--stage-economy", var pack, var directory, ..] && args.Length <= 4)
            {
                var quality = args[0] switch
                {
                    "--stage-standard" => StoryboardRenderQuality.Standard,
                    "--stage-economy" => StoryboardRenderQuality.Economy,
                    _ => StoryboardRenderQuality.Offline
                };
                await CaptureStage(pack, directory, args.Length == 4 ? args[3] : null, quality);
                GetTree().Quit(0);
                return;
            }
            if (args.Length is not (3 or 5))
                throw new ArgumentException("Usage: <generated bundle> <ffmpeg exe> <output.mp4> [start frame count].");
            if (DisplayServer.GetName() == "headless")
                throw new InvalidOperationException("A rendering display driver is required for GPU readback.");
            var start = args.Length == 5 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 0;
            var count = args.Length == 5 ? int.Parse(args[4], CultureInfo.InvariantCulture) : TotalFrames;
            if (start < 0 || start >= TotalFrames || count <= 0 || count > TotalFrames - start)
                throw new ArgumentOutOfRangeException(nameof(args), "Frame range must lie inside [0,2160).");

            var bundle = Path.GetFullPath(args[0]);
            var output = Path.GetFullPath(args[2]);
            if (!output.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Output must end in .mp4.");
            var outputDir = Path.GetDirectoryName(output)!;
            var stem = Path.GetFileNameWithoutExtension(output);
            var partial = Path.Combine(outputDir, stem + ".partial.mp4");
            var checkpointDir = Path.Combine(outputDir, stem + "-raw");
            if (File.Exists(output) || File.Exists(partial) || Directory.Exists(checkpointDir))
                throw new IOException("Refusing to replace recording, partial, or checkpoint folder for " + output);
            Directory.CreateDirectory(outputDir);

            var checkedSource = StoryboardValidation.CheckSource(Path.Combine(bundle, "afterlight.uvsb"));
            var document = checkedSource.Value ?? throw new InvalidDataException(checkedSource.Diagnostic?.ToString());
            if (document.UsesBarClock || document.Backdrop.Mode != StoryboardBackdropMode.Replace || document.VideoClips.Count != 0)
                throw new InvalidDataException("Expected a media clock, opaque backdrop, and no video clips.");
            var sampler = LoadTextures(document, bundle);
            var checkpoints = Checkpoints(Path.Combine(bundle, "checkpoints.json"));
            if (checkpoints.Keys.Any(frame => frame >= start && frame < start + count))
                Directory.CreateDirectory(checkpointDir);
            var color = document.Backdrop.Color;
            RenderingServer.SetDefaultClearColor(new Color(color.R / 255f, color.G / 255f, color.B / 255f));
            Engine.MaxFps = 0;
            var view = new SubViewport
            {
                Size = new Vector2I(Width, Height), Disable3D = true, TransparentBg = false,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            AddChild(view);
            _canvas = new StoryboardCanvas(sampler, lookup => _textures[lookup]);
            view.AddChild(_canvas);

            using var encoder = StartEncoder(args[1], Path.Combine(bundle, "afterlight.wav"), partial, start, count);
            try
            {
                var frames = encoder.StandardInput.BaseStream;
                var watch = Stopwatch.StartNew();
                var renderer = RenderingServer.GetCurrentRenderingMethod();
                GD.Print($"AFTERLIGHT_CAPTURE renderer={renderer} size={Width}x{Height} fps={Fps} mode=cpu-region start={start} frames={count} textures={_textures.Count}");
                for (var frame = start; frame < start + count; ++frame)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    _canvas.Sample(frame / (double)Fps);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = view.GetTexture().GetImage();
                    if (image.IsEmpty() || image.GetWidth() != Width || image.GetHeight() != Height)
                        throw new IOException($"Invalid viewport readback at frame {frame}.");
                    if (image.GetFormat() != Image.Format.Rgb8) image.Convert(Image.Format.Rgb8);
                    if (checkpoints.TryGetValue(frame, out var label))
                    {
                        var path = Path.Combine(checkpointDir, $"{frame:0000}-{label}.png");
                        if (image.SavePng(path) != Error.Ok) throw new IOException("Cannot write checkpoint " + path);
                        GD.Print($"AFTERLIGHT_CHECKPOINT frame={frame} name={label} items={_canvas.ActiveDrawItems}");
                    }
                    var data = image.GetData();
                    if (data.Length != Width * Height * 3) throw new IOException("Unexpected RGB buffer length.");
                    frames.Write(data);
                    if ((frame - start + 1) % 240 == 0)
                        GD.Print($"AFTERLIGHT_PROGRESS frames={frame - start + 1}/{count} elapsed_s={watch.Elapsed.TotalSeconds:F1}");
                }
                frames.Flush();
            }
            finally { FinishEncoder(encoder); }
            File.Move(partial, output);
            GD.Print($"AFTERLIGHT_DONE frames={count} bytes={new FileInfo(output).Length}");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private async Task CaptureStage(string pack, string directory, string? encoderPath, StoryboardRenderQuality quality)
    {
        var result = StoryboardValidation.OpenBoundPreview(Path.GetFullPath(pack), "switchyard");
        var preview = result.Preview ?? throw new InvalidDataException(string.Join("\n", result.Check.Diagnostics));
        if (Directory.Exists(directory)) throw new IOException("Use a new checkpoint directory.");
        Directory.CreateDirectory(directory);
        RenderingServer.SetDefaultClearColor(new Color(0.012f, 0.024f, 0.070f));
        var view = new SubViewport { Size = new(1920,1080), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(view);
        _canvas = new StoryboardCanvas(preview.Sampler, _ => null, stageData: preview.StageData,
            quality: quality, outputSize: view.Size);
        var world = _canvas.GetChildren().OfType<SubViewport>().Single();
        GD.Print($"STAGE_QUALITY quality={quality} target={world.Size} msaa={world.Msaa3D}");
        view.AddChild(_canvas);
        _canvas.Hide();
        if (_canvas.PrimeStages()) throw new InvalidDataException("Expected a stage preparation draw.");
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!_canvas.PrimeStages()) throw new InvalidDataException("Stage preparation did not finish.");
        _canvas.Show();
        double[] times = [0.25, 2.125, 4.125, 5.625, 6.125, 7.125, 10.125, 1.65, 2.125];
        var centers = new double[times.Length];
        byte[]? reference = null;
        for (int i = 0; i < times.Length; i++)
        {
            _canvas.Sample(times[i]);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = view.GetTexture().GetImage();
            if (image.IsEmpty() || image.SavePng(Path.Combine(directory, $"stage-{i}.png")) != Error.Ok)
                throw new IOException("Unable to read back stage.");
            // Inside the dial only the skinned diamond is amber. Reject an empty or frozen model.
            int count = 0, sumY = 0;
            for (int y = 350; y < 730; y += 4)
            for (int x = 900; x <= 1020; x += 4)
            {
                var pixel = image.GetPixel(x, y);
                if (pixel.R > .4f && pixel.B < .35f) { count++; sumY += y; }
            }
            if (count < 300) throw new InvalidDataException($"Missing diamond at {times[i]}.");
            centers[i] = sumY / (double)count;
            if (i == 1) reference = image.GetData();
            if (i == times.Length - 1 && !image.GetData().SequenceEqual(reference!))
                throw new InvalidDataException("Stage pixels changed after seeking back.");
        }
        if (centers[0] - centers[1] < 40 || centers[1] - centers[2] < 40 || centers[2] - centers[3] < 40 ||
            Math.Abs(centers[3] - centers[4]) > 1 || Math.Abs(centers[3] - centers[5]) > 1 ||
            Math.Abs(centers[6] - centers[1]) > 1)
            throw new InvalidDataException("GLB animation did not advance, hold and reverse as authored.");
        GD.Print("STAGE_SEEK_OK frames=" + times.Length + " centers=" +
            string.Join(",", centers.Select(y => Math.Round(y))));
        if (encoderPath != null)
            await RecordStage(_canvas, view, encoderPath, Path.Combine(pack, preview.AudioRelativePath), directory, "Meridian");
        _canvas.Finish();
    }

    internal async Task RecordStage(StoryboardCanvas canvas, SubViewport view, string encoderPath,
        string audio, string directory, string title)
    {
        const int frames = Fps * 12;
        var output = Path.Combine(directory, title + ".mp4");
        using var encoder = StartEncoder(encoderPath, audio, output, 0, frames, title);
        try
        {
            for (int frame = 0; frame < frames; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                canvas.Sample(frame / (double)Fps);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = view.GetTexture().GetImage();
                if (image.GetFormat() != Image.Format.Rgb8) image.Convert(Image.Format.Rgb8);
                encoder.StandardInput.BaseStream.Write(image.GetData());
            }
        }
        finally { FinishEncoder(encoder); }
        GD.Print($"STAGE_VIDEO_OK frames={frames}");
    }

    private StoryboardSampler LoadTextures(StoryboardDocument document, string directory)
    {
        var sizes = new Dictionary<string, StoryboardTextureSize>(StringComparer.Ordinal);
        var images = new Dictionary<string, Image>(StringComparer.Ordinal);
        try
        {
            foreach (var (id, path) in document.Assets)
            {
                var png = Image.LoadFromFile(Path.Combine(directory, path));
                images.Add(id, png);
                if (png.IsEmpty()) throw new InvalidDataException("PNG failed to decode: " + path);
                if (png.GetFormat() != Image.Format.Rgba8) png.Convert(Image.Format.Rgba8);
                sizes.Add(id, new(png.GetWidth(), png.GetHeight()));
            }
            var compiled = StoryboardSampler.Compile(document, sizes);
            var sampler = compiled.Value ?? throw new InvalidDataException(compiled.Diagnostic?.ToString());
            foreach (var use in sampler.BuildImageUsage(TotalFrames / (double)Fps))
            {
                var binding = use.Image;
                var source = images[binding.AssetId];
                if (binding.Crop is { } crop)
                {
                    // Production StoryboardTextureStore decodes RGBA8, then physically crops before GPU upload.
                    // The atlas overview plate is separate; the actual emitter never receives the full atlas RID.
                    using var region = source.GetRegion(new Rect2I(crop.X, crop.Y, crop.Width, crop.Height));
                    _textures.Add(binding, ImageTexture.CreateFromImage(region));
                }
                else _textures.Add(binding, ImageTexture.CreateFromImage(source));
            }
            return sampler;
        }
        finally
        {
            foreach (var image in images.Values) image.Dispose();
        }
    }

    private static Dictionary<int, string> Checkpoints(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        var result = new Dictionary<int, string>();
        foreach (var item in json.RootElement.EnumerateArray())
        {
            var frame = item.GetProperty("frame").GetInt32();
            var label = item.GetProperty("name").GetString() ?? "";
            if (frame is < 0 or >= TotalFrames || label.Length == 0 ||
                label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
                throw new InvalidDataException("Invalid frame or name in checkpoint manifest.");
            result.Add(frame, label);
        }
        return result;
    }

    private static void FinishEncoder(Process encoder)
    {
        try { encoder.StandardInput.Close(); }
        catch (IOException) { /* FFmpeg may already have closed its stdin; check exit below. */ }
        if (!encoder.WaitForExit(90_000))
        {
            encoder.Kill();
            throw new IOException("FFmpeg finalization timed out.");
        }
        if (encoder.ExitCode != 0) throw new IOException($"FFmpeg failed with exit code {encoder.ExitCode}.");
    }

    private static Process StartEncoder(string exe, string audio, string output, int start, int count,
        string title = "AFTERLIGHT / UVSB Particle Studies")
    {
        if (!File.Exists(audio)) throw new FileNotFoundException("Missing original WAV; run prepare first.", audio);
        var options = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
        void Add(params string[] args) { foreach (var arg in args) options.ArgumentList.Add(arg); }
        static string Seconds(int frames) => (frames / (double)Fps).ToString("0.000000", CultureInfo.InvariantCulture);
        Add("-hide_banner", "-loglevel", "error", "-nostdin", "-xerror", "-n", "-f", "rawvideo", "-pixel_format", "rgb24",
            "-video_size", $"{Width}x{Height}", "-framerate", $"{Fps}", "-i", "pipe:0");
        if (start > 0) Add("-ss", Seconds(start));
        Add("-t", Seconds(count), "-i", audio, "-map", "0:v:0", "-map", "1:a:0", "-filter_threads", "2",
            "-vf", "scale=out_color_matrix=bt709:out_range=tv,setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709",
            "-pix_fmt", "yuv420p", "-color_range", "tv",
            "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-c:v", "libx264", "-preset", "veryfast",
            "-crf", "16", "-threads:v", "8", "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart", "-map_metadata", "-1",
            "-metadata", "title=" + title, output);
        return Process.Start(options) ?? throw new IOException("Could not start FFmpeg.");
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(_canvas)) _canvas!.Finish();
        foreach (var texture in _textures.Values) texture.Dispose();
        _textures.Clear();
    }
}
