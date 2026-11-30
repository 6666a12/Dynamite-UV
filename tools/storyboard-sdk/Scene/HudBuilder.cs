using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

/// <summary>Sets only opacity and RGB tint on a fixed gameplay HUD target.</summary>
public sealed class HudBuilder<T>
{
    private readonly SceneHud _hud;
    internal HudBuilder(SceneHud hud) => _hud = hud;

    public HudBuilder<T> Opacity(double value) { _hud.SetBase(Props.Opacity, value); return this; }
    public HudBuilder<T> Tint(Rgb color) { _hud.SetBase(Props.Tint, color); return this; }

    public HudBuilder<T> TrackOpacity(Action<TrackBuilder<T, double>> body)
    { _hud.SetTrack(Props.Opacity, body); return this; }

    public HudBuilder<T> TrackTint(Action<TrackBuilder<T, Rgb>> body)
    { _hud.SetTrack(Props.Tint, body); return this; }
}

internal sealed class SceneHud(BuildState state, Clock clock, string targetName, SceneActive active)
{
    internal string TargetName => targetName;
    internal Clock Clock => clock;
    internal SceneActive Active => active;
    internal Dictionary<string, SceneBase> Bases { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, SceneTrack> Tracks { get; } = new(StringComparer.Ordinal);

    internal void SetBase<V>(Property<V> property, V value) where V : notnull
    {
        state.AssertAuthoring();
        var call = AuthorErrors.Capture();
        var spec = property.Spec;
        if (Bases.TryGetValue(spec.Name, out var previous))
            throw SceneChecks.Error($"HUD base property '{spec.Name}' is already set.", call, previous.Call, targetName);
        spec.Validate(value, call, targetName);
        Bases.Add(spec.Name, new(value, call));
    }

    internal void SetTrack<T, V>(Property<V> property, Action<TrackBuilder<T, V>> body)
    {
        state.AssertAuthoring();
        var call = AuthorErrors.Capture();
        var spec = property.Spec;
        if (Tracks.TryGetValue(spec.Name, out var previous))
            throw SceneChecks.Error($"HUD track '{spec.Name}' is already set.", call, previous.Call, targetName);
        AuthorCallbacks.RequireSynchronous(body, "HUD track", call, targetName);
        var track = new SceneTrack(spec, call, false);
        Tracks.Add(spec.Name, track);
        AuthorCallbacks.InvokeBody(body, new(state, clock, targetName, track), "HUD track", call, targetName);
    }

    internal void CheckKeyRange(ExactBarTime at, SourceCall? call)
    {
        if (at < active.From || at > active.Until)
            throw SceneChecks.FinishError("Key is outside its HUD active interval.", call ?? active.Call, active.Call, targetName);
    }
}
