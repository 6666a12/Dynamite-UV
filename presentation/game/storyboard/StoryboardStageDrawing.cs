using System.Text;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Game;

public sealed class StageRenderException(StoryboardStage stage, StoryboardPart part, Exception error)
    : IOException($"{stage.Id}/{part.Id}: {error.Message}", error)
{
    public string ObjectId => stage.Id;
    public StoryboardPart Part => part;
}

/// <summary>One scene per compiled placement. Only immutable shader code and inputs are shared.</summary>
internal sealed class StoryboardStageDrawing : IDisposable
{
    private readonly Dictionary<StoryboardStage, Layer> _layers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Shader> _shaders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageTexture> _textures = new(StringComparer.Ordinal);
    private readonly List<StageFilterChain> _filters = [];
    private readonly List<Material> _materials = [];
    private readonly StoryboardCanvas _owner;

    // The viewport's RGB already includes coverage. Apply only the outer draw and inherited
    // entry fades to RGB. Zeroing source alpha for additive draws preserves the destination.
    private const string CompositeCode = """
        shader_type canvas_item;
        render_mode unshaded, blend_premul_alpha;
        uniform bool additive;
        void vertex() {
            COLOR.rgb *= COLOR.a;
            if (additive) COLOR.a = 0.0;
        }
        """;
    private Shader? _composite;
    private ShaderMaterial? _normal, _add;
    private SubViewport? _warmView;
    private int? _warmFrame;

    private sealed class Layer
    {
        public SubViewport? View;
        public StageWorld? World;
        public StageFilterChain? Filters;
        public ShaderMaterial? Surface;
        public readonly List<StageActor> Actors = [];
    }

    internal StoryboardStageDrawing(StoryboardCanvas owner, StoryboardSampler sampler, IReadOnlyDictionary<string, byte[]> files,
        StoryboardRenderQuality quality, Vector2I outputSize)
    {
        _owner = owner;
        byte[] Read(string name) => files.TryGetValue(name, out var bytes) ? bytes
            : throw new InvalidDataException($"Missing stage resource '{name}'.");
        try
        {
            var targets = StoryboardRenderPlan.Build(sampler, quality, outputSize.X, outputSize.Y);
            foreach (var pose in sampler.InitialStages)
            {
                var stage = pose.Stage;
                var layer = new Layer();
                _layers.Add(stage, layer);
                Node parent = stage.FilterParent == null ? owner : _layers[stage.FilterParent].Filters!.Input;
                if ((stage.IsWorld || stage.IsFilter) && _composite == null)
                {
                    _composite = new Shader { Code = CompositeCode };
                    _normal = new ShaderMaterial { Shader = _composite };
                    _add = new ShaderMaterial { Shader = _composite };
                    _add.SetShaderParameter("additive", true);
                }
                if (targets.TryGetValue(stage, out var target))
                {
                    layer.View = new SubViewport
                    {
                        Size = new(target.Width, target.Height), OwnWorld3D = true, TransparentBg = true,
                        Msaa3D = target.Samples == 2 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X,
                        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
                    };
                    parent.AddChild(layer.View);
                    layer.World = new StageWorld(layer.View);
                }
                List<ShaderMaterial>? passes = stage.IsFilter ? [] : null;
                foreach (var part in stage.Parts)
                {
                    try
                    {
                        var uniforms = MaterialFor(part, Read);
                        if (passes != null) passes.Add(uniforms!.Material);
                        else if (layer.View == null) layer.Surface = uniforms?.Material;
                        Material? material = part.Pbr ? StandardFor(part, Read) : uniforms?.Material;
                        layer.Actors.Add(new StageActor(part, uniforms, material, layer.World, Read));
                    }
                    catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException)
                    {
                        throw new StageRenderException(stage, part, error);
                    }
                }
                if (passes != null) _filters.Add(layer.Filters = new(parent, passes));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private StageUniforms? MaterialFor(StoryboardPart part, Func<string, byte[]> read)
    {
        if (part.Shader is not { } file) return null;
        if (!_shaders.TryGetValue(file, out var shader))
        {
            var code = Encoding.UTF8.GetString(read(file)).TrimStart('\uFEFF');
            // A failed shader otherwise looks like a valid parameterless material in Godot's runtime API.
            shader = new Shader { Code = code + "\nuniform float uvsb_compile_marker;\n" };
            _shaders.Add(file, shader);
        }
        var mode = part.Kind is StoryboardPartKind.Material or StoryboardPartKind.Filter ? Shader.Mode.CanvasItem : Shader.Mode.Spatial;
        if (shader.GetMode() != mode) throw new InvalidDataException($"{file}: expected a {mode} shader.");
        var types = new Dictionary<string, Variant.Type>(StringComparer.Ordinal);
        var textures = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in shader.GetShaderUniformList(false))
        {
            var info = entry.AsGodotDictionary();
            var name = info["name"].AsString();
            types[name] = (Variant.Type)info["type"].AsInt32();
            if (types[name] == Variant.Type.Object && info["hint_string"].AsString() == "Texture2D")
                textures.Add(name);
        }
        if (!types.ContainsKey("uvsb_compile_marker")) throw new InvalidDataException($"{file}: shader compilation failed.");
        var material = new ShaderMaterial { Shader = shader };
        _materials.Add(material);
        foreach (var (name,path) in part.Textures)
        {
            if (!textures.Contains(name))
                throw new InvalidDataException($"{file}: expected sampler2D '{name}'.");
            material.SetShaderParameter(name, TextureFor(path, read));
        }
        return new(material, part, types);
    }

    private ImageTexture TextureFor(string path, Func<string, byte[]> read)
    {
        if (_textures.TryGetValue(path, out var texture)) return texture;
        using var image = new Image();
        if (image.LoadPngFromBuffer(read(path)) != Error.Ok) throw new InvalidDataException($"Bad texture '{path}'.");
        _textures.Add(path, texture = ImageTexture.CreateFromImage(image));
        return texture;
    }

    private StandardMaterial3D StandardFor(StoryboardPart part, Func<string, byte[]> read)
    {
        var material = new StandardMaterial3D();
        _materials.Add(material);
        if (part.Albedo != null)
        {
            material.AlbedoTexture = TextureFor(part.Albedo, read);
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            if (part.Kind == StoryboardPartKind.Plane && !part.Channels.Any(c => c is "roughness" or "metallic"))
                material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        }
        if (part.Billboard)
        {
            material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
            material.BillboardKeepScale = true;
        }
        return material;
    }

    // Submit the actual meshes and one canvas draw per shader while the performance is hidden.
    // Waiting for a drawn frame does not guarantee all driver variants are compiled.
    internal bool Prime(StoryboardCanvas owner, StoryboardSampler sampler)
    {
        if (_warmFrame is { } frame)
        {
            if (Engine.GetFramesDrawn() == frame) return false;
            _warmView?.Free();
            _warmView = null;
            return true;
        }
        _warmFrame = Engine.GetFramesDrawn();
        var warmed = new HashSet<Shader>();
        foreach (var pose in sampler.InitialStages)
        {
            var material = Apply(pose, StoryboardBlend.Normal);
            if (!warmed.Add(material.Shader)) continue;
            if (_warmView == null)
            {
                _warmView = new SubViewport
                {
                    Size = new(16, 16), Disable3D = true,
                    RenderTargetUpdateMode = SubViewport.UpdateMode.Once
                };
                owner.AddChild(_warmView);
            }
            _warmView.AddChild(new ColorRect { Size = new(16, 16), Material = material });
        }
        return false;
    }

    internal ShaderMaterial Apply(StoryboardStageSample sample, StoryboardBlend blend, int start = -1)
    {
        var layer = _layers[sample.Stage];
        for (int i = 0; i < layer.Actors.Count; i++) layer.Actors[i].Sample(sample,i);
        if (layer.View != null) layer.View.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        if (layer.Filters is { } filters)
        {
            if (start >= 0) filters.Draw(_owner, start + 1, _owner.Items[start].FilterChildCount);
            filters.Update();
        }
        return layer.Surface ?? (blend == StoryboardBlend.Add ? _add! : _normal!);
    }

    internal Texture2D? Resolve(StoryboardStageSample sample)
    {
        var layer = _layers[sample.Stage];
        return (layer.Filters?.Output ?? layer.View)?.GetTexture();
    }

    internal void EndSample()
    {
        foreach (var filters in _filters) filters.EndSample();
    }

    internal void ClearCommands()
    {
        foreach (var filters in _filters) filters.Clear(false);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_warmView)) _warmView!.Free();
        _warmView = null;
        foreach (var filters in _filters) filters.Clear(true);
        _filters.Clear();
        foreach (var layer in _layers.Values.Reverse())
        {
            if (GodotObject.IsInstanceValid(layer.View)) layer.View!.Free();
            layer.World?.Dispose();
            if (layer.Filters is { } filters && GodotObject.IsInstanceValid(filters.Output)) filters.Output.Free();
        }
        _layers.Clear();
        _normal?.Dispose();
        _add?.Dispose();
        _composite?.Dispose();
        foreach (var material in _materials) material.Dispose();
        foreach (var shader in _shaders.Values) shader.Dispose();
        foreach (var texture in _textures.Values) texture.Dispose();
        _materials.Clear();
        _shaders.Clear();
        _textures.Clear();
    }
}
