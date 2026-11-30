using System.Globalization;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Storyboard.Sdk;

public readonly record struct MediaMs : IComparable<MediaMs>
{
    internal const int Maximum = 86_400_000;
    private MediaMs(int value) => Value = value;
    public int Value { get; }
    public static MediaMs At(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Maximum);
        return new(value);
    }
    public static MediaMs operator +(MediaMs at, MsDuration duration) => At(at.Value + duration.Value);
    public int CompareTo(MediaMs other) => Value.CompareTo(other.Value);
}

public readonly record struct MsDuration : IComparable<MsDuration>
{
    private MsDuration(int value) => Value = value;
    public int Value { get; }
    public static MsDuration Of(int value) => new(MediaMs.At(value).Value);
    public int CompareTo(MsDuration other) => Value.CompareTo(other.Value);
}

public readonly record struct BarTime : IComparable<BarTime>
{
    private readonly long _denominator;
    private BarTime(long bar, long numerator, long denominator)
    {
        Bar = bar;
        Numerator = numerator;
        _denominator = denominator == 1 ? 0 : denominator;
    }
    public long Bar { get; }
    public long Numerator { get; }
    public long Denominator => _denominator == 0 ? 1 : _denominator;
    public static BarTime At(long bar, long numerator = 0, long denominator = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bar);
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(numerator, denominator);
        return FromExact(new ExactBarTime(bar, numerator, denominator));
    }
    internal ExactBarTime Exact => new(Bar, Numerator, Denominator);
    internal static BarTime FromExact(ExactBarTime value)
    {
        if (!value.IsJsonSafeCanonical || value.Denominator <= 0)
            throw new ArgumentOutOfRangeException(nameof(value), "The normalized bar or denominator is outside the v2 authoring range.");
        return new((long)value.Bar, (long)value.Numerator, (long)value.Denominator);
    }
    public static BarTime operator +(BarTime at, BarDuration duration) => FromExact(at.Exact + duration.Exact);
    public int CompareTo(BarTime other) => Exact.CompareTo(other.Exact);
    public override string ToString() => Numerator == 0 ? Bar.ToString(CultureInfo.InvariantCulture) :
        FormattableString.Invariant($"{Bar}+{Numerator}/{Denominator}");
}

public readonly record struct BarDuration : IComparable<BarDuration>
{
    private readonly BarTime _value;
    private BarDuration(BarTime value) => _value = value;
    public long WholeBars => _value.Bar;
    public long Numerator => _value.Numerator;
    public long Denominator => _value.Denominator;
    public static BarDuration Fraction(long numerator, long denominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        return new(BarTime.FromExact(ExactBarTime.FromFraction(numerator, denominator)));
    }
    internal static BarDuration FromExact(ExactBarTime value) => new(BarTime.FromExact(value));
    internal ExactBarTime Exact => _value.Exact;
    public int CompareTo(BarDuration other) => _value.CompareTo(other._value);
    public override string ToString() => _value.ToString();
}

public readonly record struct Point2(double X, double Y);
public readonly record struct Rgb(byte R, byte G, byte B);
public readonly record struct Rgba(byte R, byte G, byte B, byte A);
public enum BlendMode { Normal, Add }
public enum SamplingMode { Linear, Nearest }
public enum Rounding { Floor, Ceiling, NearestEven }
