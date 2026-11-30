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
            finally
            {
                try { encoder.StandardInput.Close(); }
                catch (IOException) { /* FFmpeg may already have closed its stdin; check exit below. */ }
                if (!encoder.WaitForExit(90_000))
                {
                    encoder.Kill();
                    throw new IOException("FFmpeg finalization timed out.");
                }
            }
            if (encoder.ExitCode != 0) throw new IOException($"FFmpeg failed with exit code {encoder.ExitCode}.");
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

    private static Process StartEncoder(string exe, string audio, string output, int start, int count)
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
            "-metadata", "title=AFTERLIGHT / UVSB Particle Studies", output);
        return Process.Start(options) ?? throw new IOException("Could not start FFmpeg.");
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(_canvas)) _canvas!.Finish();
        foreach (var texture in _textures.Values) texture.Dispose();
        _textures.Clear();
    }
}
