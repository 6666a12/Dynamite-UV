using DynamiteUniverse.Shared.Storyboard;
using static DynamiteUniverse.Storyboard.Sdk.UvsbTokens;

namespace DynamiteUniverse.Storyboard.Sdk;

internal sealed class StageDraft(bool world)
{
    internal bool World => world;
    internal List<StagePartDraft> Parts { get; } = [];
}

internal sealed class StagePartDraft(string header, SourceCall? call)
{
    internal string Header => header;
    internal SourceCall? Call => call;
    internal Dictionary<string, double> Bases { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, SceneTrack> Tracks { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> Textures { get; } = new(StringComparer.Ordinal);
    internal List<string> Fields { get; } = [];
    internal List<double[]> Vertices { get; } = [];
    internal List<(int A,int B,int C)> Triangles { get; } = [];
}

public sealed class WorldBuilder<T>
{
    private readonly SceneObject _node;
    internal WorldBuilder(SceneObject node)
    {
        node.Scene.Assets.State.AssertAuthoring();
        if (node.Kind != NodeKind.Rect || node.Stage != null)
            throw SceneChecks.Error("Scene3D needs a free rectangle.", node.Call, id: node.Id);
        _node = node;
        node.Stage = new(true);
    }

    public StagePartBuilder<T> Node(string id) => new(_node, "node", id);
    public StagePartBuilder<T> Surface(string id, string? shader = null) => new(_node, "surface", id, shader);
    public StagePartBuilder<T> DefineMesh(string id) => new(_node, "mesh-def", id);
    public void DefineModel(string id, string file) => _ = new StagePartBuilder<T>(_node, "model-def", id, file: file);
    public StagePartBuilder<T> Instance(string id, string use, string? animation = null, string? shader = null) =>
        new(_node, "instance", id, shader, animation: animation, use: use);
    public void Instances(string prefix, string use, int count, Action<int, StagePartBuilder<T>> configure,
        string? animation = null, string? shader = null)
    {
        _node.Scene.Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        if (count < 0) throw SceneChecks.Error("Negative instance count.", call, id: _node.Id);
        AuthorCallbacks.RequireSynchronous(configure, "Instances", call, _node.Id);
        for (int i = 0; i < count; i++)
        {
            var id = prefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            AuthorCallbacks.InvokeBody(part => configure(i, part), Instance(id, use, animation, shader), "Instances", call, id);
        }
    }

    public StagePartBuilder<T> ImagePlane(string id, string path, double width) => Plane(id).Albedo(path, width);
    public StagePartBuilder<T> Camera(string id) => new(_node, "camera", id);
    public StagePartBuilder<T> Box(string id, string? shader = null) => new(_node, "box", id, shader);
    public StagePartBuilder<T> Plane(string id, string? shader = null) => new(_node, "plane", id, shader);
    public StagePartBuilder<T> Mesh(string id, string? shader = null) => new(_node, "mesh", id, shader);
    public StagePartBuilder<T> Sun(string id) => new(_node, "sun", id);
    public StagePartBuilder<T> Point(string id) => new(_node, "point", id);
    public StagePartBuilder<T> Spot(string id) => new(_node, "spot", id);
    public StagePartBuilder<T> Model(string id, string file, string? animation = null, string? shader = null) =>
        new(_node, "model", id, shader, file, animation);
}

public sealed class StagePartBuilder<T>
{
    private readonly SceneObject _node;
    private readonly StagePartDraft _part;

    internal StagePartBuilder(SceneObject node, string kind, string id, string? shader = null,
        string? file = null, string? animation = null, string? use = null)
    {
        _node = node;
        var assets = node.Scene.Assets;
        assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        AssetRegistry.ValidateId(id, call);
        if (kind == "material" && node.Stage != null)
            throw SceneChecks.Error("Only one surface per drawable.", call, id: node.Id);
        var header = kind + " " + Quote(id);
        if (use != null) header += " use=" + Quote(use);
        if (shader != null) header += " shader=" + Quote(assets.RegisterStageFile(shader));
        if (file != null) header += " file=" + Quote(assets.RegisterStageFile(file));
        if (animation != null) header += " animation=" + Quote(animation);
        _part = new(header, call);
        (node.Stage ??= new(false)).Parts.Add(_part);
    }

    public StagePartBuilder<T> Set(string name, double value)
    {
        _node.Scene.Assets.State.AssertAuthoring();
        if (!double.IsFinite(value) || !_part.Bases.TryAdd(name, value))
            throw SceneChecks.Error("Invalid or repeated stage value.", _part.Call, id: _node.Id);
        return this;
    }
    private StagePartBuilder<T> Field(string line)
    {
        _node.Scene.Assets.State.AssertAuthoring();
        _part.Fields.Add(line);
        return this;
    }

    public StagePartBuilder<T> Parent(string id) => Field("parent " + Quote(id));
    public StagePartBuilder<T> Paint(string id) => Field("paint " + Quote(id));
    public StagePartBuilder<T> Slot(int index, string surface) => Field($"slot {SceneSerializer.Number(index)} {Quote(surface)}");
    public StagePartBuilder<T> Billboard() => Field("billboard");
    public StagePartBuilder<T> Albedo(string path, double? width = null) =>
        Field("albedo " + Quote(_node.Scene.Assets.RegisterStageFile(path)) + (width is { } w ? " width=" + SceneSerializer.Number(w) : ""));
    public StagePartBuilder<T> Pbr(double red, double green, double blue, double metallic = 0, double roughness = 1) =>
        Set("red", red).Set("green", green).Set("blue", blue).Set("metallic", metallic).Set("roughness", roughness);
    public StagePartBuilder<T> Position(double x, double y, double z) => Set("x", x).Set("y", y).Set("z", z);
    public StagePartBuilder<T> Rotation(double x, double y, double z) => Set("rx", x).Set("ry", y).Set("rz", z);
    public StagePartBuilder<T> Scale(double x, double y, double z) => Set("sx", x).Set("sy", y).Set("sz", z);
    public StagePartBuilder<T> Uniform(string name, double value) => Set("u." + name, value);
    public StagePartBuilder<T> Texture(string name, string path)
    {
        if (!_part.Textures.TryAdd(name, _node.Scene.Assets.RegisterStageFile(path)))
            throw SceneChecks.Error("Duplicate texture.", _part.Call, id: _node.Id);
        return this;
    }
    public StagePartBuilder<T> Vertex(double x, double y, double z, double u, double v, double nx, double ny, double nz)
    {
        _node.Scene.Assets.State.AssertAuthoring();
        _part.Vertices.Add([x,y,z,u,v,nx,ny,nz]);
        return this;
    }
    public StagePartBuilder<T> Triangle(int a, int b, int c)
    {
        _node.Scene.Assets.State.AssertAuthoring();
        _part.Triangles.Add((a,b,c));
        return this;
    }
    public StagePartBuilder<T> Progress(Action<TrackBuilder<T,double>> body) => Track("progress", body);
    public StagePartBuilder<T> Track(string name, Action<TrackBuilder<T,double>> body)
    {
        _node.Scene.Assets.State.AssertAuthoring();
        var source = AuthorErrors.Capture();
        AuthorCallbacks.RequireSynchronous(body, "Stage track", source, _node.Id);
        var spec = name == "progress" ? new PropertySpec(name, false, 0, 1) : new PropertySpec(name, false);
        var track = new SceneTrack(spec, source, false);
        if (!_part.Tracks.TryAdd(name, track))
            throw SceneChecks.Error("Duplicate stage track.", source, id: _node.Id);
        AuthorCallbacks.InvokeBody(body, new(_node, track), "Stage track", source, _node.Id);
        return this;
    }
}
