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
    private readonly SceneObject _node;
    private readonly SceneTrack _track;

    internal TrackBuilder(SceneObject node, SceneTrack track) { _node = node; _track = track; }

    public TrackBuilder<T, TValue> Key(T at, TValue value, Ease? easeToNext = null)
    {
        var call = _node.Begin();
        var exact = _node.ReadTime(at, call);
        if (_track.Keys.Count > 0 && exact <= _track.Keys[^1].At)
            throw SceneChecks.Error($"Track '{_track.Spec.Name}' keys must be strictly increasing.", call,
                _track.Keys[^1].Call, _node.Id);
        if (_track.Spec.IsBoolean && easeToNext is not null && !ReferenceEquals(easeToNext, Ease.Step))
            throw SceneChecks.Error("Boolean track keys accept only step easing.", call, id: _node.Id);
        if (value is null) throw SceneChecks.Error("Track key requires a value.", call, id: _node.Id);
        _track.Spec.Validate(value, call, _node.Id);
        _track.Keys.Add(new(exact, value, easeToNext, call));
        return this;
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

    private PathBuilder<T> Add(T at, Point2 to, Point2? control1, Point2? control2, Ease? ease)
    {
        var call = _node.Begin();
        if (_path.Keys.Count == 0)
            throw SceneChecks.Error("Path Start must precede its segments.", call, _path.Call, _node.Id);
        var previous = _path.Keys[^1];
        var exact = _node.ReadTime(at, call);
        if (exact <= previous.At)
            throw SceneChecks.Error("Path keys must be strictly increasing.", call, previous.Call, _node.Id);
        Point(to, "Path point", call);
        if (control1 is { } first) Point(first, "First path control", call);
        if (control2 is { } second) Point(second, "Second path control", call);
        _path.Keys[^1] = previous with { Ease = ease, Control1 = control1, Control2 = control2, OutgoingCall = call };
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
    double Max = SceneChecks.MeasureLimit, bool IsPosition = false, bool IsBoolean = false)
{
    internal void Validate(object value, SourceCall? call, string id)
    {
        if (value is double number) SceneChecks.Number(number, Min, Max, Name, call, id);
    }
}

internal sealed class SceneTrack(PropertySpec spec, SourceCall? call, bool helper)
{
    internal PropertySpec Spec => spec;
    internal SourceCall? Call => call;
    internal bool IsHelper => helper;
    internal List<SceneKey> Keys { get; } = [];
    internal List<SceneInterval> Intervals { get; } = [];

    internal IReadOnlyList<SceneKey> Finish(string id)
    {
        if (!IsHelper)
        {
            if (Keys.Count == 0) throw SceneChecks.FinishError($"Track '{Spec.Name}' requires a key.", Call, id: id);
            if (Keys[^1] is { Ease: not null } last)
                throw SceneChecks.FinishError($"The final key of track '{Spec.Name}' cannot have outgoing easing.",
                    last.Call ?? Call, id: id);
            return Keys;
        }

        // Every interval adds at least one end key, even when adjacent starts coalesce.
        if (Intervals.Count >= StoryboardLimits.MaxNodes) throw SceneChecks.NodeLimitError(Call, id);
        var keys = new List<SceneKey>(Intervals.Count * 2);
        foreach (var piece in Intervals.OrderBy(interval => interval.Start))
        {
            var start = new SceneKey(piece.Start, piece.From, piece.Ease, piece.Call);
            if (keys.Count == 0) keys.Add(start);
            else
            {
                var previous = keys[^1];
                if (start.At < previous.At)
                    throw SceneChecks.FinishError($"Track '{Spec.Name}' has overlapping intervals.", start.Call,
                        previous.Call, id);
                if (!Equals(start.Value, previous.Value))
                    throw SceneChecks.FinishError($"Track '{Spec.Name}' intervals have different boundary values; use an explicit track.",
                        start.Call, previous.Call, id);
                if (start.At == previous.At) keys[^1] = start;
                else keys.Add(start);
            }
            keys.Add(new(piece.End, piece.To, null, piece.Call));
        }
        return keys;
    }
}

internal readonly record struct SceneKey(ExactBarTime At, object Value, Ease? Ease, SourceCall? Call);
internal readonly record struct SceneInterval(ExactBarTime Start, ExactBarTime End, object From, object To,
    Ease? Ease, SourceCall? Call);

internal sealed class ScenePath(SourceCall? call)
{
    internal SourceCall? Call => call;
    internal List<ScenePathKey> Keys { get; } = [];
}

internal readonly record struct ScenePathKey(ExactBarTime At, Point2 Point, SourceCall? Call,
    Point2? Control1 = null, Point2? Control2 = null, Ease? Ease = null, SourceCall? OutgoingCall = null);
