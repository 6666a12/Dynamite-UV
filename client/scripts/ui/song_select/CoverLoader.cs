using Godot;
using DynamiteUniverse.Game;

namespace DynamiteUniverse.Ui;

// One decoder per shelf. A flick changes the visible range instead of queuing every
// row it crossed. Only the main thread publishes or evicts a texture.
internal sealed class CoverLoader(Action<Task> watch, Func<ChartPack, bool> isCurrent) : IDisposable
{
    internal sealed record Cover(string Path, Texture2D? Texture, Color? Tint);
    private const int MaxSide = 1024, Capacity = 10;
    private readonly List<Cover> _cache = new(Capacity + 1);
    private string? _selected;
    private ChartPack? _transfer;
    private bool _busy, _disposed;
    internal Cover? Current { get; private set; }
    internal bool Pending => _selected != null && Current == null;

    private Cover? Find(string? path)
    {
        if (path == null) return null;
        for (int i = 0; i < _cache.Count; i++)
        {
            var entry = _cache[i];
            if (entry.Path != path) continue;
            if (i > 0) { _cache.RemoveAt(i); _cache.Insert(0, entry); }
            return entry;
        }
        return null;
    }

    internal Texture2D? Thumbnail(ChartPack pack) => Find(pack.CoverPath)?.Texture;

    internal void Select(ChartPack? pack)
    {
        _selected = pack?.CoverPath;
        Current = Find(_selected);
        if (!_busy && Pending) watch(Read(_selected!));
    }

    internal void QueueVisible(List<TrackRow> rows, int first, int last)
    {
        if (_busy || _disposed || _transfer != null) return;
        for (int i = Math.Max(0, first); i < Math.Min(last, rows.Count); i++)
        {
            var path = rows[i].Pack.CoverPath;
            if (path == null || Find(path) != null) continue;
            watch(Read(path));
            return;
        }
    }

    private static Image? ReadPixels(string path)
    {
        if (!path.StartsWith("res://", StringComparison.Ordinal)) return Res.LoadRawImage(path);
        // In the development project Godot can read the original demo image
        // directly. A remapped resource may only exist as an imported texture.
        if (Res.WithVirtualFileAccess(() => Godot.FileAccess.FileExists(path))
            && path.GetExtension().ToLowerInvariant() is "png" or "jpg" or "jpeg" or "webp")
            return Res.WithVirtualFileAccess(() => Res.LoadRawImage(path));
        var texture = Res.WithVirtualFileAccess(() => Res.LoadTexture(path));
        return texture?.GetImage();
    }

    private static Image? Decode(string path)
    {
        var image = ReadPixels(path);
        if (image == null) return null;
        try
        {
            if (image.IsEmpty() || image.IsCompressed() && image.Decompress() != Error.Ok)
                throw new InvalidDataException("曲绘解码失败");
            var size = image.GetSize();
            int longer = Math.Max(size.X, size.Y);
            if (longer > MaxSide)
            {
                image.Resize(Math.Max(1, size.X * MaxSide / longer), Math.Max(1, size.Y * MaxSide / longer),
                    Image.Interpolation.Trilinear);
            }
            image.GenerateMipmaps();
            return image;
        }
        catch { image.Dispose(); throw; }
    }

    private async Task Read(string path)
    {
        _busy = true;
        try
        {
            while (true)
            {
                Cover next;
                try
                {
                    using var image = await Task.Run(() => Decode(path));
                    if (_disposed && _transfer == null) return;
                    next = image == null ? new(path, null, null)
                        : new(path, ImageTexture.CreateFromImage(image), CoverArt.Sample(image));
                }
                catch (Exception e)
                {
                    GD.PushWarning($"无法读取曲绘 {path} · {e.Message}");
                    next = new(path, null, null);
                }
                if (_transfer != null)
                {
                    if (_selected == path && isCurrent(_transfer))
                        CoverTextureCache.Remember(path, next.Texture);
                    else next.Texture?.Dispose();
                }
                else if (!_disposed)
                {
                    if (path == _selected) Current = next;
                    _cache.Insert(0, next);
                    if (_cache.Count > Capacity)
                    {
                        int oldest = ReferenceEquals(_cache[^1], Current) ? _cache.Count - 2 : _cache.Count - 1;
                        _cache[oldest].Texture?.Dispose();
                        _cache.RemoveAt(oldest);
                    }
                }
                // A new selection always takes precedence over the next thumbnail.
                if (!Pending || path == _selected || _disposed && _transfer == null) return;
                path = _selected!;
            }
        }
        finally { _busy = false; }
    }

    internal void HandOff(ChartPack pack)
    {
        // START never waits for optional artwork. A pending cover may still arrive
        // for the same run before restart / results use the one-entry game cache.
        _transfer = pack;
        CoverTextureCache.Remember(_selected, Current?.Texture);
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var entry in _cache)
            if (_transfer == null || !ReferenceEquals(entry, Current)) entry.Texture?.Dispose();
        _cache.Clear();
    }
}
