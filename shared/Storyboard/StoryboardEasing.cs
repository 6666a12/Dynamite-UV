using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

internal enum Ease : byte
{
    Linear, Step, SineIn, SineOut, SineInOut, QuadIn, QuadOut, QuadInOut,
    CubicIn, CubicOut, CubicInOut, QuartIn, QuartOut, QuartInOut, QuintIn, QuintOut, QuintInOut,
    ExpoIn, ExpoOut, ExpoInOut, CircIn, CircOut, CircInOut, BackIn, BackOut, BackInOut,
    ElasticIn, ElasticOut, ElasticInOut, BounceIn, BounceOut, BounceInOut, Custom
}

/// <summary>Outgoing timing curve and the range used to validate actual interpolated values.</summary>
internal readonly record struct StoryboardEasing(Ease Kind, CustomCurve? Curve = null)
{
    private const double Back = 1.70158;
    private const double BackBoth = Back * 1.525;
    private const double Elastic = 3;
    private const double ElasticBoth = 4.5;
    // Leave room for evaluation round-off at the analytic extrema (including 1 - min).
    private const double RangePadding = 1e-12;
    private static readonly double BackMinimum = BackMin(Back) - RangePadding;
    private static readonly double BackBothMinimum = BackMin(BackBoth) / 2 - RangePadding;
    private static readonly double ElasticMinimum = ElasticMin(Elastic) - RangePadding;
    private static readonly double ElasticBothMinimum = ElasticMin(ElasticBoth) / 2 - RangePadding;

    internal static bool TryReadNamed(string text, out Ease ease)
    {
        ease = text switch
        {
            "step" => Ease.Step, "linear" => Ease.Linear,
            "sine-in" => Ease.SineIn, "sine-out" => Ease.SineOut, "sine-in-out" => Ease.SineInOut,
            "quad-in" => Ease.QuadIn, "quad-out" => Ease.QuadOut, "quad-in-out" => Ease.QuadInOut,
            "cubic-in" => Ease.CubicIn, "cubic-out" => Ease.CubicOut, "cubic-in-out" => Ease.CubicInOut,
            "quart-in" => Ease.QuartIn, "quart-out" => Ease.QuartOut, "quart-in-out" => Ease.QuartInOut,
            "quint-in" => Ease.QuintIn, "quint-out" => Ease.QuintOut, "quint-in-out" => Ease.QuintInOut,
            "expo-in" => Ease.ExpoIn, "expo-out" => Ease.ExpoOut, "expo-in-out" => Ease.ExpoInOut,
            "circ-in" => Ease.CircIn, "circ-out" => Ease.CircOut, "circ-in-out" => Ease.CircInOut,
            "back-in" => Ease.BackIn, "back-out" => Ease.BackOut, "back-in-out" => Ease.BackInOut,
            "elastic-in" => Ease.ElasticIn, "elastic-out" => Ease.ElasticOut, "elastic-in-out" => Ease.ElasticInOut,
            "bounce-in" => Ease.BounceIn, "bounce-out" => Ease.BounceOut, "bounce-in-out" => Ease.BounceInOut,
            _ => Ease.Custom // Unknown; the decoder handles the custom spelling with its required expression.
        };
        return ease != Ease.Custom;
    }

    internal (double Min, double Max) ProgressRange => Kind switch
    {
        Ease.BackIn => (BackMinimum, 1),
        Ease.BackOut => (0, 1 - BackMinimum),
        Ease.BackInOut => (BackBothMinimum, 1 - BackBothMinimum),
        Ease.ElasticIn => (ElasticMinimum, 1),
        Ease.ElasticOut => (0, 1 - ElasticMinimum),
        Ease.ElasticInOut => (ElasticBothMinimum, 1 - ElasticBothMinimum),
        Ease.Custom => (Curve!.Minimum, Curve.Maximum),
        _ => (0, 1)
    };

    internal (double Min, double Max) ValueRange(float from, float until)
    {
        var (min, max) = ProgressRange;
        var a = Scalar(from, until, min);
        var b = Scalar(from, until, max);
        return (Math.Min(a, b), Math.Max(a, b));
    }

    internal double Evaluate(double t)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        return Kind switch
        {
            Ease.Step => 0,
            Ease.SineIn => 1 - Math.Cos(Math.PI * t / 2),
            Ease.SineOut => Math.Sin(Math.PI * t / 2),
            Ease.SineInOut => (1 - Math.Cos(Math.PI * t)) / 2,
            Ease.QuadIn => t * t,
            Ease.QuadOut => 1 - (1 - t) * (1 - t),
            Ease.QuadInOut => t < 0.5 ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t),
            Ease.CubicIn => Power(t, 3),
            Ease.CubicOut => 1 - Power(1 - t, 3),
            Ease.CubicInOut => InOut(t, Ease.CubicIn),
            Ease.QuartIn => Power(t, 4),
            Ease.QuartOut => 1 - Power(1 - t, 4),
            Ease.QuartInOut => InOut(t, Ease.QuartIn),
            Ease.QuintIn => Power(t, 5),
            Ease.QuintOut => 1 - Power(1 - t, 5),
            Ease.QuintInOut => InOut(t, Ease.QuintIn),
            Ease.ExpoIn => Math.Pow(2, 10 * (t - 1)),
            Ease.ExpoOut => 1 - Math.Pow(2, -10 * t),
            Ease.ExpoInOut => InOut(t, Ease.ExpoIn),
            Ease.CircIn => 1 - Math.Sqrt(1 - t * t),
            Ease.CircOut => Math.Sqrt(1 - (1 - t) * (1 - t)),
            Ease.CircInOut => InOut(t, Ease.CircIn),
            Ease.BackIn => BackIn(t, Back),
            Ease.BackOut => 1 - BackIn(1 - t, Back),
            Ease.BackInOut => t < .5 ? BackIn(t * 2, BackBoth) / 2 : 1 - BackIn((1 - t) * 2, BackBoth) / 2,
            Ease.ElasticIn => ElasticIn(t, Elastic),
            Ease.ElasticOut => 1 - ElasticIn(1 - t, Elastic),
            Ease.ElasticInOut => t < .5 ? ElasticIn(t * 2, ElasticBoth) / 2 : 1 - ElasticIn((1 - t) * 2, ElasticBoth) / 2,
            Ease.BounceIn => 1 - BounceOut(1 - t),
            Ease.BounceOut => BounceOut(t),
            Ease.BounceInOut => t < .5 ? (1 - BounceOut(1 - t * 2)) / 2 : (1 + BounceOut(t * 2 - 1)) / 2,
            Ease.Custom => Curve!.Evaluate(t),
            _ => t
        };
    }

    // Use the original float lerp inside the authored endpoints; overshoot uses the same
    // double arithmetic as range validation, so a validated dimension never wraps negative.
    internal static Vector3 Interpolate(Vector3 from, Vector3 until, double t, bool unit)
    {
        if (t is >= 0 and <= 1) return Vector3.Lerp(from, until, (float)t);
        return new((float)Channel(from.X, until.X), (float)Channel(from.Y, until.Y), (float)Channel(from.Z, until.Z));

        double Channel(float a, float b)
        {
            var value = Scalar(a, b, t);
            return unit ? Math.Clamp(value, 0, 1) : value;
        }
    }

    // A rounded float progress could close a shrinking clip early. Anchor at the nearer
    // endpoint inside the segment and retain double precision until the output cast.
    // Overshoot continues to use the same arithmetic as range validation.
    internal static float InterpolateClip(float from, float until, double t) => (float)(t is > .5 and <= 1
        ? until + ((double)from - until) * (1 - t) : Scalar(from, until, t));

    internal static Vector2 Position(Vector2 from, Vector2? firstControl, Vector2 lastControl, Vector2 until, double t)
    {
        if (t is < 0 or > 1)
        {
            if (firstControl is not { } c1) return Along(from, from, until, t);
            // A cubic has endpoint derivatives 3*(c1-from) and 3*(until-c2).
            return t < 0 ? Along(from, from, c1, 3 * t) : Along(until, lastControl, until, 3 * (t - 1));
        }
        var u = (float)t;
        if (firstControl is not { } c) return Vector2.Lerp(from, until, u);
        var a = Vector2.Lerp(from, c, u);
        var b = Vector2.Lerp(c, lastControl, u);
        var d = Vector2.Lerp(lastControl, until, u);
        return Vector2.Lerp(Vector2.Lerp(a, b, u), Vector2.Lerp(b, d, u), u);
    }

    private static Vector2 Along(Vector2 origin, Vector2 from, Vector2 until, double distance) =>
        new((float)(origin.X + ((double)until.X - from.X) * distance),
            (float)(origin.Y + ((double)until.Y - from.Y) * distance));

    private static double Scalar(float from, float until, double t) => from + ((double)until - from) * t;
    private static double Power(double t, int power) => power switch
    {
        3 => t * t * t,
        4 => t * t * t * t,
        _ => t * t * t * t * t
    };
    private static double InOut(double t, Ease incoming) => t < .5
        ? new StoryboardEasing(incoming).Evaluate(t * 2) / 2
        : 1 - new StoryboardEasing(incoming).Evaluate((1 - t) * 2) / 2;
    private static double BackIn(double t, double c) => t * t * ((c + 1) * t - c);
    private static double BackMin(double c) => BackIn(2 * c / (3 * (c + 1)), c);
    private static double AngularFrequency(double period) => 10 * Math.Tau / period;
    private static double ElasticIn(double t, double period) => Math.Pow(2, 10 * (t - 1)) * Math.Cos((t - 1) * AngularFrequency(period));
    private static double ElasticMin(double period)
    {
        // Closest negative local minimum to the end: earlier troughs have a smaller envelope.
        var frequency = AngularFrequency(period);
        var angle = Math.Atan(10 * Math.Log(2) / frequency) - Math.PI;
        return ElasticIn(1 + angle / frequency, period);
    }

    private static double BounceOut(double t)
    {
        const double amplitude = 7.5625, divisor = 2.75;
        if (t < 1 / divisor) return Math.Min(1, amplitude * t * t);
        if (t < 2 / divisor) { t -= 1.5 / divisor; return Math.Min(1, amplitude * t * t + .75); }
        if (t < 2.5 / divisor) { t -= 2.25 / divisor; return Math.Min(1, amplitude * t * t + .9375); }
        t -= 2.625 / divisor;
        return Math.Min(1, amplitude * t * t + .984375);
    }
}

/// <summary>Per-document budget: repeats share compiled immutable curves instead of duplicating knots.</summary>
internal sealed class StoryboardCustomEasings
{
    internal const int MaxExpressions = 64;
    internal const int MaxUses = 4_096;
    internal const int MaxDistinctKnots = 32_768;
    private readonly Dictionary<string, CustomCurve> _compiled = new(StringComparer.Ordinal);
    private int _uses, _knots;

    internal StoryboardEasing Resolve(string expression, SourcePoint point, string? id)
    {
        if (++_uses > MaxUses) throw Limit($"Storyboard exceeds {MaxUses} custom easing segments.");
        if (!_compiled.TryGetValue(expression, out var curve))
        {
            if (_compiled.Count >= MaxExpressions) throw Limit($"Storyboard exceeds {MaxExpressions} distinct custom easing expressions.");
            try { curve = CustomCurve.Compile(expression); }
            catch (FormatException error) { throw new StoryboardError("UVSB042", point, id, error.Message); }
            if (curve.Knots.Count > MaxDistinctKnots - _knots) throw Limit($"Storyboard exceeds {MaxDistinctKnots} distinct custom easing knots.");
            _knots += curve.Knots.Count;
            _compiled.Add(expression, curve);
        }
        return new(Ease.Custom, curve);

        StoryboardError Limit(string message) => new("UVSB002", point, id, message);
    }
}
