using DynamiteUniverse.Game;
using Godot;

namespace StoryboardIde.Stage;

internal sealed record VideoAsset(string AbsolutePath, int Width, int Height, int FrameRateNumerator,
    int FrameRateDenominator, int FrameCount, int[] KeyframeIndices, string Codec);

// Seek decisions use the presentation index selected by the validated bridge clip.
// Poll on the render thread. Neither a slow seek nor a missing codec blocks Godot's event pump.
internal sealed class VideoLayer(Dictionary<string, VideoAsset> assets) : IDisposable
{
    public TextureRect View { get; } = new()
    {
        Size = new(1920, 1080), Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
    };
    private VideoAsset? _asset;
    private StoryboardVideoDecoder? _decoder;
    private ImageTexture? _texture;
    private int _due = -1;
    public int Shown { get; private set; } = -1;
    public string? Error { get; private set; }

    public void Request(string? id, int due)
    {
        if (id == null || due < 0)
        {
            if (_asset != null) Dispose();
            return;
        }
        var asset = assets[id];
        try
        {
            if (_asset != asset)
            {
                Dispose();
                _asset = asset;
                Error = null;
                _decoder = new(asset.AbsolutePath, asset.Width, asset.Height, asset.FrameRateNumerator,
                    asset.FrameRateDenominator, asset.FrameCount, 5, 64L << 20, asset.KeyframeIndices, asset.Codec);
            }
            if (_decoder == null) return;
            if (_due < 0 || due < _due || due > _due + 12)
            {
                _decoder.Seek(due);
                Shown = -1;
                View.Visible = false;
            }
            _due = due;
        }
        catch (Exception ex) { Fail(ex.Message); }
    }

    public bool Poll()
    {
        if (_decoder == null || _asset == null || Shown == _due) return true;
        if (_decoder.Error is { } error) { Fail(error); return true; }
        if (!_decoder.TryTakeFrame(_due, out var frame)) return false;
        using (frame)
        {
            if (frame.Index != _due) return false;
            using var image = Image.CreateFromData(_asset.Width, _asset.Height, false, Image.Format.Rgba8, frame.Rgba);
            if (_texture == null) View.Texture = _texture = ImageTexture.CreateFromImage(image);
            else _texture.Update(image);
            Shown = frame.Index;
            View.Visible = true;
            return true;
        }
    }

    private void Fail(string reason)
    {
        Error = reason;
        _decoder?.Dispose();
        _decoder = null;
        View.Visible = false;
        Shown = -1;
    }

    public void Dispose()
    {
        View.Visible = false;
        View.Texture = null;
        _texture?.Dispose();
        _texture = null;
        _decoder?.Dispose();
        _decoder = null;
        _asset = null;
        _due = Shown = -1;
    }
}
