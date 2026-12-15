using DynamiteUniverse.Shared.Storyboard;
using Godot;
using Kind = DynamiteUniverse.Shared.Storyboard.StoryboardPartKind;

namespace DynamiteUniverse.Game;

internal sealed class StageActor
{
    private readonly StoryboardPart _part;
    private readonly Node3D? _node;
    private readonly StageUniforms? _uniforms;
    private readonly AnimationPlayer? _player;
    private readonly double _duration;

    private readonly StandardMaterial3D? _pbr;

    internal StageActor(StoryboardPart part, StageUniforms? uniforms, Material? material, StageWorld? world,
        Func<string, byte[]> read)
    {
        _part = part;
        _uniforms = uniforms;
        _pbr = material as StandardMaterial3D;
        if (world == null) return;
        if (part.Kind == Kind.Surface)
        {
            world.Surfaces.Add(part.Id, material!);
            return;
        }
        _node = part.Kind switch
        {
            Kind.Camera => new Camera3D(),
            Kind.Sun => new DirectionalLight3D(),
            Kind.Point => new OmniLight3D(),
            Kind.Spot => new SpotLight3D(),
            Kind.Model or Kind.Node => new Node3D(),
            Kind.Mesh => new MeshInstance3D { Mesh = world.MeshFor(part), MaterialOverride = material },
            Kind.Plane => new MeshInstance3D { Mesh = new QuadMesh
            {
                Size = part.ImageWidth is { } width
                    ? new Vector2(width, width * _pbr!.AlbedoTexture.GetHeight() / _pbr.AlbedoTexture.GetWidth())
                    : Vector2.One
            }, MaterialOverride = material },
            Kind.Box => new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = material },
            _ => throw new InvalidDataException($"Invalid part '{part.Id}'.")
        };
        world.Attach(part, _node);
        if (_node is Camera3D camera)
        {
            camera.Projection = part.Channels.Contains("ortho") ? Camera3D.ProjectionType.Orthogonal : Camera3D.ProjectionType.Perspective;
            camera.Current = true;
        }
        if (part.Model == null) return;
        var scene = world.Instantiate(part.Model, read);
        _node.AddChild(scene);
        int slot = 0;
        foreach (var child in Descendants(scene))
        {
            if (child is Camera3D imported) imported.Current = false;
            if (child is Light3D light) light.Visible = false;
            if (child is MeshInstance3D { Mesh: { } geometry } mesh)
            {
                if (material != null) mesh.MaterialOverride = material;
                for (int i = 0; i < geometry.GetSurfaceCount(); ++i, ++slot)
                    if (part.Slots.TryGetValue(slot, out var name))
                        mesh.SetSurfaceOverrideMaterial(i, world.Surfaces[name]);
            }
            if (child is not AnimationPlayer player) continue;
            player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            if (part.Animation is { } animation && player.HasAnimation(animation))
            {
                _player = player;
                var clip = player.GetAnimation(animation);
                clip.LoopMode = Animation.LoopModeEnum.None;
                _duration = clip.Length;
                player.Play(animation);
            }
        }
        if (slot == 0) throw new InvalidDataException($"No mesh surfaces in '{part.Model}'.");
        foreach (var index in part.Slots.Keys)
            if (index >= slot) throw new InvalidDataException($"GLB slot {index} is outside [0,{slot - 1}] for '{part.Model}'.");
        if (part.Animation != null && _player == null)
            throw new InvalidDataException($"{part.Id}: missing GLB animation '{part.Animation}'.");
    }

    private static IEnumerable<Node> Descendants(Node node)
    {
        yield return node;
        foreach (var child in node.GetChildren())
            foreach (var nested in Descendants(child)) yield return nested;
    }

    internal void Sample(StoryboardStageSample frame, int index)
    {
        var position = Vector3.Zero;
        var rotation = Vector3.Zero;
        var scale = Vector3.One;
        var color = Colors.White;
        var progress = 0f;
        _uniforms?.Sample(frame, index);
        for (var j = 0; j < _part.Channels.Count; j++)
        {
            var name = _part.Channels[j];
            if (name.StartsWith("u.", StringComparison.Ordinal)) continue;
            var value = frame.Value(index, j);
            switch (name)
            {
                case "x": position.X = value; break;
                case "y": position.Y = value; break;
                case "z": position.Z = value; break;
                case "rx": rotation.X = value; break;
                case "ry": rotation.Y = value; break;
                case "rz": rotation.Z = value; break;
                case "sx": scale.X = value; break;
                case "sy": scale.Y = value; break;
                case "sz": scale.Z = value; break;
                case "progress": progress = value; break;
                case "fov": ((Camera3D)_node!).Fov = Mathf.Clamp(value, 1, 179); break;
                case "ortho": ((Camera3D)_node!).Size = Mathf.Max(value, 0.001f); break;
                case "metallic": _pbr!.Metallic = Mathf.Clamp(value, 0, 1); break;
                case "roughness": _pbr!.Roughness = Mathf.Clamp(value, 0, 1); break;
                case "red": color.R = Mathf.Clamp(value,0,1); break;
                case "green": color.G = Mathf.Clamp(value,0,1); break;
                case "blue": color.B = Mathf.Clamp(value,0,1); break;
                case "energy": ((Light3D)_node!).LightEnergy = Mathf.Max(value,0); break;
                case "range" when _node is OmniLight3D omni: omni.OmniRange = Mathf.Max(value,0.001f); break;
                case "range": ((SpotLight3D)_node!).SpotRange = Mathf.Max(value,0.001f); break;
                case "angle": ((SpotLight3D)_node!).SpotAngle = Mathf.Clamp(value,1,179); break;
                default: throw new InvalidOperationException($"Unhandled stage channel {name}.");
            }
        }
        if (_pbr != null) _pbr.AlbedoColor = color;
        if (_node == null) return;
        _node.Transform = new Transform3D(Basis.FromEuler(rotation * (Mathf.Pi / 180f)) * Basis.FromScale(scale), position);
        if (_node is Light3D light) light.LightColor = color;
        _player?.Seek(progress * _duration, update: true, updateOnly: true);
    }
}
