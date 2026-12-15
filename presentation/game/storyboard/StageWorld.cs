using DynamiteUniverse.Shared.Storyboard;
using Godot;
using Kind = DynamiteUniverse.Shared.Storyboard.StoryboardPartKind;

namespace DynamiteUniverse.Game;

/// <summary>World-local hierarchy and surface bindings. Imported prototypes never enter the live tree.</summary>
internal sealed class StageWorld(SubViewport view) : IDisposable
{
    private readonly Dictionary<string, Node3D> _parents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Node> _models = new(StringComparer.Ordinal);
    private readonly Dictionary<IReadOnlyList<StoryboardVertex>, ArrayMesh> _meshes = new(ReferenceEqualityComparer.Instance);
    internal readonly Dictionary<string, Material> Surfaces = new(StringComparer.Ordinal);

    internal void Attach(StoryboardPart part, Node3D node)
    {
        Node parent = part.Parent == null ? view : _parents[part.Parent];
        parent.AddChild(node);
        if (part.Kind == Kind.Node) _parents.Add(part.Id, node);
    }

    internal Node Instantiate(string path, Func<string, byte[]> read)
    {
        if (!_models.TryGetValue(path, out var prototype))
        {
            using var document = new GltfDocument();
            using var state = new GltfState();
            if (document.AppendFromBuffer(read(path), "", state) != Error.Ok || document.GenerateScene(state) is not Node scene)
                throw new InvalidDataException($"Cannot load GLB '{path}'.");
            _models.Add(path, prototype = scene);
        }
        return prototype.Duplicate() ?? throw new InvalidDataException($"Cannot instantiate '{path}'.");
    }

    internal ArrayMesh MeshFor(StoryboardPart part)
    {
        if (_meshes.TryGetValue(part.Vertices, out var existing)) return existing;
        var mesh = new ArrayMesh();
        _meshes.Add(part.Vertices, mesh);
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = part.Vertices.Select(v => new Vector3(v.Position.X,v.Position.Y,v.Position.Z)).ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = part.Vertices.Select(v => new Vector3(v.Normal.X,v.Normal.Y,v.Normal.Z)).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = part.Vertices.Select(v => new Vector2(v.Uv.X,v.Uv.Y)).ToArray();
        arrays[(int)Mesh.ArrayType.Index] = part.Indices.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    public void Dispose()
    {
        foreach (var model in _models.Values) model.Free();
        _models.Clear();
        foreach (var mesh in _meshes.Values) mesh.Dispose();
        _meshes.Clear();
    }
}
