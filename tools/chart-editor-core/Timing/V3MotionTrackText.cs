using System.Globalization;
using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Compact authoring notation; the disk format remains the shared strict chart codec.</summary>
public static class V3MotionTrackText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Format(IReadOnlyList<V3MotionKey> keys) => string.Join(Environment.NewLine,
        keys.Select(key => $"{key.Offset.ImproperNumerator.ToString(Invariant)}/{key.Offset.Denominator.ToString(Invariant)}  " +
            key.Value.ToString("R", Invariant) + (key.CurveToNext is { } curve ? "  " + curve : "") +
            (key.CustomExpr is { } expression ? "  " + expression : "")));

    public static V3MotionKey[] Parse(string text)
    {
        var keys = new List<V3MotionKey>();
        var lineNumber = 0;
        using var lines = new StringReader(text);
        while (lines.ReadLine() is { } line)
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var fields = line.Split((char[]?)null, 4, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (fields.Length < 2 || !TryOffset(fields[0], out var offset) ||
                !double.TryParse(fields[1], NumberStyles.Float, Invariant, out var value) || !double.IsFinite(value))
                throw Error("Use a signed bar fraction and a finite value (decimal point: .).");
            V2ScrollCurve? curve = null;
            if (fields.Length >= 3)
            {
                if (!Enum.GetNames<V2ScrollCurve>().Any(name => name.Equals(fields[2], StringComparison.OrdinalIgnoreCase)) ||
                    !Enum.TryParse<V2ScrollCurve>(fields[2], true, out var parsed)) throw Error("Unknown outgoing easing.");
                curve = parsed;
            }
            var expression = fields.Length == 4 ? fields[3] : null;
            if ((curve == V2ScrollCurve.Custom) != !string.IsNullOrWhiteSpace(expression))
                throw Error("An expression is required for Custom and not allowed for other easings.");
            if (keys.Count >= V2Format.MaxMotionKeysPerTrack) throw Error($"A track accepts at most {V2Format.MaxMotionKeysPerTrack} keyframes.");
            if (keys.Count != 0 && keys[^1].Offset >= offset) throw Error("Keyframe offsets must strictly increase.");
            keys.Add(new V3MotionKey { Offset = offset, Value = value, CurveToNext = curve, CustomExpr = expression });
        }
        if (keys.Count != 0 && keys[^1].CurveToNext is not null) throw Error("The last keyframe cannot have an outgoing easing.");
        return keys.ToArray();

        FormatException Error(string reason) => new($"第 {lineNumber} 行 / Line {lineNumber}: {reason}");
    }

    public static bool TryOffset(string text, out ExactBarTime offset)
    {
        offset = default;
        var parts = text.Split('/');
        if (parts.Length is not (1 or 2) || !BigInteger.TryParse(parts[0], NumberStyles.AllowLeadingSign, Invariant, out var n) ||
            BigInteger.Abs(n) > ExactBarTime.MaxSafeInteger) return false;
        var d = BigInteger.One;
        if (parts.Length == 2 && (!BigInteger.TryParse(parts[1], NumberStyles.None, Invariant, out d) ||
            d <= 0 || d > ExactBarTime.MaxSafeInteger)) return false;
        offset = ExactBarTime.FromFraction(n, d);
        return true;
    }
}
