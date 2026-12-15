using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public sealed class GroupBuilder<T, D>
{
    private readonly SceneObject _node;
    internal SceneObject Node => _node;
    private readonly SceneParent _parent;
    public StagePartBuilder<T> Filter(string id, string shader) => new(_node, "filter", id, shader);
    internal SceneParent Parent => _parent;
    internal GroupBuilder(SceneObject node, SceneParent parent) { _node = node; _parent = parent; }

    public SpriteBuilder<T> Sprite(string id, ImageRef image, int order = 0) => _parent.Sprite<T>(id, image, order);
    public SpriteBuilder<T> AnimatedSprite(string id, Sequence sequence, int order = 0) => _parent.AnimatedSprite<T>(id, sequence, order);
    public ShapeBuilder<T> Rect(string id, double width, double height, int order = 0) => _parent.Shape<T>(id, width, height, order, NodeKind.Rect);
    public ShapeBuilder<T> Ellipse(string id, double width, double height, int order = 0) => _parent.Shape<T>(id, width, height, order, NodeKind.Ellipse);
    public GroupBuilder<T, D> Group(string id, int order = 0) => _parent.Group<T, D>(id, order);
    public PlacementBuilder<D> Clip(string id, T at, D duration, Action<BodyScope<T, D>> body, int order = 0) =>
        _parent.Clip(id, at, duration, body, order);
    public PlacementBuilder<D> Place(string id, FragmentRef<T> fragment, T at, int order = 0) =>
        _parent.Place<T, D>(id, fragment, at, order);
    public void PlaceAnchors(string idPrefix, IEnumerable<AnchoredPlacement<T>> placements) =>
        _parent.PlaceAnchors<T, D, AnchoredPlacement<T>>(idPrefix, placements, static item => item);
    public void PlaceAnchors(string idPrefix, FragmentRef<T> fragment, IEnumerable<PlacementAnchor<T>> anchors, int order = 0) =>
        _parent.PlaceAnchors<T, D, PlacementAnchor<T>>(idPrefix, anchors, anchor => new(anchor, fragment, order));
    public ClipRectBuilder<T> ClipRect(double x, double y, double width, double height) => _node.SetClipRect<T>(x, y, width, height);

    public GroupBuilder<T, D> Active(T from, T until) { _node.SetActive(from, until); return this; }
    public GroupBuilder<T, D> Position(double x, double y) { _node.SetPair(Props.PositionX, x, Props.PositionY, y); return this; }
    public GroupBuilder<T, D> Scale(double x, double y) { _node.SetPair(Props.ScaleX, x, Props.ScaleY, y); return this; }
    public GroupBuilder<T, D> Rotation(double degrees) { _node.SetBase(Props.Rotation, degrees); return this; }
    public GroupBuilder<T, D> Visible(bool value) { _node.SetBase(Props.Visible, value); return this; }
    public GroupBuilder<T, D> Move(T start, T end, Point2 from, Point2 to, Ease? ease = null)
    { _node.AddPair(start, end, Props.PositionX, from.X, to.X, Props.PositionY, from.Y, to.Y, ease); return this; }
    public GroupBuilder<T, D> MoveX(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.PositionX, from, to, ease); return this; }
    public GroupBuilder<T, D> MoveY(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.PositionY, from, to, ease); return this; }
    public GroupBuilder<T, D> ScaleTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddPair(start, end, Props.ScaleX, from, to, Props.ScaleY, from, to, ease); return this; }
    public GroupBuilder<T, D> ScaleXTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.ScaleX, from, to, ease); return this; }
    public GroupBuilder<T, D> ScaleYTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.ScaleY, from, to, ease); return this; }
    public GroupBuilder<T, D> Rotate(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.Rotation, from, to, ease); return this; }
    public GroupBuilder<T, D> Track<TValue>(Property<TValue> property, Action<TrackBuilder<T, TValue>> body)
    { _node.SetTrack(property, body); return this; }
    public GroupBuilder<T, D> Path(Action<PathBuilder<T>> body) { _node.SetPath(body); return this; }
}

public sealed class SpriteBuilder<T>
{
    private readonly SceneObject _node;
    internal SceneObject Node => _node;
    public StagePartBuilder<T> Material(string shader) => new(_node, "material", "surface", shader);
    internal SpriteBuilder(SceneObject node) => _node = node;

    public SpriteBuilder<T> Active(T from, T until) { _node.SetActive(from, until); return this; }
    public SpriteBuilder<T> Position(double x, double y) { _node.SetPair(Props.PositionX, x, Props.PositionY, y); return this; }
    public SpriteBuilder<T> Scale(double x, double y) { _node.SetPair(Props.ScaleX, x, Props.ScaleY, y); return this; }
    public SpriteBuilder<T> Rotation(double degrees) { _node.SetBase(Props.Rotation, degrees); return this; }
    public SpriteBuilder<T> Visible(bool value) { _node.SetBase(Props.Visible, value); return this; }
    public SpriteBuilder<T> Opacity(double value) { _node.SetBase(Props.Opacity, value); return this; }
    public SpriteBuilder<T> Tint(Rgb color) { _node.SetBase(Props.Tint, color); return this; }
    public SpriteBuilder<T> FlipX(bool value) { _node.SetBase(Props.FlipX, value); return this; }
    public SpriteBuilder<T> FlipY(bool value) { _node.SetBase(Props.FlipY, value); return this; }
    public SpriteBuilder<T> Pivot(double u, double v) { _node.SetPivot(u, v); return this; }
    public SpriteBuilder<T> Blend(BlendMode mode) { _node.SetBlend(mode); return this; }
    public SpriteBuilder<T> Sampling(SamplingMode mode) { _node.SetSampling(mode); return this; }

    public SpriteBuilder<T> Move(T start, T end, Point2 from, Point2 to, Ease? ease = null)
    { _node.AddPair(start, end, Props.PositionX, from.X, to.X, Props.PositionY, from.Y, to.Y, ease); return this; }
    public SpriteBuilder<T> MoveX(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.PositionX, from, to, ease); return this; }
    public SpriteBuilder<T> MoveY(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.PositionY, from, to, ease); return this; }
    public SpriteBuilder<T> ScaleTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddPair(start, end, Props.ScaleX, from, to, Props.ScaleY, from, to, ease); return this; }
    public SpriteBuilder<T> ScaleXTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.ScaleX, from, to, ease); return this; }
    public SpriteBuilder<T> ScaleYTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.ScaleY, from, to, ease); return this; }
    public SpriteBuilder<T> Rotate(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.Rotation, from, to, ease); return this; }
    public SpriteBuilder<T> Fade(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.Opacity, from, to, ease); return this; }
    public SpriteBuilder<T> TintTo(T start, T end, Rgb from, Rgb to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.Tint, from, to, ease); return this; }
    public SpriteBuilder<T> Track<TValue>(Property<TValue> property, Action<TrackBuilder<T, TValue>> body)
    { _node.SetTrack(property, body); return this; }
    public SpriteBuilder<T> Path(Action<PathBuilder<T>> body) { _node.SetPath(body); return this; }
}

public sealed class ShapeBuilder<T>
{
    private readonly SceneObject _node;
    internal SceneObject Node => _node;
    public StagePartBuilder<T> Material(string shader) => new(_node, "material", "surface", shader);
    public WorldBuilder<T> Scene3D() => new(_node);
    internal ShapeBuilder(SceneObject node) => _node = node;

    public ShapeBuilder<T> Active(T from, T until) { _node.SetActive(from, until); return this; }
    public ShapeBuilder<T> Position(double x, double y) { _node.SetPair(Props.PositionX, x, Props.PositionY, y); return this; }
    public ShapeBuilder<T> Scale(double x, double y) { _node.SetPair(Props.ScaleX, x, Props.ScaleY, y); return this; }
    public ShapeBuilder<T> Rotation(double degrees) { _node.SetBase(Props.Rotation, degrees); return this; }
    public ShapeBuilder<T> Visible(bool value) { _node.SetBase(Props.Visible, value); return this; }
    public ShapeBuilder<T> Opacity(double value) { _node.SetBase(Props.Opacity, value); return this; }
    public ShapeBuilder<T> Tint(Rgb color) { _node.SetBase(Props.Tint, color); return this; }
    public ShapeBuilder<T> FlipX(bool value) { _node.SetBase(Props.FlipX, value); return this; }
    public ShapeBuilder<T> FlipY(bool value) { _node.SetBase(Props.FlipY, value); return this; }
    public ShapeBuilder<T> Pivot(double u, double v) { _node.SetPivot(u, v); return this; }
    public ShapeBuilder<T> Blend(BlendMode mode) { _node.SetBlend(mode); return this; }
    public ShapeBuilder<T> Fill(Gradient gradient) { _node.SetGradient(gradient); return this; }

    public ShapeBuilder<T> Move(T start, T end, Point2 from, Point2 to, Ease? ease = null)
    { _node.AddPair(start, end, Props.PositionX, from.X, to.X, Props.PositionY, from.Y, to.Y, ease); return this; }
    public ShapeBuilder<T> MoveX(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.PositionX, from, to, ease); return this; }
    public ShapeBuilder<T> MoveY(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.PositionY, from, to, ease); return this; }
    public ShapeBuilder<T> ScaleTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddPair(start, end, Props.ScaleX, from, to, Props.ScaleY, from, to, ease); return this; }
    public ShapeBuilder<T> ScaleXTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.ScaleX, from, to, ease); return this; }
    public ShapeBuilder<T> ScaleYTo(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.ScaleY, from, to, ease); return this; }
    public ShapeBuilder<T> Rotate(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.Rotation, from, to, ease); return this; }
    public ShapeBuilder<T> Fade(T start, T end, double from, double to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.Opacity, from, to, ease); return this; }
    public ShapeBuilder<T> TintTo(T start, T end, Rgb from, Rgb to, Ease? ease = null)
    { _node.AddInterval(start, end, Props.Tint, from, to, ease); return this; }
    public ShapeBuilder<T> Track<TValue>(Property<TValue> property, Action<TrackBuilder<T, TValue>> body)
    { _node.SetTrack(property, body); return this; }
    public ShapeBuilder<T> Path(Action<PathBuilder<T>> body) { _node.SetPath(body); return this; }
}

/// <summary>Common authoring state for transforms and drawable properties, independent of the public clock facade.</summary>
internal sealed class SceneObject(SceneBuilder scene, Clock clock, string id, int order, SourceCall? call,
    NodeKind kind, ExactBarTime? bodyLength) : SceneNodeDraft(scene, clock, id, order, call)
{
    internal StageDraft? Stage { get; set; }
    internal NodeKind Kind { get; } = kind;
    internal ExactBarTime? BodyLength => bodyLength;
    internal ImageRef? Image { get; init; }
    internal Sequence? Sequence { get; init; }
    internal Point2 Size { get; init; }
    internal SceneActive? Active { get; private set; }
    internal (Gradient Value, SourceCall? Call)? Gradient { get; private set; }
    internal SceneClipRect? ClipRect { get; private set; }
    internal Dictionary<string, SceneBase> Bases { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, SceneTrack> Tracks { get; } = new(StringComparer.Ordinal);
    internal ScenePath? Path { get; private set; }

    internal ExactBarTime ReadTime<T>(T time, SourceCall? source) => SceneChecks.Position(Clock, time, source, Id, BodyLength);

    internal void SetActive<T>(T from, T until)
    {
        var source = Begin();
        CheckOnce("Active", Active.HasValue, Active?.Call, source);
        var start = ReadTime(from, source);
        var end = ReadTime(until, source);
        if (start >= end) throw SceneChecks.Error("Active requires from < until.", source, id: Id);
        Active = new(start, end, source);
    }

    internal void SetBase<V>(Property<V> property, V value) where V : notnull
    {
        var source = Begin();
        CheckBase(property.Spec.Name, source);
        property.Spec.Validate(value, source, Id);
        Bases.Add(property.Spec.Name, new(value, source));
    }

    internal void SetPair(Property<double> first, double a, Property<double> second, double b)
    {
        var source = Begin();
        CheckBase(first.Spec.Name, source);
        CheckBase(second.Spec.Name, source);
        first.Spec.Validate(a, source, Id);
        second.Spec.Validate(b, source, Id);
        Bases.Add(first.Spec.Name, new(a, source));
        Bases.Add(second.Spec.Name, new(b, source));
    }

    internal void SetPivot(double u, double v)
    {
        var source = Begin();
        CheckBase("pivot", source);
        var point = new Point2(u, v);
        SceneChecks.Point(point, 0, 1, "Pivot", source, Id);
        Bases.Add("pivot", new(point, source));
    }

    internal void SetBlend(BlendMode mode)
    {
        var source = Begin();
        CheckBase("blend", source);
        if (mode is not (BlendMode.Normal or BlendMode.Add))
            throw SceneChecks.Error("Unknown blend mode.", source, id: Id);
        Bases.Add("blend", new(mode, source));
    }

    internal void SetSampling(SamplingMode mode)
    {
        var source = Begin();
        CheckBase("sampling", source);
        if (mode is not (SamplingMode.Linear or SamplingMode.Nearest))
            throw SceneChecks.Error("Unknown sampling mode.", source, id: Id);
        Bases.Add("sampling", new(mode, source));
    }

    internal void SetGradient(Gradient gradient)
    {
        var source = Begin();
        CheckOnce("Fill", Gradient.HasValue, Gradient?.Call, source);
        if (gradient is null) throw SceneChecks.Error("Fill requires a gradient.", source, id: Id);
        Gradient = (gradient, source);
    }

    internal ClipRectBuilder<T> SetClipRect<T>(double x, double y, double width, double height)
    {
        var source = Begin();
        CheckOnce("ClipRect", ClipRect is not null, ClipRect?.Call, source);
        ClipProps.X.Spec.Validate(x, source, Id);
        ClipProps.Y.Spec.Validate(y, source, Id);
        ClipProps.Width.Spec.Validate(width, source, Id);
        ClipProps.Height.Spec.Validate(height, source, Id);
        var rect = new SceneClipRect(x, y, width, height, source);
        ClipRect = rect;
        return new(this, rect);
    }

    internal void SetPath<T>(Action<PathBuilder<T>> body)
    {
        var source = Begin();
        CheckOnce("Path", Path is not null, Path?.Call, source);
        if ((Tracks.GetValueOrDefault(Props.PositionX.Spec.Name) ?? Tracks.GetValueOrDefault(Props.PositionY.Spec.Name)) is { } other)
            throw SceneChecks.Error("Path conflicts with position animation.", source, other.Call, Id);
        AuthorCallbacks.RequireSynchronous(body, "Path", source, Id);
        var path = new ScenePath(source);
        Path = path;
        AuthorCallbacks.InvokeBody(body, new(this, path), "Path", source, Id);
    }

    internal void SetTrack<T, V>(Property<V> property, Action<TrackBuilder<T, V>> body)
    {
        var source = Begin();
        if (property is null || Kind == NodeKind.Group && !property.Spec.GroupAllowed)
            throw SceneChecks.Error("This property is not supported on the object.", source, id: Id);
        var spec = property.Spec;
        CheckTrack(spec, false, source);
        AuthorCallbacks.RequireSynchronous(body, "Track", source, Id);
        var track = new SceneTrack(spec, source, false);
        Tracks.Add(spec.Name, track);
        AuthorCallbacks.InvokeBody(body, new(this, track), "Track", source, Id);
    }

    internal void AddInterval<T, V>(T start, T end, Property<V> property, V from, V to, Ease? ease) where V : notnull
    {
        var source = Begin();
        var (a, b) = Interval(start, end, source);
        var spec = property.Spec;
        CheckTrack(spec, true, source);
        spec.Validate(from, source, Id);
        spec.Validate(to, source, Id);
        StoreInterval(spec, new(a, b, from, to, ease, source));
    }

    internal void AddPair<T>(T start, T end, Property<double> first, double from1, double to1,
        Property<double> second, double from2, double to2, Ease? ease)
    {
        var source = Begin();
        var (a, b) = Interval(start, end, source);
        CheckTrack(first.Spec, true, source);
        CheckTrack(second.Spec, true, source);
        first.Spec.Validate(from1, source, Id);
        first.Spec.Validate(to1, source, Id);
        second.Spec.Validate(from2, source, Id);
        second.Spec.Validate(to2, source, Id);
        StoreInterval(first.Spec, new(a, b, from1, to1, ease, source));
        StoreInterval(second.Spec, new(a, b, from2, to2, ease, source));
    }

    private void CheckBase(string name, SourceCall? source)
    {
        if (Bases.TryGetValue(name, out var previous))
            throw SceneChecks.Error($"Base property '{name}' is already set.", source, previous.Call, Id);
    }

    private void CheckOnce(string name, bool isSet, SourceCall? previous, SourceCall? source)
    {
        if (isSet) throw SceneChecks.Error($"{name} is already set.", source, previous, Id);
    }

    private void CheckTrack(PropertySpec spec, bool helper, SourceCall? source)
    {
        if (Path is { } path && spec.IsPosition)
            throw SceneChecks.Error("Position animation conflicts with Path.", source, path.Call, Id);
        if (Tracks.TryGetValue(spec.Name, out var previous) && (!helper || !previous.IsHelper))
            throw SceneChecks.Error($"Track '{spec.Name}' already has an animation source.", source, previous.Call, Id);
    }

    private (ExactBarTime, ExactBarTime) Interval<T>(T start, T end, SourceCall? source)
    {
        var a = ReadTime(start, source);
        var b = ReadTime(end, source);
        if (a >= b) throw SceneChecks.Error("Animation interval requires start < end.", source, id: Id);
        return (a, b);
    }

    private void StoreInterval(PropertySpec spec, SceneInterval interval)
    {
        if (!Tracks.TryGetValue(spec.Name, out var track))
        {
            track = new(spec, interval.Call, true);
            Tracks.Add(spec.Name, track);
        }
        track.Intervals.Add(interval);
    }

    internal void CheckKeyRange(ExactBarTime time, SourceCall? key)
    {
        if (Active is { } active && (time < active.From || time > active.Until))
            throw SceneChecks.FinishError("Key is outside its object's Active interval.", key ?? Call, active.Call, Id);
    }
}

internal readonly record struct SceneActive(ExactBarTime From, ExactBarTime Until, SourceCall? Call);
internal readonly record struct SceneBase(object Value, SourceCall? Call);

internal sealed class SceneClipRect(double x, double y, double width, double height, SourceCall? call)
{
    internal double X => x;
    internal double Y => y;
    internal double Width => width;
    internal double Height => height;
    internal SourceCall? Call => call;
    internal Dictionary<string, SceneTrack> Tracks { get; } = new(StringComparer.Ordinal);
}
