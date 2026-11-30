using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Absolute half-open frame boundaries used by both sampling and the use table.</summary>
internal static class StoryboardSequenceTiming
{
    internal const int MaximumMilliseconds = 86_400_000;
    internal const long MaximumFractionComponent = 9_007_199_254_740_991;
    // Like exact BPM timing, bound operand growth from adversarial coprime denominators.
    private const int MaxOperandBits = 8192;
    private static readonly ExactBarTime DurationLimit = new(MaximumMilliseconds, 0, 1);

    internal static bool TryReadFraction(KdlValue value, bool positive, out ExactBarTime milliseconds)
    {
        milliseconds = ExactBarTime.Zero;
        if (value.Kind != KdlKind.String) return false;
        var text = value.Text.AsSpan();
        var slash = text.IndexOf('/');
        return slash > 0 && Digits(text[..slash], out var n) && Digits(text[(slash + 1)..], out var d) &&
            (!positive || n != 0) && TryFraction(n, d, out milliseconds);

        static bool Digits(ReadOnlySpan<char> digits, out long number)
        {
            number = 0;
            if (digits.Length is < 1 or > 16 || digits.Length > 1 && digits[0] == '0') return false;
            foreach (var c in digits)
            {
                if (c is < '0' or > '9') return false;
                number = number * 10 + c - '0';
            }
            return true;
        }
    }

    internal static bool TryFraction(long numerator, long denominator, out ExactBarTime milliseconds)
    {
        milliseconds = ExactBarTime.Zero;
        if (numerator is < 0 or > MaximumFractionComponent || denominator is < 1 or > MaximumFractionComponent)
            return false;
        milliseconds = ExactBarTime.FromFraction(numerator, denominator);
        return milliseconds <= DurationLimit;
    }

    internal static string MillisecondsError(bool positive) => FormattableString.Invariant(
        $"Expected {(positive ? "a positive" : "a nonnegative")} integer or quoted n/d in milliseconds, at most {MaximumMilliseconds}, with fraction components at most {MaximumFractionComponent}.");

    internal static string? DurationError(ExactBarTime total) => total > DurationLimit ? "Sequence duration limit exceeded." :
        total.Denominator.GetBitLength() > MaxOperandBits ? "Exact sequence timing work limit exceeded." : null;

    internal static StoryboardImage ImageAt(SamplerFrames sequence, in SamplerMoment start, double seconds) =>
        sequence.DistinctImages.Length == 1 ? sequence.DistinctImages[0] : sequence.Frames[Locate(sequence, start, seconds).Index].Image;

    internal static FramePosition Locate(SamplerFrames sequence, in SamplerMoment start, double seconds) =>
        sequence.LegacyIntegerTiming ? LocateInteger(sequence, start, seconds) : LocateExact(sequence, start, seconds);

    private static FramePosition LocateExact(SamplerFrames sequence, in SamplerMoment start, double seconds)
    {
        // An absolute boundary rounded to binary64 is <= this sample precisely when the
        // exact boundary is below the midpoint to the next sample (including ties if even).
        // Seek at that exact cutoff rather than applying floating-point modulo to the phase.
        var midpoint = (ExactBarTime.FromDouble(seconds) + ExactBarTime.FromDouble(Math.BitIncrement(seconds))) / 2;
        var inclusive = (BitConverter.DoubleToInt64Bits(seconds) & 1) == 0;
        var at = midpoint - ExactAnchor(start) + sequence.PhaseSeconds;
        var cycle = BigInteger.Zero;
        if (sequence.Loop)
        {
            var duration = sequence.DurationSeconds;
            cycle = BigInteger.DivRem(at.ImproperNumerator * duration.Denominator,
                at.Denominator * duration.ImproperNumerator, out var remainder);
            if (remainder.IsZero && !inclusive) cycle--;
            at -= duration * cycle;
        }
        var frames = sequence.Frames;
        var lo = 0;
        var hi = frames.Length - 1;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            var cmp = at.CompareTo(frames[mid].EndSeconds);
            if (cmp > 0 || cmp == 0 && inclusive) lo = mid + 1;
            else hi = mid;
        }
        return new(lo, cycle);
    }

    private static FramePosition LocateInteger(SamplerFrames sequence, in SamplerMoment start, double seconds)
    {
        var frames = sequence.Frames;
        long cycle = 0;
        long cycleMs = 0;
        if (sequence.Loop)
        {
            var duration = frames[^1].LegacyEndMilliseconds;
            cycle = (long)((seconds - start.Seconds) * 1000 / duration);
            cycleMs = cycle * duration;
            // The quotient is only an estimate. Correct it against rounded absolute boundaries.
            if (cycle > 0 && seconds < IntegerBoundary(start, cycleMs)) { cycle--; cycleMs -= duration; }
            else if (seconds >= IntegerBoundary(start, cycleMs + duration)) { cycle++; cycleMs += duration; }
        }
        var lo = 0;
        var hi = frames.Length - 1;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (seconds >= IntegerBoundary(start, cycleMs + frames[mid].LegacyEndMilliseconds)) lo = mid + 1;
            else hi = mid;
        }
        return new(lo, cycle);
    }

    internal static double FrameEnd(SamplerFrames sequence, in SamplerMoment start, BigInteger cycle, int index) =>
        sequence.LegacyIntegerTiming
            ? IntegerBoundary(start, (long)cycle * sequence.Frames[^1].LegacyEndMilliseconds + sequence.Frames[index].LegacyEndMilliseconds)
            : (ExactAnchor(start) + sequence.DurationSeconds * cycle + sequence.Frames[index].EndSeconds - sequence.PhaseSeconds).ToDouble();

    private static ExactBarTime ExactAnchor(in SamplerMoment start) => start.Milliseconds >= 0
        ? ExactBarTime.FromFraction(start.Milliseconds, 1000) : start.SequenceAnchor!.ExactSeconds;

    private static double IntegerBoundary(in SamplerMoment start, long relativeMilliseconds)
    {
        if (relativeMilliseconds == 0) return start.Seconds;
        if (start.Milliseconds >= 0) return (start.Milliseconds + relativeMilliseconds) / 1000d;
        var anchor = start.SequenceAnchor!;
        var offset = relativeMilliseconds / 1000d;
        var sum = start.Seconds + offset;
        var z = sum - start.Seconds;
        var sumError = (start.Seconds - (sum - z)) + (offset - z);
        var offsetError = Math.FusedMultiplyAdd(-offset, 1000d, relativeMilliseconds) / 1000d;
        var correction = sumError + anchor.Residual + offsetError;
        // TwoSum is exact here; the remaining roundoffs are small relative to the input
        // corrections (plus subnormal rounding). If that uncertainty crosses a rounding
        // midpoint, resolve from the exact anchor so tiny decisive bits are not lost.
        var uncertainty = Math.ScaleB(Math.Abs(sumError) + Math.Abs(anchor.Residual) + Math.Abs(offsetError), -48) +
            8 * double.Epsilon;
        return sum + (correction - uncertainty) == sum + (correction + uncertainty)
            ? sum + correction
            : (anchor.ExactSeconds + ExactBarTime.FromFraction(relativeMilliseconds, 1000)).ToDouble();
    }

    internal readonly record struct FramePosition(int Index, BigInteger Cycle)
    {
        internal BigInteger Ordinal(SamplerFrame[] frames) => Cycle * frames.Length + Index;
    }
}
