using Godot;

namespace DynamiteUniverse.Ui;

/// <summary>Maintains an optical target only while the core is visible. All device work is queued
/// onto the rendering thread, including release. A failed renderer leaves an explicit static fallback.</summary>
internal sealed partial class CoreLayer : Node2D
{
    private readonly Texture2Drd _target = new();
    private Task<OpticalMesh>? _read;
    private string _requested = "";
    private OpticalRenderer? _renderer;
    private int _boundQuality = -1;
    private volatile bool _live, _failure;
    private CorePose _previous;
    private string _key = "";
    private int _quality = -1;
    private Texture2D? _fallback;
    private string _fallbackName = "";
    private string _source = "";
    public bool Live => _live;
    public bool Failed => _failure;
    public override void _Ready()
    {
        _source = Godot.FileAccess.GetFileAsString(Finish.Base + "optics.glslinc");
        TextureFilter = TextureFilterEnum.Linear;
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ui/core_filter.gdshader") };
        _failure = RenderingServer.GetRenderingDevice() == null;
    }
    public void Set(Finish t, CorePose pose, Vector2 center, float side, int quality)
    {
        Position = center; Scale = Vector2.One * (side / 1024);
        if (_failure)
        {
            var path = t.File(pose.Lock > .58f ? "-lock-fallback.webp" : pose.Open > .5f ? "-mode-fallback.webp" : "-home-fallback.webp");
            if (path != _fallbackName)
            {
                _fallbackName = path; _fallback = GD.Load<Texture2D>(path);
                TextureFilter = TextureFilterEnum.LinearWithMipmaps;
                Material = null; QueueRedraw();
            }
            return;
        }
        if (_live && _previous == pose && _key == t.Id && _quality == quality) return;
        if (_requested != t.Id || _read == null)
        {
            _requested = t.Id;
            _read = MenuRuntime.Current.Meshes.Request(t);
        }
        if (!_read.IsCompleted) return;
        if (!_read.IsCompletedSuccessfully)
        {
            _failure = true; GD.PushError(_read.Exception?.GetBaseException().Message ?? "Core load canceled"); return;
        }
        var mesh = _read.Result;
        _previous = pose; _key = t.Id; _quality = quality;
        RenderingServer.CallOnRenderThread(Callable.From(() => UpdateRenderer(mesh, pose, quality)));
    }
    private void UpdateRenderer(OpticalMesh mesh, CorePose pose, int quality)
    {
        if (_failure) return;
        try
        {
            var rd = RenderingServer.GetRenderingDevice();
            if (_renderer == null || _boundQuality != quality)
            {
                var next = new OpticalRenderer(rd, _source, quality switch { 0 => 1536, 1 => 1120, _ => 800 }, quality);
                _target.TextureRdRid = next.Texture;
                _renderer?.Dispose(); _renderer = next; _boundQuality = quality;
                _live = true; Callable.From(QueueRedraw).CallDeferred();
            }
            _renderer.Render(mesh, pose);
        }
        catch (Exception ex) { GD.PushError(ex.ToString()); _live = false; _failure = true; }
    }
    public override void _Draw()
    {
        var image = _failure ? _fallback : _target;
        if (image != null && (_live || _failure)) DrawTextureRect(image, new(-512, -512, 1024, 1024), false);
    }
    public override void _ExitTree()
    {
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            if (_live || _renderer != null) _target.TextureRdRid = default;
            _renderer?.Dispose(); _renderer = null; _target.Dispose();
        }));
    }
}
