using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Continuous births are addressed by ordinal; descendants are sought from bounded ancestral windows.</summary>
internal sealed class SamplerEmitter(ParticleType root, ParticleOrigin origin, long continuousCount, CompiledBurst[] bursts,
    Dictionary<string, StoryboardImage> images, ParticleImageUse[] imageUses)
{
    internal ParticleOrigin Origin { get; } = origin;
    internal long ContinuousCount { get; } = continuousCount;
    internal CompiledBurst[] Bursts { get; } = bursts;
    internal ParticleImageUse[] ImageUses { get; } = imageUses;
    private readonly double _firstBirth = continuousCount != 0 ? origin.Seconds : bursts[0].Origin.Seconds;
    private readonly double _lastDeath = Math.Max(continuousCount != 0 ? origin.RateBirth(continuousCount - 1, root.Spec.Rate).After(root.HorizonMs) : double.NegativeInfinity,
        bursts.Length != 0 ? bursts[^1].Origin.After(root.HorizonMs) : double.NegativeInfinity);
    internal double PlaybackEndSeconds => _lastDeath;
    private readonly List<Pending>? _stack = root.Branches.Length != 0 ? [] : null;
    internal ParticleOrigin BirthAt(long ordinal) => Origin.RateBirth(ordinal, root.Spec.Rate);

    internal static SamplerEmitter Compile(SceneNode node, ParticleType type, Func<ExactBarTime, SourcePoint, SamplerMoment> momentAt,
        List<ParticleBudgetEdge> edges, Func<string, StoryboardImage>? bindImage = null)
    {
        var spec = node.Emitter!;
        var active = node.Active!.Value;
        ParticleOrigin At(ExactBarTime time, SourcePoint point) => new(momentAt(time, point));
        var origin = At(active.From, node.Point);
        var from = origin.Seconds;
        var until = momentAt(active.Until, node.Point).Seconds;
        if (!(from < until) || !double.IsFinite(from) || !double.IsFinite(until))
            throw new StoryboardError("UVSB052", node.Point, node.Id, "Emitter active edges cannot be distinguished in media seconds.");
        var horizonSeconds = type.HorizonMs / 1000d;
        var magnitude = Math.Max(Math.Abs(from), Math.Abs(until)) + horizonSeconds;
        if (Math.BitIncrement(magnitude) - magnitude >= 1d / 131_072)
            throw new StoryboardError("UVSB052", node.Point, node.Id, "Emitter timing is too far from the media origin to resolve particle births.");

        var bursts = new CompiledBurst[spec.Bursts.Length];
        long count = 0;
        if (spec.Rate > 0)
        {
            var raw = (until - from) * spec.Rate;
            count = LowerBound((long)Math.Ceiling(raw) + 2, i => origin.RateBirth(i, spec.Rate).Seconds >= until);
            if (count > 0)
            {
                // Slack accounts for rounding of independently evaluated birth/death edges.
                var bound = (long)Math.Min(count, Math.Ceiling(horizonSeconds * spec.Rate) + 1);
                AddBudget(from, origin.RateBirth(count - 1, spec.Rate).After(type.HorizonMs), bound);
            }
        }
        for (var i = 0; i < bursts.Length; i++)
        {
            var burst = spec.Bursts[i];
            var at = At(burst.At, burst.Point);
            if (at.Seconds < from || at.Seconds >= until || (i > 0 && at.Seconds <= bursts[i - 1].Origin.Seconds))
                throw new StoryboardError("UVSB052", burst.Point, node.Id, "Emitter burst edges cannot be distinguished in media seconds.");
            bursts[i] = new(at, burst.Count);
            AddBudget(at.Seconds, at.After(type.HorizonMs), burst.Count);
        }
        var images = new Dictionary<string, StoryboardImage>(StringComparer.Ordinal);
        var usage = new Dictionary<StoryboardImage, (long First, long Last)>();
        if (bindImage is not null)
        {
            var pending = new Stack<(ParticleType Type, long Earliest, long Latest)>();
            pending.Push((type, 0, 0));
            while (pending.TryPop(out var path))
            {
                var item = path.Type;
                var end = path.Latest + item.Spec.LifeMaxMs;
                if (item.ImageId is { } image)
                {
                    if (!images.TryGetValue(image, out var resolved)) images.Add(image, resolved = bindImage(image));
                    usage[resolved] = usage.TryGetValue(resolved, out var old)
                        ? (Math.Min(old.First, path.Earliest), Math.Max(old.Last, end)) : (path.Earliest, end);
                }
                foreach (var branch in item.Branches)
                    pending.Push((branch.Child, path.Earliest + item.Spec.LifeMinMs + branch.DelayMs, end + branch.DelayMs));
            }
        }
        return new(type, origin, count, bursts, images,
            usage.Select(pair => new ParticleImageUse(pair.Key, pair.Value.First, pair.Value.Last)).ToArray());

        void AddBudget(double start, double end, long work)
        {
            if (end <= 0) return;
            var candidates = work * type.SubtreeCount;
            var integration = work * type.SubtreeFieldOperations;
            if (candidates > StoryboardLimits.MaxParticleCandidates || integration > ParticleGraph.MaxFieldOperationsPerSample)
                throw new StoryboardError("UVSB002", node.Point, node.Id,
                    candidates > StoryboardLimits.MaxParticleCandidates
                        ? $"Emitter ancestry exceeds the {StoryboardLimits.MaxParticleCandidates} particle candidate budget."
                        : "Emitter ancestry exceeds the custom field integration budget.");
            edges.Add(new(Math.Max(0, start), candidates, integration, node));
            edges.Add(new(end, -candidates, -integration, node));
        }
    }

    internal void Sample(SamplerNode node, double seconds, List<StoryboardDrawItem> destination)
    {
        if (seconds < _firstBirth || seconds >= _lastDeath) return;
        var first = FirstAfter(ContinuousCount, seconds, continuous: true, deathEdge: true);
        var end = FirstAfter(ContinuousCount, seconds, continuous: true, deathEdge: false);
        for (var i = first; i < end; i++) SampleBirth(node.Id, BirthAt(i), seconds, (ulong)i, destination);

        var firstBurst = (int)FirstAfter(Bursts.Length, seconds, continuous: false, deathEdge: true);
        for (var b = firstBurst; b < Bursts.Length && Bursts[b].Origin.Seconds <= seconds; b++)
        {
            var burst = Bursts[b];
            for (var i = 0; i < burst.Count; i++)
                SampleBirth(node.Id, burst.Origin, seconds, (1UL << 63) | ((ulong)(uint)b << 32) | (uint)i, destination);
        }
    }

    private void SampleBirth(string id, ParticleOrigin birth, double seconds, ulong ordinal, List<StoryboardDrawItem> destination)
    {
        var item = new Pending(root, birth, 0, root.Seed ^ ordinal, default);
        if (_stack is null) SampleParticle(item, id, seconds, destination);
        else
        {
            _stack.Add(item);
            while (_stack.Count != 0)
            {
                var current = _stack[^1];
                _stack.RemoveAt(_stack.Count - 1);
                SampleParticle(current, id, seconds, destination);
            }
        }
    }

    private void SampleParticle(Pending particle, string id, double seconds, List<StoryboardDrawItem> destination)
    {
        var (type, origin, bornMs, key, ancestor) = particle;
        var birth = origin.After(bornMs);
        var spec = type.Spec;
        var lifeMs = Mix(spec.LifeMinMs, spec.LifeMaxMs, Unit(key, 0));
        var lifeSeconds = lifeMs / 1000;
        var deathMs = bornMs + lifeMs;
        var death = origin.After(deathMs);
        if (seconds < death)
        {
            var age = seconds - birth;
            var life = LifeAt(spec.LifeKeys, (float)(age / lifeSeconds));
            var size = (float)Mix(spec.SizeMin, spec.SizeMax, Unit(key, 1)) * life.Size;
            if (size <= 0 || life.Opacity <= 0) return;
            var state = StoryboardParticleMotion.At(type, Initial(spec, key, ancestor), birth, age);
            var angle = Mix(spec.Spin.AngleMin, spec.Spin.AngleMax, Unit(key, 6)) +
                age * Mix(spec.Spin.SpeedMin, spec.Spin.SpeedMax, Unit(key, 7));
            var transform = Matrix3x2.CreateRotation((float)(Math.IEEERemainder(angle, 360) * (Math.PI / 180)));
            if (spec.Stretch is { Factor: > 0, Max: > 1 })
            {
                var speed = Math.Sqrt(state.Vx * state.Vx + state.Vy * state.Vy);
                if (speed > 0)
                {
                    var heading = (float)Math.Atan2(state.Vy, state.Vx);
                    var ratio = (float)Math.Min(spec.Stretch.Max, 1 + speed * spec.Stretch.Factor);
                    transform *= Matrix3x2.CreateRotation(-heading) * Matrix3x2.CreateScale(ratio, 1) * Matrix3x2.CreateRotation(heading);
                }
            }
            var center = new Vector2((float)state.X, (float)state.Y);
            transform.Translation = center - Vector2.TransformNormal(new(size * .5f), transform);
            var image = type.ImageId is { } imageId ? (StoryboardImage?)images[imageId] : null;
            var kind = image is null ? StoryboardDrawKind.SoftParticle : StoryboardDrawKind.Sprite;
            destination.Add(new(id, kind, size, size, transform, image, null, life.Opacity,
                life.Color, spec.Blend, StoryboardSampling.Linear, 0, 0)
            {
                ParticleShape = image is null ? spec.Look ?? StoryboardParticleShape.SoftDot : null,
                ParticleGlow = spec.Glow
            });
            return;
        }

        ParticleState? end = null;
        for (var edge = type.Branches.Length - 1; edge >= 0; edge--)
        {
            var branch = type.Branches[edge];
            var childMs = deathMs + branch.DelayMs;
            if (seconds < origin.After(childMs) || seconds >= origin.After(childMs + branch.Child.HorizonMs)) continue;
            end ??= StoryboardParticleMotion.At(type, Initial(spec, key, ancestor), birth, lifeSeconds);
            var state = end.Value with { Vx = end.Value.Vx * branch.InheritVelocity, Vy = end.Value.Vy * branch.InheritVelocity };
            var prefix = Hash(key ^ ((ulong)(uint)(edge + 1) << 32) ^ branch.Child.Seed);
            for (var i = branch.Count - 1; i >= 0; i--)
                _stack!.Add(new(branch.Child, origin, childMs, Hash(prefix ^ (uint)i), state));
        }
    }

    private static ParticleState Initial(EmitterSpec spec, ulong key, ParticleState parent)
    {
        var u = Unit(key, 2);
        var v = Unit(key, 3);
        var (x, y) = spec.Area switch
        {
            EmitterArea.Rect => ((u - .5) * spec.AreaSize.X, (v - .5) * spec.AreaSize.Y),
            EmitterArea.Circle => Circle(spec.Radius, u, v),
            _ => (0d, 0d)
        };
        var direction = Math.IEEERemainder(spec.Angle + (2 * Unit(key, 4) - 1) * spec.Spread, 360) * Math.PI / 180;
        var (sin, cos) = Math.SinCos(direction);
        var speed = Mix(spec.SpeedMin, spec.SpeedMax, Unit(key, 5));
        return new(x + spec.Origin.X + parent.X, y + spec.Origin.Y + parent.Y,
            speed * cos + parent.Vx, speed * sin + parent.Vy);
    }

    private static (double X, double Y) Circle(double radius, double u, double v)
    {
        var (sin, cos) = Math.SinCos(v * Math.Tau);
        var r = Math.Sqrt(u) * radius;
        return (r * cos, r * sin);
    }

    private static EmitterLifeKey LifeAt(EmitterLifeKey[] keys, float at)
    {
        if (keys.Length == 0) return new(0, 1, Vector3.One, 1, default);
        if (at <= keys[0].At) return keys[0];
        var lo = 1;
        var hi = keys.Length;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (keys[mid].At < at) lo = mid + 1;
            else hi = mid;
        }
        if (lo == keys.Length) return keys[^1];
        var a = keys[lo - 1];
        var b = keys[lo];
        var t = (at - a.At) / (b.At - a.At);
        return new(at, (float)Mix(a.Size, b.Size, t), Vector3.Lerp(a.Color, b.Color, t),
            (float)Mix(a.Opacity, b.Opacity, t), default);
    }

    private long FirstAfter(long count, double seconds, bool continuous, bool deathEdge)
    {
        var lo = 0L;
        var hi = count;
        var offset = deathEdge ? root.HorizonMs : 0;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            var birth = continuous ? BirthAt(mid) : Bursts[(int)mid].Origin;
            if (birth.After(offset) > seconds) hi = mid;
            else lo = mid + 1;
        }
        return lo;
    }

    private static long LowerBound(long max, Func<long, bool> predicate)
    {
        var lo = 0L;
        var hi = max;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (predicate(mid)) hi = mid;
            else lo = mid + 1;
        }
        return lo;
    }

    private static double Mix(double min, double max, double u) => min + (max - min) * u;
    private static double Unit(ulong key, uint channel) =>
        (Hash(unchecked(key ^ (0x9e3779b97f4a7c15UL * (channel + 1)))) >> 11) * (1d / (1UL << 53));
    private static ulong Hash(ulong x)
    {
        unchecked
        {
            x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9UL;
            x = (x ^ (x >> 27)) * 0x94d049bb133111ebUL;
            return x ^ (x >> 31);
        }
    }
    private readonly record struct Pending(ParticleType Type, ParticleOrigin Origin, double BornMs, ulong Key, ParticleState Ancestor);
}

// One coordinate origin per root birth. Accumulate authored lifetimes and delays in milliseconds,
// not as repeatedly rounded absolute seconds. Sampling, residency and the outro use the same edges.
internal readonly record struct ParticleOrigin(SamplerMoment Anchor, double RateOffsetMs = 0)
{
    internal double Seconds => After(0);

    internal double After(double descendantMs)
    {
        var ms = RateOffsetMs + descendantMs;
        if (Anchor.Milliseconds >= 0) return (Anchor.Milliseconds + ms) / 1000d;
        // For fixed grid offsets, use the exact Bar anchor (with the same midpoint fallback as
        // sequence frames). Very large trial ordinals in a sparse-rate search need only compare late.
        if (ms < 1L << 53 && ms == Math.Truncate(ms)) return Anchor.AfterMilliseconds((long)ms);
        return Anchor.Seconds + ms / 1000d;
    }

    internal ParticleOrigin RateBirth(long ordinal, double rate) => ordinal == 0 ? this : new(Anchor, ordinal * 1000d / rate);
}

internal readonly record struct ParticleImageUse(StoryboardImage Image, long FirstMs, long LastMs);
internal readonly record struct CompiledBurst(ParticleOrigin Origin, int Count);
internal readonly record struct ParticleBudgetEdge(double At, long Delta, long Integration, SceneNode Source);
