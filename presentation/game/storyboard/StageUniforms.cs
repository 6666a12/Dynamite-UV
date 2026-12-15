using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Game;

/// <summary>Resolve shader inputs once. Each binding belongs to one material instance.</summary>
internal sealed class StageUniforms
{
    internal ShaderMaterial Material { get; }
    private readonly bool _songTime, _localTime, _size;
    private readonly List<(string Name, Variant.Type Type, int[] Indices)> _values = [];

    internal StageUniforms(ShaderMaterial material, StoryboardPart part, Dictionary<string, Variant.Type> types)
    {
        Material = material;
        _songTime = BuiltIn("uv_song_time", Variant.Type.Float);
        _localTime = BuiltIn("uv_local_time", Variant.Type.Float);
        _size = BuiltIn("uv_size", Variant.Type.Vector2);

        bool BuiltIn(string name, Variant.Type expected)
        {
            if (!types.TryGetValue(name, out var actual)) return false;
            if (actual != expected) throw new InvalidDataException($"{part.Shader}: {name} expects {expected}.");
            return true;
        }

        var channels = part.Channels.Select((name, index) => (name, index))
            .Where(c => c.name.StartsWith("u.", StringComparison.Ordinal))
            .GroupBy(c => c.name.Split('.')[1], StringComparer.Ordinal);
        foreach (var group in channels)
        {
            var name = group.Key;
            var type = types.GetValueOrDefault(name);
            int count = type switch
            {
                Variant.Type.Float => 1,
                Variant.Type.Vector2 => 2,
                Variant.Type.Vector3 => 3,
                Variant.Type.Vector4 or Variant.Type.Color => 4,
                _ => throw new InvalidDataException($"{part.Shader}: missing or unsupported uniform '{name}'.")
            };
            var indices = Enumerable.Repeat(-1, count).ToArray();
            foreach (var (path, index) in group)
            {
                int component = path == "u." + name ? (count == 1 ? 0 : -1)
                    : count == 1 ? -1 : "xyzw".IndexOf(path[^1]);
                if (component < 0 || component >= count)
                    throw new InvalidDataException($"{part.Shader}: '{path}' does not match {type}.");
                indices[component] = index;
            }
            if (indices.Contains(-1))
                throw new InvalidDataException($"{part.Shader}: bind every component of '{name}' ({type}).");
            _values.Add((name, type, indices));
        }
    }

    internal void Sample(StoryboardStageSample frame, int part)
    {
        if (_songTime) Material.SetShaderParameter("uv_song_time", (float)frame.Seconds);
        if (_localTime) Material.SetShaderParameter("uv_local_time", (float)frame.LocalSeconds);
        if (_size) Material.SetShaderParameter("uv_size", new Vector2(frame.Stage.Width, frame.Stage.Height));
        foreach (var (name, type, indices) in _values)
        {
            float V(int i) => frame.Value(part, indices[i]);
            Variant value = type switch
            {
                Variant.Type.Float => V(0),
                Variant.Type.Vector2 => new Vector2(V(0), V(1)),
                Variant.Type.Vector3 => new Vector3(V(0), V(1), V(2)),
                Variant.Type.Vector4 => new Vector4(V(0), V(1), V(2), V(3)),
                Variant.Type.Color => new Color(V(0), V(1), V(2), V(3)),
                _ => throw new InvalidOperationException()
            };
            Material.SetShaderParameter(name, value);
        }
    }
}
