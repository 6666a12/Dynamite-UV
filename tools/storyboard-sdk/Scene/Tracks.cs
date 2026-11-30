using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public sealed class Property<TValue>
{
    internal Property(PropertySpec spec) => Spec = spec;
    internal PropertySpec Spec { get; }
}

public static class Props
{
    public static Property<double> PositionX { get; } = new(new("position.x", true, IsPosition: true));
    public static Property<double> PositionY { get; } = new(new("position.y", true, IsPosition: true));
    public static Property<double> ScaleX { get; } = new(new("scale.x", true, Min: 0));
    public static Property<double> ScaleY { get; } = new(new("scale.y", true, Min: 0));
    public static Property<double> Rotation { get; } = new(new("rotation", true, Min: -360_000, Max: 360_000));
    public static Property<double> Opacity { get; } = new(new("opacity", false, Min: 0, Max: 1));
    public static Property<bool> Visible { get; } = new(new("visible", true, IsBoolean: true));
    public static Property<bool> FlipX { get; } = new(new("flip-x", false, IsBoolean: true));
    public static Property<bool> FlipY { get; } = new(new("flip-y", false, IsBoolean: true));
    public static Property<Rgb> Tint { get; } = new(new("tint", false));
    public static Property<BlendMode> Blend { get; } = new(new("blend", false, IsBlend: true));
}

public sealed class ClipProperty
{
    internal ClipProperty(PropertySpec spec) => Spec = spec;
    internal PropertySpec Spec { get; }
}

public static class ClipProps
{
    public static ClipProperty X { get; } = new(new("x", true));
    public static ClipProperty Y { get; } = new(new("y", true));
    public static ClipProperty Width { get; } = new(new("width", true, Min: 0));
    public static ClipProperty Height { get; } = new(new("height", true, Min: 0));
}

public sealed class TrackBuilder<T, TValue>
{
    private readonly BuildState _state;
    private readonly Clock _clock;
    private readonly string _id;
    private readonly SceneTrack _track;
    private readonly ExactBarTime? _bodyLength;

    internal TrackBuilder(SceneObject node, SceneTrack track) : this(node.Scene.Assets.State, node.Clock, node.Id, track, node.BodyLength) { }

    internal TrackBuilder(BuildState state, Clock clock, string id, SceneTrack track, ExactBarTime? bodyLength = null)
    {
        _state = state;
        _clock = clock;
        _id = id;
        _track = track;
        _bodyLength = bodyLength;
    }

    public TrackBuilder<T, TValue> Key(T at, TValue value, Ease? easeToNext = null)
    {
        _state.AssertAuthoring();
        var call = AuthorErrors.Capture();
        if (_track.Intervals.Count != 0)
            throw SceneChecks.Error("Track cannot mix keys and segments.", call, _track.Intervals[0].Call, _id);
        var exact = SceneChecks.Position(_clock, at, call, _id, _bodyLength);
        if (_track.Keys.Count > 0 && exact <= _track.Keys[^1].At)
            throw SceneChecks.Error($"Track '{_track.Spec.Name}' keys must be strictly increasing.", call,
                _track.Keys[^1].Call, _id);
        CheckEase(easeToNext, call);
        if (value is null) throw SceneChecks.Error("Track key requires a value.", call, id: _id);
        _track.Spec.Validate(value, call, _id);
        _track.Keys.Add(new(exact, value, easeToNext, call));
        return this;
    }

    public TrackBuilder<T, TValue> Segment(T from, T until, TValue startValue, TValue endValue, Ease? ease = null,
        double progressFrom = 0, double progressUntil = 1)
    {
        _state.AssertAuthoring();
        var call = AuthorErrors.Capture();
        if (_track.Keys.Count != 0)
            throw SceneChecks.Error("Track cannot mix keys and segments.", call, _track.Keys[0].Call, _id);
        var a = SceneChecks.Position(_clock, from, call, _id, _bodyLength);
        var b = SceneChecks.Position(_clock, until, call, _id, _bodyLength);
        if (a >= b) throw SceneChecks.Error("Track segment requires from < until.", call, id: _id);
        if (_track.Intervals.Count > 0 && a < _track.Intervals[^1].End)
            throw SceneChecks.Error($"Track '{_track.Spec.Name}' segments overlap or are out of order.", call,
                _track.Intervals[^1].Call, _id);
        SceneChecks.Number(progressFrom, 0, 1, "Segment progress from", call, _id);
        SceneChecks.Number(progressUntil, 0, 1, "Segment progress until", call, _id);
        if (progressFrom >= progressUntil)
            throw SceneChecks.Error("Track segment requires progressFrom < progressUntil.", call, id: _id);
        CheckEase(ease, call);
        if (startValue is null || endValue is null) throw SceneChecks.Error("Track segment requires both values.", call, id: _id);
        _track.Spec.Validate(startValue, call, _id);
        _track.Spec.Validate(endValue, call, _id);
        _track.Intervals.Add(new(a, b, startValue, endValue, ease, call, progressFrom, progressUntil));
        return this;
    }

    private void CheckEase(Ease? ease, SourceCall? call)
    {
        if (_track.Spec.IsDiscrete && ease is not null && !ReferenceEquals(ease, Ease.Step))
            throw SceneChecks.Error("Discrete tracks accept only step easing.", call, id: _id);
    }
}

public sealed class ClipRectBuilder<T>
{
    private readonly SceneObject _node;
    private readonly SceneClipRect _rect;

    internal ClipRectBuilder(SceneObject node, SceneClipRect rect) { _node = node; _rect = rect; }

    public ClipRectBuilder<T> Track(ClipProperty property, Action<TrackBuilder<T, double>> body)
    {
        var call = _node.Begin();
        if (property is null) throw SceneChecks.Error("Clip rectangle track requires a property.", call, id: _node.Id);
        var spec = property.Spec;
        if (_rect.Tracks.TryGetValue(spec.Name, out var previous))
            throw SceneChecks.Error($"Clip rectangle track '{spec.Name}' is already set.", call, previous.Call, _node.Id);
        AuthorCallbacks.RequireSynchronous(body, "Clip rectangle track", call, _node.Id);
        var track = new SceneTrack(spec, call, false);
        _rect.Tracks.Add(spec.Name, track);
        AuthorCallbacks.InvokeBody(body, new(_node, track), "Clip rectangle track", call, _node.Id);
        return this;
    }
}

public sealed class PathBuilder<T>
{
    private readonly SceneObject _node;
    private readonly ScenePath _path;

    internal PathBuilder(SceneObject node, ScenePath path) { _node = node; _path = path; }

    public PathBuilder<T> Start(T at, Point2 point)
    {
        var call = _node.Begin();
        if (_path.Keys.Count > 0)
            throw SceneChecks.Error("Path Start must be called once before adding segments.", call, _path.Keys[0].Call, _node.Id);
        _path.Keys.Add(new(_node.ReadTime(at, call), Point(point, "Path point", call), call));
        return this;
    }

    public PathBuilder<T> LineTo(T at, Point2 to, Ease? ease = null) => Add(at, to, null, null, ease);

    public PathBuilder<T> CubicTo(T at, Point2 to, Point2 control1, Point2 control2, Ease? ease = null) =>
        Add(at, to, control1, control2, ease);

    internal PathBuilder<T> Add(T at, Point2 to, Point2? control1, Point2? control2, Ease? ease, SourceCall? outgoingCall = null)
    {
        var call = _node.Begin();
        if (_path.Keys.Count == 0)
            throw SceneChecks.Error("Path Start must precede its segments.", call, _path.Call, _node.Id);
        var previous = _path.Keys[^1];
        var exact = _node.ReadTime(at, call);
        if (exact <= previous.At)
            throw SceneChecks.Error("Path keys must be strictly increasing.", call, previous.Call, _node.Id);
        Point(to, "Path point", call);
        if (control1 is { } first) Point(first, "First path control", outgoingCall ?? call);
        if (control2 is { } second) Point(second, "Second path control", outgoingCall ?? call);
        _path.Keys[^1] = previous with { Ease = ease, Control1 = control1, Control2 = control2, OutgoingCall = outgoingCall ?? call };
        _path.Keys.Add(new(exact, to, call));
        return this;
    }

    private Point2 Point(Point2 value, string name, SourceCall? call)
    {
        SceneChecks.Point(value, -SceneChecks.MeasureLimit, SceneChecks.MeasureLimit, name, call, _node.Id);
        return value;
    }
}

internal sealed record PropertySpec(string Name, bool GroupAllowed, double Min = -SceneChecks.MeasureLimit,
    double Max = SceneChecks.MeasureLimit, bool IsPosition = false, bool IsBoolean = false, bool IsBlend = false)
{
    internal bool IsDiscrete => IsBoolean || IsBlend;

    internal void Validate(object value, SourceCall? call, string id)
    {
        if (value is double number) SceneChecks.Number(number, Min, Max, Name, call, id);
        if (value is BlendMode blend && blend is not (BlendMode.Normal or BlendMode.Add))
            throw SceneChecks.Error("Unknown blend mode.", call, id: id);
    }
}

internal sealed class SceneTrack(PropertySpec spec, SourceCall? call, bool helper)
{
    internal PropertySpec Spec => spec;
    internal SourceCall? Call => call;
    internal bool IsHelper => helper;
    internal List<SceneKey> Keys { get; } = [];
    internal List<SceneInterval> Intervals { get; } = [];

    internal IReadOnlyList<SceneKey> FinishKeys(string id)
    {
        if (Keys.Count == 0) throw SceneChecks.FinishError($"Track '{Spec.Name}' requires a key or segment.", Call, id: id);
        if (Keys[^1] is { Ease: not null } last)
            throw SceneChecks.FinishError($"The final key of track '{Spec.Name}' cannot have outgoing easing.", last.Call ?? Call, id: id);
        return Keys;
    }

    internal SceneInterval[] FinishSegments(string id)
    {
        var intervals = IsHelper ? Intervals.OrderBy(interval => interval.Start).ToArray() : Intervals.ToArray();
        for (var i = 1; i < intervals.Length; i++)
            if (intervals[i].Start < intervals[i - 1].End)
                throw SceneChecks.FinishError($"Track '{Spec.Name}' has overlapping intervals.", intervals[i].Call,
                    intervals[i - 1].Call, id);
        return intervals;
    }
}

internal readonly record struct SceneKey(ExactBarTime At, object Value, Ease? Ease, SourceCall? Call);
internal readonly record struct SceneInterval(ExactBarTime Start, ExactBarTime End, object From, object To,
    Ease? Ease, SourceCall? Call, double ProgressFrom = 0, double ProgressUntil = 1);

internal sealed class ScenePath(SourceCall? call)
{
    internal SourceCall? Call => call;
    internal List<ScenePathKey> Keys { get; } = [];
}

internal readonly record struct ScenePathKey(ExactBarTime At, Point2 Point, SourceCall? Call,
    Point2? Control1 = null, Point2? Control2 = null, Ease? Ease = null, SourceCall? OutgoingCall = null);
