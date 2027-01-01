using Godot;
using RD = Godot.RenderingDevice;
using Uses = Godot.RenderingDevice.TextureUsageBits;
using Format = Godot.RenderingDevice.DataFormat;
using Samples = Godot.RenderingDevice.TextureSamples;
using Cull = Godot.RenderingDevice.PolygonCullMode;
using Blend = Godot.RenderingDevice.BlendFactor;
using Flags = Godot.RenderingDevice.DrawFlags;
using System.Runtime.InteropServices;
namespace DynamiteUniverse.Ui;

// Render-thread only. Independent optical framebuffer with an opaque copy for refraction.
// This follows the v4.6 WebGL pass order instead of relying on glTF default glass.
internal sealed class OpticalRenderer : IDisposable
{
    private readonly RD _rd;
    private readonly List<Rid> _resources = new();
    private readonly Rid _depthShader, _shader, _depthPipe, _opaquePipe, _rearPipe, _frontPipe;
    private readonly Rid _shadowFrame, _frame, _color, _film, _motion, _depthSet;
    private readonly long _layout;
    private readonly Rid _shadowSampler, _sampler, _shadow, _empty;
    private readonly Samples _samples;
    private readonly int _pixels, _rays;
    private readonly Dictionary<string, Geometry> _geometry = new();
    private readonly Queue<(string Name, Rid[] Resources)> _residents = new();
    private readonly record struct Geometry(Rid Vertices, Rid Opaque, Rid Glass, Rid OpaqueSet, Rid GlassSet);
    private static readonly Color[] Clear = [new Color(0, 0, 0, 0)];
    public Rid Texture { get; }
    public OpticalRenderer(RD rd, string shader, int pixels, int quality)
    {
        _rd = rd;
        _pixels = pixels;
        _rays = quality switch { 0 => 4, 1 => 2, _ => 1 };
        _samples = quality == 0 ? Samples.Samples4 : Samples.Samples1;
        var side = quality switch { 0 => 2048, 1 => 1024, _ => 512 };
        try
        {
            _depthShader = Program(OpticalShaders.DepthVertex, "#version 450\nvoid main(){}", "DU · light depth");
            _shader = Program(OpticalShaders.Vertex, OpticalShaders.Materials + shader, "DU · ground glass");
            _motion = Keep(rd.UniformBufferCreate(CoreDrive.UniformBytes));
            _layout = rd.VertexFormatCreate([Field(0, 0, Format.R32G32B32Sfloat), Field(1, 12, Format.R32G32B32Sfloat), Field(2, 24, Format.R32G32Sfloat)]);
            _shadowSampler = Sampler(true); _sampler = Sampler(false);
            _shadow = Image(side, Format.D32Sfloat, Uses.DepthStencilAttachmentBit | Uses.SamplingBit);
            _shadowFrame = Keep(rd.FramebufferCreate([_shadow]));
            _depthSet = Keep(rd.UniformSetCreate([Buffer(0, _motion)], _depthShader, 0));
            var draw = Uses.ColorAttachmentBit | Uses.CanCopyFromBit | Uses.SamplingBit;
            _color = Image(pixels, Format.R8G8B8A8Unorm, draw, _samples);
            var depth = Image(pixels, Format.D32Sfloat, Uses.DepthStencilAttachmentBit, _samples);
            _frame = Keep(rd.FramebufferCreate([_color, depth]));
            _film = Image(pixels, Format.R8G8B8A8Unorm, Uses.SamplingBit | Uses.CanCopyToBit);
            _empty = Image(2, Format.R8G8B8A8Unorm, Uses.SamplingBit);
            Texture = _samples == Samples.Samples1 ? _color : Image(pixels, Format.R8G8B8A8Unorm, Uses.SamplingBit | Uses.CanCopyToBit | Uses.CanCopyFromBit);
            _depthPipe = Pipeline(true, Cull.Front, true);
            _opaquePipe = Pipeline(false, Cull.Back, true);
            _rearPipe = Pipeline(false, Cull.Front, false);
            _frontPipe = Pipeline(false, Cull.Back, true, true);
        }
        catch { Dispose(); throw; }
    }
    private Rid Keep(Rid value)
    {
        if (!value.IsValid) throw new InvalidOperationException("Failed to allocate an optical rendering resource");
        _resources.Add(value); return value;
    }
    public void Dispose()
    {
        for (int i = _resources.Count - 1; i >= 0; i--) _rd.FreeRid(_resources[i]);
        _resources.Clear();
    }
    private Rid Program(string vs, string fs, string name)
    {
        using var source = new RDShaderSource { SourceVertex = vs, SourceFragment = fs };
        using var spirv = _rd.ShaderCompileSpirVFromSource(source);
        if (spirv.CompileErrorVertex.Length + spirv.CompileErrorFragment.Length > 0)
            throw new InvalidOperationException(name + " " + spirv.CompileErrorVertex + " " + spirv.CompileErrorFragment);
        return Keep(_rd.ShaderCreateFromSpirV(spirv, name));
    }
    private static RDVertexAttribute Field(uint location, uint offset, Format format) =>
        new() { Location = location, Offset = offset, Stride = 32, Format = format };
    private Rid Image(int side, Format format, Uses usage, Samples samples = Samples.Samples1)
    {
        using var f = new RDTextureFormat { Format = format, Width = (uint)side, Height = (uint)side, UsageBits = usage, Samples = samples };
        using var v = new RDTextureView();
        return Keep(_rd.TextureCreate(f, v));
    }
    private Rid Sampler(bool compare)
    {
        using var s = new RDSamplerState
        {
            MagFilter = RD.SamplerFilter.Linear,
            MinFilter = RD.SamplerFilter.Linear,
            RepeatU = RD.SamplerRepeatMode.ClampToEdge,
            RepeatV = RD.SamplerRepeatMode.ClampToEdge,
            EnableCompare = compare,
            CompareOp = RD.CompareOperator.LessOrEqual
        };
        return Keep(_rd.SamplerCreate(s));
    }
    private static RDUniform Buffer(int index, Rid id)
    {
        var u = new RDUniform { Binding = index, UniformType = RD.UniformType.UniformBuffer };
        u.AddId(id); return u;
    }
    private static RDUniform Sample(int index, Rid sampler, Rid tex)
    {
        var u = new RDUniform { Binding = index, UniformType = RD.UniformType.SamplerWithTexture };
        u.AddId(sampler); u.AddId(tex); return u;
    }
    private Rid Pipeline(bool shadow, Cull cull, bool depthWrite, bool glass = false)
    {
        using var raster = new RDPipelineRasterizationState
        {
            CullMode = cull,
            FrontFace = shadow ? RD.PolygonFrontFace.Clockwise : RD.PolygonFrontFace.CounterClockwise
        };
        using var multisample = new RDPipelineMultisampleState { SampleCount = shadow ? Samples.Samples1 : _samples };
        using var depth = new RDPipelineDepthStencilState { EnableDepthTest = true, EnableDepthWrite = depthWrite, DepthCompareOperator = RD.CompareOperator.Less };
        using var blend = new RDPipelineColorBlendState();
        using var a = new RDPipelineColorBlendStateAttachment
        {
            EnableBlend = glass || !depthWrite,
            SrcColorBlendFactor = Blend.SrcAlpha,
            DstColorBlendFactor = Blend.OneMinusSrcAlpha,
            SrcAlphaBlendFactor = Blend.One,
            DstAlphaBlendFactor = Blend.OneMinusSrcAlpha
        };
        if (!shadow) blend.Attachments = [a];
        return Keep(_rd.RenderPipelineCreate(shadow ? _depthShader : _shader,
            _rd.FramebufferGetFormat(shadow ? _shadowFrame : _frame), _layout, RD.RenderPrimitive.Triangles, raster, multisample, depth, blend));
    }
    private Geometry Bind(OpticalMesh mesh)
    {
        if (_geometry.TryGetValue(mesh.Theme.Id, out var cached)) return cached;
        // Keep a pair for direct comparisons. Retire the previous mesh on the device
        // thread in reverse dependency order before allocating the next theme.
        if (_residents.Count == 2)
        {
            var prior = _residents.Dequeue();
            _geometry.Remove(prior.Name);
            for (int j = prior.Resources.Length - 1; j >= 0; j--)
            {
                var rid = prior.Resources[j];
                _rd.FreeRid(rid); _resources.Remove(rid);
            }
        }
        int first = _resources.Count;
        var positions = Keep(_rd.VertexBufferCreate((uint)mesh.Vertices.Length, mesh.Vertices));
        var vertices = Keep(_rd.VertexArrayCreate(mesh.Count, _layout, [positions, positions, positions]));
        var indices = Keep(_rd.IndexBufferCreate(mesh.Total, RD.IndexBufferFormat.Uint32, mesh.Indices));
        var solid = Keep(_rd.IndexArrayCreate(indices, 0, mesh.Solid));
        var glass = Keep(_rd.IndexArrayCreate(indices, mesh.Solid, mesh.Total - mesh.Solid));
        Rid mat = Keep(_rd.UniformBufferCreate((uint)mesh.Material.Length, mesh.Material));
        Rid Set(Rid texture) => Keep(_rd.UniformSetCreate([Buffer(0,_motion),Buffer(1,mat),
            Sample(2,_sampler,texture),Sample(3,_shadowSampler,_shadow)], _shader, 0));
        var bound = new Geometry(vertices, solid, glass, Set(_empty), Set(_film));
        _residents.Enqueue((mesh.Theme.Id, _resources.Skip(first).ToArray()));
        return _geometry[mesh.Theme.Id] = bound;
    }
    public void Render(OpticalMesh mesh, CorePose pose)
    {
        var g = Bind(mesh);
        Span<float> rows = stackalloc float[CoreDrive.UniformBytes / 4];
        CoreDrive.Fill(rows, mesh.Theme, pose, _pixels, _rays);
        _rd.BufferUpdate(_motion, 0, CoreDrive.UniformBytes, MemoryMarshal.AsBytes(rows));
        void Pass(long list, Rid pipeline, Rid uniforms, Rid indices)
        {
            _rd.DrawListBindRenderPipeline(list, pipeline);
            _rd.DrawListBindUniformSet(list, uniforms, 0);
            _rd.DrawListBindVertexArray(list, g.Vertices);
            _rd.DrawListBindIndexArray(list, indices);
            _rd.DrawListDraw(list, true, 1);
        }
        long id = _rd.DrawListBegin(_shadowFrame, Flags.ClearDepth);
        Pass(id, _depthPipe, _depthSet, g.Opaque);
        _rd.DrawListEnd();
        id = _rd.DrawListBegin(_frame, Flags.ClearDepth | Flags.ClearColor0, Clear);
        Pass(id, _opaquePipe, g.OpaqueSet, g.Opaque);
        _rd.DrawListEnd();
        if (_samples != Samples.Samples1) _rd.TextureResolveMultisample(_color, _film);
        else _rd.TextureCopy(_color, _film, Vector3.Zero, Vector3.Zero, new(_pixels, _pixels, 1), 0, 0, 0, 0);
        id = _rd.DrawListBegin(_frame);
        Pass(id, _rearPipe, g.GlassSet, g.Glass);
        Pass(id, _frontPipe, g.GlassSet, g.Glass);
        _rd.DrawListEnd();
        if (_samples != Samples.Samples1) _rd.TextureResolveMultisample(_color, Texture);
    }
}
