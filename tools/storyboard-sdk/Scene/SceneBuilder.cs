using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public sealed class SceneBuilder
{
    private readonly Dictionary<string, RegionRef> _regions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SceneFragment> _fragments = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SceneParticle> _particleTemplates = new(StringComparer.Ordinal);
    private readonly List<SceneNodeDraft> _roots = [];
    private readonly List<SceneVideo> _videos = [];
    private readonly List<SceneHud> _hud = [];
    private readonly Dictionary<string, SourceCall?> _objectIds = SceneParent.NewIds();
    private (Backdrop Value, SourceCall? Call)? _backdrop;

    internal SceneBuilder(AssetRegistry assets)
    {
        Assets = assets;
        Media = new(new(this, Clock.Media, _roots, _objectIds));
        Bars = new(new(this, Clock.Bar, _roots, _objectIds));
    }

    public RootScope<MediaMs, MsDuration> Media { get; }
    public RootScope<BarTime, BarDuration> Bars { get; }
    internal AssetRegistry Assets { get; }

    public void Backdrop(Backdrop value)
    {
        Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        if (_backdrop is { } previous)
            throw SceneChecks.Error("Backdrop is already set.", call, previous.Call);
        _backdrop = (value, call);
    }

    public void Video(string id, VideoRef video, MediaMs at, MediaMs until, MediaMs sourceIn = default)
    {
        Assets.State.AssertAuthoring();
        var call = SceneChecks.NewObjectId(_objectIds, id);
        if (!Assets.Owns(video))
            throw SceneChecks.Error("A video cue must use a video registered in this build.", call, id: id);
        if (_videos.Count >= StoryboardVideoLimits.MaxClipCount)
            throw SceneChecks.Error($"An author build may declare at most {StoryboardVideoLimits.MaxClipCount} video clips.", call, id: id);
        if (until.Value <= at.Value)
            throw SceneChecks.Error("Video interval requires at < until.", call, id: id);
        if (!video.Snapshot.Info.ContainsEndMilliseconds((long)sourceIn.Value + until.Value - at.Value))
            throw SceneChecks.Error($"Video interval extends past source '{video.Snapshot.File.RelativePath}'.", call, video.Call, id);
        _objectIds.Add(id, call);
        _videos.Add(new(new(id, video.Id, at.Value, until.Value, sourceIn.Value), video, call));
    }

    /// <summary>Authors a top-level HUD window in media milliseconds.</summary>
    public HudBuilder<MediaMs> Hud(StoryboardHudTarget target, MediaMs from, MediaMs until) => Hud(Clock.Media, target, from, until);

    /// <summary>Authors a top-level HUD window in exact chart bars.</summary>
    public HudBuilder<BarTime> Hud(StoryboardHudTarget target, BarTime from, BarTime until) => Hud(Clock.Bar, target, from, until);

    private HudBuilder<T> Hud<T>(Clock clock, StoryboardHudTarget target, T from, T until)
    {
        Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        if (!Enum.IsDefined(target)) throw SceneChecks.Error("Unknown HUD target.", call);
        var name = StoryboardHudTargetCodec.ToCanonicalName(target);
        var start = SceneChecks.Position(clock, from, call, name);
        var end = SceneChecks.Position(clock, until, call, name);
        if (start >= end) throw SceneChecks.Error("HUD active interval requires from < until.", call, id: name);
        var hud = new SceneHud(Assets.State, clock, name, new(start, end, call));
        _hud.Add(hud);
        return new(hud);
    }

    public RegionRef Region(string id, AssetRef image, int x, int y, int width, int height)
    {
        Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        AssetRegistry.ValidateId(id, call);
        if (image is null || !Assets.Owns(image))
            throw SceneChecks.Error("A region must crop a whole image registered in this build.", call, id: id);
        if (x < 0 || y < 0 || width <= 0 || height <= 0 ||
            (long)x + width > image.Info.Width || (long)y + height > image.Info.Height)
            throw SceneChecks.Error("Region rectangle must be positive and fit inside the source image.", call, image.Call, id);
        Assets.ReserveRegionId(id, call);
        var region = new RegionRef(id, image, x, y, width, height, call);
        _regions.Add(id, region);
        return region;
    }

    /// <summary>Builds a sequence from explicitly ordered cells in a rectangular PNG grid.</summary>
    public Sequence GridSequence(string idPrefix, AssetRef image, GridSheet grid, ReadOnlySpan<int> indices,
        SequenceMs frameDuration, SequencePlayback playback, SequenceMs phase = default) =>
        GridSequenceBuilder.Create(this, idPrefix, image, grid, indices, frameDuration, playback, phase);

    internal ImageInfo CheckImage(ImageRef image, string objectId, SourceCall? call, BuildPhase phase = BuildPhase.Generate)
    {
        return image switch
        {
            AssetRef asset when Assets.Owns(asset) => asset.Info,
            RegionRef region when _regions.TryGetValue(region.Id, out var owned) && ReferenceEquals(owned, region)
                && Assets.Owns(region.Image) => new(region.Width, region.Height),
            _ => throw AuthorErrors.Create(phase, "Image must be a whole image or region from this build.", call,
                objectId: objectId)
        };
    }

    internal void CheckSequence(Sequence sequence, string id, SourceCall? call)
    {
        ImageInfo? expected = null;
        foreach (var frame in sequence.Frames)
        {
            Assets.State.Cancellation.ThrowIfCancellationRequested();
            var size = CheckImage(frame.Image, id, call);
            if (expected is { } prior && (prior.Width != size.Width || prior.Height != size.Height))
                throw SceneChecks.Error("All sequence frames must have the same image dimensions after cropping.", call, id: id);
            expected = size;
        }
    }

    internal FragmentRef<T> Fragment<T, D>(Clock clock, string id, D duration, Action<BodyScope<T, D>> body)
    {
        Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        AssetRegistry.ValidateId(id, call);
        if (_fragments.TryGetValue(id, out var previous))
            throw SceneChecks.Error($"Fragment ID '{id}' is already defined.", call, previous.Call, id);
        AuthorCallbacks.RequireSynchronous(body, "Fragment", call, id);
        var length = SceneChecks.Duration(clock, duration, call, id);
        var fragment = new SceneFragment(id, clock, length, call);
        _fragments.Add(id, fragment);
        AuthorCallbacks.InvokeBody(body, new(new(this, clock, fragment.Children, SceneParent.NewIds(), length)), "Fragment", call, id);
        return new(this, fragment);
    }

    /// <summary>Defines a top-level particle template; omit both image and look to use the built-in soft dot.</summary>
    public ParticleTemplateBuilder ParticleTemplate(string id, ImageRef? asset = null, int? seed = null,
        BlendMode? blend = null, ParticleLook? look = null)
    {
        Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        AssetRegistry.ValidateId(id, call);
        if (_particleTemplates.TryGetValue(id, out var previous))
            throw SceneChecks.Error($"Particle template ID '{id}' is already defined.", call, previous.Call, id);
        var particle = SceneParticle.Create(this, id, call, asset, seed, blend, look);
        _particleTemplates.Add(id, particle);
        return new(particle);
    }

    internal BuildSource Serialize()
    {
        Assets.State.AssertThread();
        return SceneSerializer.Serialize(this, _backdrop, _fragments.Values, _particleTemplates.Values, _roots, _videos, _hud);
    }
}

public sealed class RegionRef : ImageRef
{
    internal RegionRef(string id, AssetRef image, int x, int y, int width, int height, SourceCall? call) : base(id)
    {
        Image = image;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        Call = call;
    }

    internal AssetRef Image { get; }
    internal int X { get; }
    internal int Y { get; }
    internal int Width { get; }
    internal int Height { get; }
    internal SourceCall? Call { get; }
}

public sealed class FragmentRef<T>
{
    internal FragmentRef(SceneBuilder owner, SceneFragment fragment)
    {
        Owner = owner;
        Fragment = fragment;
    }

    public string Id => Fragment.Id;
    internal SceneBuilder Owner { get; }
    internal SceneFragment Fragment { get; }
}

public sealed class RootScope<T, D>
{
    private readonly SceneParent _parent;
    internal SceneParent Parent => _parent;
    internal RootScope(SceneParent parent) => _parent = parent;

    /// <summary>Creates a top-level emitter. Omit both image and look to use the built-in soft dot.</summary>
    public EmitterBuilder<T> Emitter(string id, ImageRef? asset = null, int order = 0, int? seed = null,
        BlendMode? blend = null, ParticleLook? look = null) => _parent.Emitter<T>(id, asset, order, seed, blend, look);

    public SpriteBuilder<T> Sprite(string id, ImageRef image, int order = 0) => _parent.Sprite<T>(id, image, order);
    public SpriteBuilder<T> AnimatedSprite(string id, Sequence sequence, int order = 0) => _parent.AnimatedSprite<T>(id, sequence, order);
    public ShapeBuilder<T> Rect(string id, double width, double height, int order = 0) => _parent.Shape<T>(id, width, height, order, NodeKind.Rect);
    public ShapeBuilder<T> Ellipse(string id, double width, double height, int order = 0) => _parent.Shape<T>(id, width, height, order, NodeKind.Ellipse);
    public GroupBuilder<T, D> Group(string id, int order = 0) => _parent.Group<T, D>(id, order);
    public PlacementBuilder<D> Clip(string id, T at, D duration, Action<BodyScope<T, D>> body, int order = 0) =>
        _parent.Clip(id, at, duration, body, order);
    public FragmentRef<T> Fragment(string id, D duration, Action<BodyScope<T, D>> body) =>
        _parent.Scene.Fragment(_parent.Clock, id, duration, body);
    public PlacementBuilder<D> Place(string id, FragmentRef<T> fragment, T at, int order = 0) =>
        _parent.Place<T, D>(id, fragment, at, order);

    public void PlaceAnchors(string idPrefix, IEnumerable<AnchoredPlacement<T>> placements) =>
        _parent.PlaceAnchors<T, D, AnchoredPlacement<T>>(idPrefix, placements, static item => item);
    public void PlaceAnchors(string idPrefix, FragmentRef<T> fragment, IEnumerable<PlacementAnchor<T>> anchors, int order = 0) =>
        _parent.PlaceAnchors<T, D, PlacementAnchor<T>>(idPrefix, anchors, anchor => new(anchor, fragment, order));
}

public sealed class BodyScope<T, D>
{
    private readonly SceneParent _parent;
    internal SceneParent Parent => _parent;
    internal BodyScope(SceneParent parent) => _parent = parent;

    public SpriteBuilder<T> Sprite(string id, ImageRef image, int order = 0) => _parent.Sprite<T>(id, image, order);
    public SpriteBuilder<T> AnimatedSprite(string id, Sequence sequence, int order = 0) => _parent.AnimatedSprite<T>(id, sequence, order);
    public ShapeBuilder<T> Rect(string id, double width, double height, int order = 0) => _parent.Shape<T>(id, width, height, order, NodeKind.Rect);
    public ShapeBuilder<T> Ellipse(string id, double width, double height, int order = 0) => _parent.Shape<T>(id, width, height, order, NodeKind.Ellipse);
    public GroupBuilder<T, D> Group(string id, int order = 0) => _parent.Group<T, D>(id, order);
}

public sealed class PlacementBuilder<D>
{
    private readonly ScenePlacement _placement;
    internal PlacementBuilder(ScenePlacement placement) => _placement = placement;

    public PlacementBuilder<D> Repeat(int count, D period)
    {
        var call = _placement.Begin();
        if (_placement.Repeat is { } previous)
            throw SceneChecks.Error("Repeat is already set.", call, previous.Call, _placement.Id);
        if (count < 1)
            throw SceneChecks.Error("Repeat count must be positive.", call, id: _placement.Id);
        var length = SceneChecks.Duration(_placement.Clock, period, call, _placement.Id);
        if (length < _placement.Duration)
            throw SceneChecks.Error("Repeat period must be at least the placement duration.", call, _placement.Call, _placement.Id);
        SceneChecks.PlacementEnd(_placement.Clock, _placement.At, _placement.Duration, count, length, call, _placement.Id);
        _placement.Repeat = new(count, length, call);
        return this;
    }
}

/// <summary>The parent owns a child list; all parents in one ID domain share the same declaration index.</summary>
internal sealed class SceneParent(SceneBuilder scene, Clock clock, List<SceneNodeDraft> children,
    Dictionary<string, SourceCall?> ids, ExactBarTime? bodyLength = null)
{
    internal SceneBuilder Scene => scene;
    internal Clock Clock => clock;
    internal static Dictionary<string, SourceCall?> NewIds() => new(StringComparer.Ordinal);

    internal EmitterBuilder<T> Emitter<T>(string id, ImageRef? asset, int order, int? seed, BlendMode? blend, ParticleLook? look)
    {
        var call = Begin(id);
        var particle = SceneParticle.Create(scene, id, call, asset, seed, blend, look);
        return new(Add(new SceneEmitter(scene, clock, id, order, call, particle)));
    }

    internal SpriteBuilder<T> Sprite<T>(string id, ImageRef image, int order)
    {
        var call = Begin(id);
        scene.CheckImage(image, id, call);
        return new(Add(new SceneObject(scene, clock, id, order, call, NodeKind.Sprite, bodyLength) { Image = image }));
    }

    internal SpriteBuilder<T> AnimatedSprite<T>(string id, Sequence sequence, int order)
    {
        var call = Begin(id);
        if (sequence is null) throw SceneChecks.Error("AnimatedSprite requires a sequence.", call, id: id);
        scene.CheckSequence(sequence, id, call);
        return new(Add(new SceneObject(scene, clock, id, order, call, NodeKind.Sprite, bodyLength) { Sequence = sequence }));
    }

    internal ShapeBuilder<T> Shape<T>(string id, double width, double height, int order, NodeKind kind)
    {
        var call = Begin(id);
        SceneChecks.PositiveMeasure(width, "Width", call, id);
        SceneChecks.PositiveMeasure(height, "Height", call, id);
        return new(Add(new SceneObject(scene, clock, id, order, call, kind, bodyLength) { Size = new(width, height) }));
    }

    internal GroupBuilder<T, D> Group<T, D>(string id, int order)
    {
        var call = Begin(id);
        var node = Add(new SceneObject(scene, clock, id, order, call, NodeKind.Group, bodyLength));
        return new(node, new(scene, clock, node.Children, ids, bodyLength));
    }

    internal PlacementBuilder<D> Clip<T, D>(string id, T at, D duration, Action<BodyScope<T, D>> body, int order)
    {
        var call = Begin(id);
        CheckPlacementAllowed(call, id);
        AuthorCallbacks.RequireSynchronous(body, "Clip", call, id);
        var start = SceneChecks.Position(clock, at, call, id);
        var length = SceneChecks.Duration(clock, duration, call, id);
        SceneChecks.PlacementEnd(clock, start, length, 1, length, call, id);
        var clip = Add(new ScenePlacement(scene, clock, id, order, call, start, length));
        AuthorCallbacks.InvokeBody(body, new(new(scene, clock, clip.Children, ids, length)), "Clip", call, id);
        return new(clip);
    }

    internal PlacementBuilder<D> Place<T, D>(string id, FragmentRef<T> reference, T at, int order)
    {
        var call = Begin(id);
        CheckPlacementAllowed(call, id);
        if (reference is null || !ReferenceEquals(reference.Owner, scene) || reference.Fragment.Clock != clock)
            throw SceneChecks.Error("Place requires a fragment from this build and with the same clock.", call, id: id);
        var start = SceneChecks.Position(clock, at, call, id);
        var fragment = reference.Fragment;
        SceneChecks.PlacementEnd(clock, start, fragment.Duration, 1, fragment.Duration, call, id);
        return new(Add(new ScenePlacement(scene, clock, id, order, call, start, fragment.Duration) { Fragment = fragment }));
    }

    internal void PlaceAnchors<T, D, A>(string idPrefix, IEnumerable<A> items, Func<A, AnchoredPlacement<T>> project)
    {
        scene.Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        if (string.IsNullOrEmpty(idPrefix)) throw SceneChecks.Error("PlaceAnchors requires a nonempty ID prefix.", call);
        CheckPlacementAllowed(call, idPrefix);
        if (items is null) throw SceneChecks.Error("PlaceAnchors requires an anchor sequence.", call, id: idPrefix);
        AuthorCallbacks.InvokeBody(source =>
        {
            var count = 0;
            foreach (var item in source)
            {
                scene.Assets.State.AssertAuthoring();
                if (++count > StoryboardLimits.MaxRepeatCount)
                    throw SceneChecks.Error($"Total clip repetition limit exceeded: one batch allows at most {StoryboardLimits.MaxRepeatCount} placements.", call, id: idPrefix);
                var (anchor, fragment, order) = project(item);
                if (string.IsNullOrEmpty(anchor.Key))
                    throw SceneChecks.Error("A placement anchor needs a nonempty key.", call, id: idPrefix);
                Place<T, D>($"{idPrefix}:{anchor.Key}", fragment, anchor.Time, order);
            }
        }, items, "PlaceAnchors", call, idPrefix);
    }

    private void CheckPlacementAllowed(SourceCall? call, string id)
    {
        if (bodyLength.HasValue)
            throw SceneChecks.Error("Clips and placements are not allowed inside a clip or fragment body.", call, id: id);
    }

    private SourceCall? Begin(string id)
    {
        scene.Assets.State.AssertAuthoring();
        return SceneChecks.NewObjectId(ids, id);
    }

    private N Add<N>(N node) where N : SceneNodeDraft
    {
        ids.Add(node.Id, node.Call);
        children.Add(node);
        return node;
    }
}

internal abstract class SceneNodeDraft(SceneBuilder scene, Clock clock, string id, int order, SourceCall? call)
{
    internal List<SceneNodeDraft> Children { get; } = [];
    internal SceneBuilder Scene => scene;
    internal string Id => id;
    internal int Order => order;
    internal Clock Clock => clock;
    internal SourceCall? Call => call;

    internal SourceCall? Begin()
    {
        scene.Assets.State.AssertAuthoring();
        return AuthorErrors.Capture();
    }
}

internal sealed class SceneFragment(string id, Clock clock, ExactBarTime duration, SourceCall? call)
{
    internal string Id => id;
    internal Clock Clock => clock;
    internal ExactBarTime Duration => duration;
    internal SourceCall? Call => call;
    internal List<SceneNodeDraft> Children { get; } = [];
}

internal sealed class ScenePlacement(SceneBuilder scene, Clock clock, string id, int order, SourceCall? call,
    ExactBarTime at, ExactBarTime duration) : SceneNodeDraft(scene, clock, id, order, call)
{
    internal SceneFragment? Fragment { get; init; }
    internal ExactBarTime At => at;
    internal ExactBarTime Duration => duration;
    internal SceneRepeat? Repeat { get; set; }
}

internal readonly record struct SceneRepeat(int Count, ExactBarTime Period, SourceCall? Call);
internal sealed record SceneVideo(StoryboardVideoClip Clip, VideoRef Asset, SourceCall? Call);

internal static class SceneChecks
{
    internal const int MeasureLimit = 1_000_000;

    internal static SourceCall? NewObjectId(Dictionary<string, SourceCall?> ids, string id)
    {
        var call = AuthorErrors.Capture();
        AssetRegistry.ValidateId(id, call);
        if (ids.TryGetValue(id, out var previous))
            throw Error($"Object ID '{id}' is already used in this scene or fragment.", call, previous, id);
        return call;
    }

    internal static StoryboardAuthoringException Error(string message, SourceCall? call, SourceCall? related = null,
        string? id = null) => AuthorErrors.Create(BuildPhase.Generate, message, call, related, id);

    internal static StoryboardAuthoringException FinishError(string message, SourceCall? call, SourceCall? related = null,
        string? id = null) => AuthorErrors.Create(BuildPhase.Serialize, message, call, related, id);

    internal static ExactBarTime Position<T>(Clock clock, T value, SourceCall? call, string id, ExactBarTime? bodyLength = null)
    {
        var exact = value switch
        {
            MediaMs milliseconds when clock == Clock.Media => new ExactBarTime(milliseconds.Value, 0, 1),
            BarTime bars when clock == Clock.Bar => bars.Exact,
            _ => throw Error("Time position does not match this scene's clock.", call, id: id)
        };
        if (exact > TimeLimit(clock)) throw Error("Time position exceeds the storyboard timeline limit.", call, id: id);
        if (bodyLength is { } length && exact > length)
            throw Error("Time is outside the enclosing clip or fragment body.", call, id: id);
        return exact;
    }

    internal static ExactBarTime Duration<D>(Clock clock, D value, SourceCall? call, string id)
    {
        var exact = value switch
        {
            MsDuration milliseconds when clock == Clock.Media => new ExactBarTime(milliseconds.Value, 0, 1),
            BarDuration bars when clock == Clock.Bar => bars.Exact,
            _ => throw Error("Duration does not match this scene's clock.", call, id: id)
        };
        if (exact <= ExactBarTime.Zero || exact > TimeLimit(clock))
            throw Error("Duration must be positive and within the storyboard timeline limit.", call, id: id);
        return exact;
    }

    internal static void PlacementEnd(Clock clock, ExactBarTime at, ExactBarTime duration, int count,
        ExactBarTime period, SourceCall? call, string id)
    {
        if (at + period * (count - 1) + duration > TimeLimit(clock))
            throw Error("Placement end exceeds the storyboard timeline limit.", call, id: id);
    }

    private static ExactBarTime TimeLimit(Clock clock) =>
        new(clock == Clock.Media ? MediaMs.Maximum : StoryboardLimits.MaxBar, 0, 1);

    internal static void Number(double value, double min, double max, string name, SourceCall? call, string? id = null)
    {
        if (!double.IsFinite(value) || value < min || value > max)
            throw Error(FormattableString.Invariant($"{name} must be finite and in [{min}, {max}]."), call, id: id);
    }

    internal static void Point(Point2 point, double min, double max, string name, SourceCall? call, string? id = null)
    {
        Number(point.X, min, max, $"{name} X", call, id);
        Number(point.Y, min, max, $"{name} Y", call, id);
    }

    internal static void PositiveMeasure(double value, string name, SourceCall? call, string id)
    {
        Number(value, 0, MeasureLimit, name, call, id);
        if ((float)value <= 0)
            throw Error($"{name} must be positive in UVSB.", call, id: id);
    }
}
