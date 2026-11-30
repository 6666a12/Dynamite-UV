using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

/// <summary>Built-in appearance for a particle without an image asset.</summary>
public enum ParticleLook { SoftDot, Dot, Spark, Ring, Shard }

/// <summary>Particle properties shared by root emitters and particle templates.</summary>
public abstract class ParticleBodyBuilder<TSelf> where TSelf : ParticleBodyBuilder<TSelf>
{
    private readonly SceneParticle _particle;
    private protected ParticleBodyBuilder(SceneParticle particle) => _particle = particle;

    public TSelf Origin(double x, double y) => Add(call => new SceneEmitterItem.Origin(x, y, call), x, y);
    public TSelf AreaPoint() => Add(call => new SceneEmitterItem.PointArea(call));
    public TSelf AreaRect(double width, double height) =>
        Add(call => new SceneEmitterItem.RectArea(width, height, call), width, height);
    public TSelf AreaCircle(double radius) => Add(call => new SceneEmitterItem.CircleArea(radius, call), radius);

    public TSelf Velocity(double angle, double spread, double speedMin, double speedMax) =>
        Add(call => new SceneEmitterItem.Velocity(angle, spread, speedMin, speedMax, call), angle, spread, speedMin, speedMax);

    /// <summary>Sets particle lifetime in media milliseconds, independent of the root clock.</summary>
    public TSelf Lifetime(int minMs, int maxMs) => Add(call => new SceneEmitterItem.Lifetime(minMs, maxMs, call));
    public TSelf Size(double min, double max) => Add(call => new SceneEmitterItem.Size(min, max, call), min, max);

    public TSelf Physics(double gravityX, double gravityY, double windX, double windY, double drag) =>
        Add(call => new SceneEmitterItem.Physics(gravityX, gravityY, windX, windY, drag, call), gravityX, gravityY, windX, windY, drag);

    /// <summary>Adds a key at normalized particle age. Size multiplies the particle's base size.</summary>
    public TSelf Life(double at, double size, Rgb color, double opacity) =>
        Add(call => new SceneEmitterItem.Life(at, size, color, opacity, call), at, size, opacity);

    /// <summary>Sets the initial angle in degrees and spin speed in degrees per second.</summary>
    public TSelf Spin(double angleMin, double angleMax, double speedMin, double speedMax) =>
        Add(call => new SceneEmitterItem.Spin(angleMin, angleMax, speedMin, speedMax, call), angleMin, angleMax, speedMin, speedMax);

    /// <summary>Sets velocity stretch, with a factor in seconds per pixel and a maximum aspect ratio.</summary>
    public TSelf Stretch(double factor, double max) => Add(call => new SceneEmitterItem.Stretch(factor, max, call), factor, max);

    /// <summary>Adds glow independently of the particle appearance.</summary>
    public TSelf Glow(double width, double strength, Rgb? color = null) =>
        Add(call => new SceneEmitterItem.Glow(width, strength, color, call), width, strength);

    /// <summary>Adds an acceleration field. Its optional window is in absolute media milliseconds.</summary>
    public TSelf Field(string id, double x, double y, string ax, string ay, double? radius = null, double? strength = null,
        int? fromMs = null, int? untilMs = null) => Add(call =>
        {
            AssetRegistry.ValidateId(id, call);
            if (string.IsNullOrWhiteSpace(ax) || string.IsNullOrWhiteSpace(ay))
                throw SceneChecks.Error("A particle field requires both acceleration formulas.", call, id: _particle.Id);
            return new SceneEmitterItem.Field(id, x, y, ax, ay, radius, strength, fromMs, untilMs, call);
        }, x, y, radius ?? 0, strength ?? 0);

    /// <summary>Emits a particle template on death. The template may be defined later in the scene.</summary>
    public TSelf OnDeath(string templateId, int count, int? delayMs = null, double? inheritVelocity = null) => Add(call =>
        {
            AssetRegistry.ValidateId(templateId, call);
            return new SceneEmitterItem.OnDeath(templateId, count, delayMs, inheritVelocity, call);
        }, inheritVelocity ?? 0);

    private protected TSelf Add(Func<SourceCall?, SceneEmitterItem> make, params ReadOnlySpan<double> numbers)
    {
        var call = _particle.Begin();
        foreach (var number in numbers)
            if (!double.IsFinite(number))
                throw SceneChecks.Error("Particle parameters must be finite.", call, id: _particle.Id);
        // Shared preflight checks both forms, including required/unique children and numeric ranges.
        _particle.Body.Add(make(call));
        return (TSelf)this;
    }
}

/// <summary>Authors a root particle emitter. Active and Burst use the root clock.</summary>
public sealed class EmitterBuilder<T> : ParticleBodyBuilder<EmitterBuilder<T>>
{
    private readonly SceneEmitter _emitter;
    internal EmitterBuilder(SceneEmitter emitter) : base(emitter.Particle) => _emitter = emitter;

    public EmitterBuilder<T> Active(T from, T until) => Add(call =>
    {
        var start = Position(from, call);
        var end = Position(until, call);
        if (start >= end)
            throw SceneChecks.Error("Emitter active interval requires from < until.", call, id: _emitter.Id);
        return new SceneEmitterItem.Active(start, end, call);
    });

    public EmitterBuilder<T> Rate(double perSecond) => Add(call => new SceneEmitterItem.Rate(perSecond, call), perSecond);

    /// <summary>Emits a fixed count at an absolute position on this root clock.</summary>
    public EmitterBuilder<T> Burst(T at, int count) => Add(call => new SceneEmitterItem.Burst(Position(at, call), count, call));

    private ExactBarTime Position(T at, SourceCall? call) => SceneChecks.Position(_emitter.Clock, at, call, _emitter.Id);
}

/// <summary>Authors a top-level particle template instantiated only by a death branch.</summary>
public sealed class ParticleTemplateBuilder : ParticleBodyBuilder<ParticleTemplateBuilder>
{
    internal ParticleTemplateBuilder(SceneParticle particle) : base(particle) { }
}

internal sealed class SceneEmitter(SceneBuilder scene, Clock clock, string id, int order, SourceCall? call,
    SceneParticle particle) : SceneNodeDraft(scene, clock, id, order, call)
{
    internal SceneParticle Particle => particle;
}

internal sealed class SceneParticle(SceneBuilder scene, string id, SourceCall? call, ImageRef? asset,
    int? seed, BlendMode? blend, ParticleLook? look)
{
    internal string Id => id;
    internal SourceCall? Call => call;
    internal ImageRef? Asset => asset;
    internal int? Seed => seed;
    internal BlendMode? Blend => blend;
    internal ParticleLook? Look => look;
    internal List<SceneEmitterItem> Body { get; } = [];

    internal SourceCall? Begin()
    {
        scene.Assets.State.AssertAuthoring();
        return AuthorErrors.Capture();
    }

    internal static SceneParticle Create(SceneBuilder scene, string id, SourceCall? call, ImageRef? asset,
        int? seed, BlendMode? blend, ParticleLook? look)
    {
        if (asset is not null && look.HasValue)
            throw SceneChecks.Error("A particle cannot specify both an image asset and a built-in look.", call, id: id);
        if (asset is not null) scene.CheckImage(asset, id, call);
        if (seed < 0) throw SceneChecks.Error("Particle seed must be nonnegative.", call, id: id);
        if (blend is { } mode && !Enum.IsDefined(mode)) throw SceneChecks.Error("Unknown particle blend mode.", call, id: id);
        if (look is { } appearance && !Enum.IsDefined(appearance)) throw SceneChecks.Error("Unknown particle look.", call, id: id);
        return new(scene, id, call, asset, seed, blend, look);
    }
}

internal abstract record SceneEmitterItem(SourceCall? Call)
{
    internal sealed record Active(ExactBarTime From, ExactBarTime Until, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Origin(double X, double Y, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record PointArea(SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record RectArea(double Width, double Height, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record CircleArea(double Radius, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Velocity(double Angle, double Spread, double SpeedMin, double SpeedMax, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Lifetime(int MinMs, int MaxMs, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Size(double Min, double Max, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Physics(double GravityX, double GravityY, double WindX, double WindY, double Drag, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Life(double At, double SizeMultiplier, Rgb Color, double Opacity, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Spin(double AngleMin, double AngleMax, double SpeedMin, double SpeedMax, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Stretch(double Factor, double Max, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Glow(double Width, double Strength, Rgb? Color, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Field(string Id, double X, double Y, string Ax, string Ay, double? Radius, double? Strength,
        int? FromMs, int? UntilMs, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record OnDeath(string TemplateId, int Count, int? DelayMs, double? InheritVelocity, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Rate(double PerSecond, SourceCall? Call) : SceneEmitterItem(Call);
    internal sealed record Burst(ExactBarTime At, int Count, SourceCall? Call) : SceneEmitterItem(Call);
}
