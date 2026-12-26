using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Shared.Chart.V2;

namespace StoryboardIde.Stage;

// Video paths refer only to the private cache created by the bridge.
internal sealed record ChartInput(string Id, string Title, string Difficulty, string? DifficultyKey, int? Level, byte[] Data);
internal sealed record Snapshot(int SceneId, ChartInput Chart, string? Source, Dictionary<string, string> Paths,
    Dictionary<string, byte[]> Images, double Duration, double DisplayEnd, Dictionary<string, byte[]>? StageData = null,
    Dictionary<string, VideoAsset>? Videos = null);

internal sealed class Performance : IDisposable
{
    private readonly Dictionary<StoryboardImage, Texture2D> _textures = [];
    private readonly Dictionary<string, Image> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _paths;
    private readonly StoryboardGradientPage? _page;
    private long _remainingPixels = 32_000_000;
    public StoryboardCanvas Canvas { get; }
    public StoryboardSampler Sampler { get; }
    public Color? Replacement { get; }

    public Performance(Snapshot input, V2BpmTimeline timeline)
    {
        var parsed = StoryboardValidation.CheckSourceText(input.Source!);
        var doc = parsed.Value ?? throw new InvalidDataException(parsed.Diagnostic?.ToString());
        _paths = input.Paths;
        try
        {
            foreach (var (id, bytes) in input.Images)
            {
                var image = new Image();
                _images.Add(id, image);
                if (image.LoadPngFromBuffer(bytes) != Error.Ok || image.IsEmpty())
                    throw new InvalidDataException("PNG decode failed");
                if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
            }
            var sizes = _paths.ToDictionary(pair => pair.Key, pair =>
            {
                var image = _images[pair.Value];
                return new StoryboardTextureSize(image.GetWidth(), image.GetHeight());
            });
            var compiled = StoryboardSampler.Compile(doc, sizes, timeline);
            Sampler = compiled.Value ?? throw new InvalidDataException(compiled.Diagnostic?.ToString());
            var color = doc.Backdrop.Color;
            if (doc.Backdrop.Mode == StoryboardBackdropMode.Replace)
                Replacement = new Color(color.R / 255f, color.G / 255f, color.B / 255f);
            if (Sampler.Gradients.Count > 0) _page = new(Sampler.Gradients);
            foreach (var use in Sampler.BuildImageUsage(input.DisplayEnd)) Prepare(use.Image);
            Canvas = new StoryboardCanvas(Sampler, key => _textures[key], stageData: input.StageData,
                outputSize: new(1920, 1080)) { Gradients = _page };
        }
        catch { Dispose(); throw; }
        finally
        {
            foreach (var image in _images.Values) image.Dispose();
            _images.Clear();
        }
    }

    private void Prepare(StoryboardImage key)
    {
        if (_textures.ContainsKey(key)) return;
        var original = _images[_paths[key.AssetId]];
        var pixels = key.Crop is { } region ? (long)region.Width * region.Height :
            (long)original.GetWidth() * original.GetHeight();
        if ((_remainingPixels -= pixels) < 0) throw new InvalidDataException("Stage texture budget exceeded");
        if (key.Crop is { } crop)
        {
            using var part = original.GetRegion(new Rect2I(crop.X, crop.Y, crop.Width, crop.Height));
            _textures[key] = ImageTexture.CreateFromImage(part);
        }
        else _textures[key] = ImageTexture.CreateFromImage(original);
    }

    public void Dispose()
    {
        _page?.Dispose();
        foreach (var texture in _textures.Values) texture.Dispose();
        _textures.Clear();
    }
}
