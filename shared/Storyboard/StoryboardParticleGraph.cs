using System.Numerics;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Validates death routes and compiles the reusable DAG without recursion or particle expansion.</summary>
internal sealed class ParticleGraph
{
    internal const int MaxFieldOperationsPerSample = 4_000_000;
    internal const int ForceStepsPerSecond = 120;
    private readonly Dictionary<SceneNode, ParticleType> _roots = [];

    internal ParticleType Root(SceneNode root) => _roots[root];

    internal static ParticleGraph Build(Dictionary<string, SceneNode> templates, IReadOnlyList<SceneNode> roots)
    {
        var graph = new ParticleGraph();
        var resolved = new Dictionary<string, ParticleType>(StringComparer.Ordinal);
        var remaining = new Dictionary<string, int>(StringComparer.Ordinal);
        var dependents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var leaves = new Queue<string>();
        foreach (var (name, source) in templates)
        {
            var routes = source.Emitter!.DeathRoutes;
            remaining.Add(name, routes.Length);
            if (routes.Length == 0) leaves.Enqueue(name);
            foreach (var route in routes)
            {
                if (!templates.ContainsKey(route.TemplateId)) throw Unknown(source, route);
                if (!dependents.TryGetValue(route.TemplateId, out var parents)) dependents.Add(route.TemplateId, parents = []);
                parents.Add(name);
            }
        }
        while (leaves.TryDequeue(out var id))
        {
            resolved.Add(id, BuildType(templates[id]));
            if (!dependents.TryGetValue(id, out var parents)) continue;
            foreach (var parent in parents)
                if (--remaining[parent] == 0) leaves.Enqueue(parent);
        }
        if (resolved.Count != templates.Count)
        {
            var id = remaining.First(pair => pair.Value > 0).Key;
            var source = templates[id];
            var route = source.Emitter!.DeathRoutes.First(route => !resolved.ContainsKey(route.TemplateId));
            throw new StoryboardError("UVSB090", route.Point, id, $"Particle death route to '{route.TemplateId}' depends on a cycle.");
        }
        foreach (var root in roots)
            if (root.Emitter is not null) graph._roots.Add(root, BuildType(root));
        return graph;

        ParticleType BuildType(SceneNode source)
        {
            var spec = source.Emitter!;
            var links = new ParticleBranch[spec.DeathRoutes.Length];
            var life = spec.LifeMaxMs / 1000d;
            long horizonMs = spec.LifeMaxMs;
            int count = 1;
            var ops = (long)Math.Ceiling(life * ForceStepsPerSecond) * spec.Fields.Sum(f => 2 + f.Ax.Cost + f.Ay.Cost) * 2;
            for (var i = 0; i < links.Length; i++)
            {
                var route = spec.DeathRoutes[i];
                if (!resolved.TryGetValue(route.TemplateId, out var child)) throw Unknown(source, route);
                horizonMs = Math.Max(horizonMs, (long)spec.LifeMaxMs + route.DelayMs + child.HorizonMs);
                var nextCount = count + (long)route.Count * child.SubtreeCount;
                if (nextCount > StoryboardLimits.MaxParticleCandidates)
                    throw new StoryboardError("UVSB002", route.Point, source.Id,
                        $"Particle death branch '{route.TemplateId}' expands beyond the {StoryboardLimits.MaxParticleCandidates} particle work limit per ancestor.");
                count = (int)nextCount;
                ops += route.Count * child.SubtreeFieldOperations;
                links[i] = new(child, route.Count, route.DelayMs, route.InheritVelocity);
            }
            if (ops > MaxFieldOperationsPerSample)
                throw new StoryboardError("UVSB002", source.Point, source.Id,
                    "Particle fields and descendants exceed the integration work budget per ancestor.");
            return new(source.Id, source.ImageId, spec, links, horizonMs, count, ops);
        }
    }

    private static StoryboardError Unknown(SceneNode source, ParticleDeathRoute route) =>
        new("UVSB090", route.Point, source.Id, $"Unknown particle template '{route.TemplateId}'.");
}

internal sealed class ParticleType(string id, string? imageId, EmitterSpec spec, ParticleBranch[] branches,
    long horizonMs, int subtreeCount, long subtreeFieldOperations)
{
    internal string? ImageId { get; } = imageId;
    internal EmitterSpec Spec { get; } = spec;
    internal ParticleBranch[] Branches { get; } = branches;
    internal long HorizonMs { get; } = horizonMs;
    internal int SubtreeCount { get; } = subtreeCount;
    internal long SubtreeFieldOperations { get; } = subtreeFieldOperations;
    internal Vector2 Acceleration { get; } = spec.Gravity + spec.Wind;
    internal ulong Seed { get; } = HashId(id) ^ ((ulong)(uint)spec.Seed << 32);

    private static ulong HashId(string id)
    {
        // Preserve the original random stream for root particles in authored v1 scenes.
        uint hash = 2166136261u;
        unchecked { foreach (var c in id) hash = (hash ^ c) * 16777619u; }
        return (ulong)hash << 32;
    }
}

internal readonly record struct ParticleBranch(ParticleType Child, int Count, int DelayMs, double InheritVelocity);
