using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public readonly record struct Backdrop
{
    private Backdrop(Rgb color) { Color = color; ReplacesBackground = true; }
    public static Backdrop Keep => default;
    public static Backdrop Replace(Rgb color) => new(color);
    internal bool ReplacesBackground { get; }
    internal Rgb Color { get; }
}

public sealed class Ease
{
    private Ease(string name, string? expression = null) { Name = name; Expression = expression; }
    internal string Name { get; }
    internal string? Expression { get; }

    public static Ease Step { get; } = new("step");
    public static Ease Linear { get; } = new("linear");
    public static Ease SineIn { get; } = new("sine-in");
    public static Ease SineOut { get; } = new("sine-out");
    public static Ease SineInOut { get; } = new("sine-in-out");
    public static Ease QuadIn { get; } = new("quad-in");
    public static Ease QuadOut { get; } = new("quad-out");
    public static Ease QuadInOut { get; } = new("quad-in-out");
    public static Ease CubicIn { get; } = new("cubic-in");
    public static Ease CubicOut { get; } = new("cubic-out");
    public static Ease CubicInOut { get; } = new("cubic-in-out");
    public static Ease QuartIn { get; } = new("quart-in");
    public static Ease QuartOut { get; } = new("quart-out");
    public static Ease QuartInOut { get; } = new("quart-in-out");
    public static Ease QuintIn { get; } = new("quint-in");
    public static Ease QuintOut { get; } = new("quint-out");
    public static Ease QuintInOut { get; } = new("quint-in-out");
    public static Ease ExpoIn { get; } = new("expo-in");
    public static Ease ExpoOut { get; } = new("expo-out");
    public static Ease ExpoInOut { get; } = new("expo-in-out");
    public static Ease CircIn { get; } = new("circ-in");
    public static Ease CircOut { get; } = new("circ-out");
    public static Ease CircInOut { get; } = new("circ-in-out");
    public static Ease BackIn { get; } = new("back-in");
    public static Ease BackOut { get; } = new("back-out");
    public static Ease BackInOut { get; } = new("back-in-out");
    public static Ease ElasticIn { get; } = new("elastic-in");
    public static Ease ElasticOut { get; } = new("elastic-out");
    public static Ease ElasticInOut { get; } = new("elastic-in-out");
    public static Ease BounceIn { get; } = new("bounce-in");
    public static Ease BounceOut { get; } = new("bounce-out");
    public static Ease BounceInOut { get; } = new("bounce-in-out");

    public static Ease Custom(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
            throw SceneChecks.Error("A custom easing requires a nonempty expression.", AuthorErrors.Capture());
        return new("custom", expression);
    }
}

/// <summary>Exact nonnegative milliseconds for a sequence phase or frame duration.</summary>
public readonly record struct SequenceMs
{
    private readonly ExactBarTime _value;
    internal SequenceMs(ExactBarTime value) => _value = value.IsZero ? default : value;
    internal ExactBarTime Exact => _value.IsZero ? ExactBarTime.Zero : _value;
    public long Numerator => (long)Exact.ImproperNumerator;
    public long Denominator => (long)Exact.Denominator;

    public static SequenceMs Of(int milliseconds) => Fraction(milliseconds, 1);
    public static SequenceMs Fraction(long numerator, long denominator)
    {
        if (!StoryboardSequenceTiming.TryFraction(numerator, denominator, out var exact))
            throw SceneChecks.Error(StoryboardSequenceTiming.MillisecondsError(positive: false), AuthorErrors.Capture());
        return new(exact);
    }
}

public sealed class Frame
{
    private Frame(ImageRef image, SequenceMs duration, SourceCall? call) { Image = image; Duration = duration; Call = call; }
    internal ImageRef Image { get; }
    internal SequenceMs Duration { get; }
    internal SourceCall? Call { get; }

    public static Frame Of(ImageRef image, MsDuration duration) => Of(image, SequenceMs.Of(duration.Value));
    public static Frame Of(ImageRef image, SequenceMs duration)
    {
        var call = AuthorErrors.Capture();
        if (image is null) throw SceneChecks.Error("A frame requires an image.", call);
        if (duration.Numerator == 0) throw SceneChecks.Error("Frame duration must be positive.", call);
        return new(image, duration, call);
    }
}

public sealed class Sequence
{
    private Sequence(bool loops, SequenceMs phase, Frame[] frames)
    { Loops = loops; Phase = phase; Frames = Array.AsReadOnly(frames); }
    internal bool Loops { get; }
    internal SequenceMs Phase { get; }
    internal IReadOnlyList<Frame> Frames { get; }

    public static Sequence Loop(params Frame[] frames) => Create(true, default, frames);
    public static Sequence Loop(SequenceMs phase, params Frame[] frames) => Create(true, phase, frames);
    public static Sequence OnceHold(params Frame[] frames) => Create(false, default, frames);
    public static Sequence OnceHold(SequenceMs phase, params Frame[] frames) => Create(false, phase, frames);

    // Only for a fresh, privately owned grid frame table whose uniform duration was checked up front.
    internal static Sequence FromValidatedGrid(bool loops, SequenceMs phase, Frame[] ownedFrames) =>
        new(loops, phase, ownedFrames);

    private static Sequence Create(bool loops, SequenceMs phase, Frame[] frames)
    {
        if (frames is null || frames.Length == 0)
            throw SceneChecks.Error("Sequence requires at least one frame.", AuthorErrors.Capture());
        var snapshot = (Frame[])frames.Clone();
        var total = default(SequenceMs).Exact;
        foreach (var frame in snapshot)
        {
            if (frame is null) throw SceneChecks.Error("Sequence cannot contain a null frame.", AuthorErrors.Capture());
            total += frame.Duration.Exact;
            if (StoryboardSequenceTiming.DurationError(total) is { } error)
                throw SceneChecks.Error(error, AuthorErrors.Capture(), frame.Call);
        }
        return new(loops, phase, snapshot);
    }
}

public readonly record struct GradientStop(double At, Rgba Color);

public sealed class Gradient
{
    private Gradient(Point2 from, Point2 to, GradientStop[] stops)
    { From = from; To = to; Stops = Array.AsReadOnly(stops); }
    internal Point2 From { get; }
    internal Point2 To { get; }
    internal IReadOnlyList<GradientStop> Stops { get; }

    public static Gradient Linear(Point2 from, Point2 to, params GradientStop[] stops)
    {
        var call = AuthorErrors.Capture();
        SceneChecks.Point(from, 0, 1, "Gradient start", call);
        SceneChecks.Point(to, 0, 1, "Gradient end", call);
        var dx = from.X - to.X;
        var dy = from.Y - to.Y;
        var roundedFrom = new Vector2((float)from.X, (float)from.Y);
        var roundedTo = new Vector2((float)to.X, (float)to.Y);
        // Check both the authored value and the shared runtime's own float threshold.
        if (dx * dx + dy * dy < 1e-12 || Vector2.DistanceSquared(roundedFrom, roundedTo) < 1e-12f)
            throw SceneChecks.Error("Gradient endpoints must be at least 0.000001 units apart.", call);
        if (stops is null || stops.Length < 2)
            throw SceneChecks.Error("Gradient requires at least two stops.", call);
        var snapshot = (GradientStop[])stops.Clone();
        if (snapshot[0].At != 0 || snapshot[^1].At != 1)
            throw SceneChecks.Error("Gradient requires stops at exactly 0 and 1.", call);
        var intervals = StoryboardLimits.GradientRampWidth - 1;
        for (var i = 0; i < snapshot.Length; ++i)
        {
            var position = snapshot[i].At;
            SceneChecks.Number(position, 0, 1, "Gradient stop", call);
            if (i > 0 && ((position - snapshot[i - 1].At) * intervals < 1 ||
                ((double)(float)position - (float)snapshot[i - 1].At) * intervals < 1))
                throw SceneChecks.Error($"Gradient stops must increase by at least 1/{intervals} of the ramp.", call);
        }
        return new(from, to, snapshot);
    }
}
