using System.Numerics;

namespace DynamiteUniverse.Shared.Chart.V2;

/// <summary>Validation of authored v3 motion key tracks and their composed geometry, independent of playback.</summary>
internal sealed class V3MotionValidation(string source, CustomCurveValidation curves)
{
    // Wide numeric safety envelopes, not authored playfield limits. Never clamp on read.
    private const double MaxGeometry = 1e15;
    private const double MaxSeconds = 1e9;
    private int _keys;

    internal void Timing(V2Chart chart)
    {
        var clock = new V2BpmTimeline(chart.Bpms, chart.AudioOffsetSec);
        var previous = new RuntimeTime(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        for (var i = 0; i < chart.Bpms.Count; i++)
        {
            var bpm = chart.Bpms[i];
            if (!double.IsFinite(240 / bpm.Bpm))
                throw Error($"/timing/bpms/{i}/bpm", "seconds per bar must be finite in v3");
            previous = PointTime(bpm.Time, previous, $"/timing/bpms/{i}/time");
        }
        previous = new(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        for (var i = 0; i < chart.ScrollSpeeds.Count; i++)
            previous = PointTime(chart.ScrollSpeeds[i].Time, previous, $"/scrollSpeeds/{i}/time");
        TrackTimes(chart.NotesLeft, "/notesLeft");
        TrackTimes(chart.NotesCenter, "/notesCenter");
        TrackTimes(chart.NotesRight, "/notesRight");

        void KeyTimes(IReadOnlyList<V3MotionKey> keys, ExactBarTime anchor, string track)
        {
            var time = new RuntimeTime(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
            for (var i = 0; i < keys.Count; i++)
                time = PointTime(anchor + keys[i].Offset, time, $"{track}/{i}/offset");
        }

        void TrackTimes(IReadOnlyList<V2Note> notes, string track)
        {
            for (var i = 0; i < notes.Count; i++)
            {
                var note = notes[i];
                var pointer = $"{track}/{i}";
                var end = PointTime(note.Time, new(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity),
                    pointer + "/time");
                KeyTimes(note.SpeedKeys, note.Time, pointer + "/speedKeys");
                KeyTimes(note.PositionKeys, note.Time, pointer + "/positionKeys");
                if (note is not V2PathNote path) continue;
                KeyTimes(path.HeadPositionKeys, note.Time, pointer + "/headPositionKeys");
                for (var j = 0; j < path.Nodes.Count; j++)
                {
                    var node = path.Nodes[j];
                    var item = $"{pointer}/nodes/{j}";
                    end = PointTime(node.Time, end, item + "/time");
                    KeyTimes(node.PositionKeys, node.Time, item + "/positionKeys");
                }
            }
        }

        RuntimeTime PointTime(ExactBarTime time, RuntimeTime earlier, string pointer)
        {
            var current = new RuntimeTime(time.ToDouble(), clock.ToSeconds(time), clock.RuntimeSecondsAt(time));
            if (!(Math.Abs(current.ExactSecond) <= MaxSeconds && Math.Abs(current.RuntimeSecond) <= MaxSeconds))
                throw Error(pointer, "v3 audio times must stay within ±1e9 seconds");
            if (current.Bar <= earlier.Bar || current.ExactSecond <= earlier.ExactSecond ||
                current.RuntimeSecond <= earlier.RuntimeSecond)
                throw Error(pointer, "v3 audio and bar times must stay distinct and ordered at runtime precision");
            return current;
        }
    }

    private readonly record struct RuntimeTime(double Bar, double ExactSecond, double RuntimeSecond);

    internal void Note(V2Note note, string pointer)
    {
        Track(note.SpeedKeys, pointer + "/speedKeys", null, speed: true);
        if (note is not V2PathNote path)
        {
            var offset = Track(note.PositionKeys, pointer + "/positionKeys", ExactBarTime.Zero);
            CheckPoint(note.Center, note.Width, offset, pointer + "/positionKeys");
            return;
        }

        var whole = Track(path.PositionKeys, pointer + "/positionKeys", path.EndTime - path.Time);
        var fromOffset = Track(path.HeadPositionKeys, pointer + "/headPositionKeys", ExactBarTime.Zero);
        var fromCenter = path.Center;
        var fromWidth = path.Width;
        var fromExpression = path.CustomExpr;
        CheckPoint(fromCenter, fromWidth, Add(whole, fromOffset), pointer + "/headPositionKeys");
        for (var i = 0; i < path.Nodes.Count; i++)
        {
            var node = path.Nodes[i];
            var nodePointer = $"{pointer}/nodes/{i}/positionKeys";
            var toOffset = Track(node.PositionKeys, nodePointer, ExactBarTime.Zero);
            var centerRange = fromExpression is null
                ? Range.Between(fromCenter, node.Center)
                : CustomRange(fromCenter, node.Center, curves.Resolve(fromExpression));
            // Base center/width builtins and PCHIP stay between their adjacent point values.
            // Extra position offsets blend linearly between nodes irrespective of the base curve.
            var width = Math.Max(Math.Max(fromWidth, node.Width), fromExpression is null ? 0 :
                CustomRange(fromWidth, node.Width, curves.Resolve(fromExpression)).Max);
            CheckPoint(centerRange, width, Add(whole, Range.Union(fromOffset, toOffset)), nodePointer);
            fromOffset = toOffset;
            fromCenter = node.Center;
            fromWidth = node.Width;
            fromExpression = node.CustomExpr;
        }
    }

    private Range Track(IReadOnlyList<V3MotionKey>? keys, string pointer, ExactBarTime? latest, bool speed = false)
    {
        if (keys is null) throw Error(pointer, "motion keys cannot be null");
        if (keys.Count > V2Format.MaxMotionKeysPerTrack)
            throw Error(pointer, $"motion track exceeds {V2Format.MaxMotionKeysPerTrack} keys");
        if (keys.Count > V2Format.MaxMotionKeysPerChart - _keys)
            throw Error(pointer, $"chart exceeds {V2Format.MaxMotionKeysPerChart} motion keys");
        _keys += keys.Count;
        if (keys.Count == 0) return Range.At(speed ? 1 : 0);

        var range = Range.At(keys[0]?.Value ?? 0);
        for (var i = 0; i < keys.Count; i++)
        {
            var item = $"{pointer}/{i}";
            var key = keys[i] ?? throw Error(item, "motion key cannot be null");
            if (key.Offset.Denominator <= BigInteger.Zero || key.Offset.Denominator > ExactBarTime.MaxSafeInteger ||
                BigInteger.Abs(key.Offset.ImproperNumerator) > ExactBarTime.MaxSafeInteger)
                throw Error(item + "/offset", "offset must have a signed JSON-safe numerator and a positive JSON-safe denominator");
            if (i > 0 && key.Offset <= keys[i - 1].Offset)
                throw Error(item + "/offset", "motion offsets must be strictly increasing");
            if (latest is { } maximum && key.Offset > maximum)
                throw Error(item + "/offset", "position key is after its movement endpoint");
            if (speed && !V2Format.IsValidMotionSpeed(key.Value))
                throw Error(item + "/value", "v3 speed must be zero or have magnitude at least 0.001 and use 0.001 precision");
            CheckValueRange(Range.At(key.Value), item + "/value", speed);
            if (key.CurveToNext is { } curve && !Enum.IsDefined(curve))
                throw Error(item + "/curveToNext", "unknown motion curve");
            if (i + 1 == keys.Count && (key.CurveToNext is not null || key.CustomExpr is not null))
                throw Error(item + (key.CurveToNext is not null ? "/curveToNext" : "/customExpr"),
                    "tail motion key must omit the outgoing curve and expression");
            var compiled = curves.MotionKey(key, item);
            var segment = compiled is not null && keys[i + 1] is { } next
                ? CustomRange(key.Value, next.Value, compiled)
                : Range.At(key.Value);
            CheckValueRange(segment, item + "/customExpr", speed);
            range = Range.Union(range, segment);
        }
        return range;
    }

    private void CheckValueRange(Range range, string pointer, bool speed)
    {
        if (!double.IsFinite(range.Min) || !double.IsFinite(range.Max))
            throw Error(pointer, "actual motion values must be finite");
        if (speed && (range.Min < -V2Format.MaxMotionSpeed || range.Max > V2Format.MaxMotionSpeed))
            throw Error(pointer, $"actual speed multiplier must remain in [-{V2Format.MaxMotionSpeed}, {V2Format.MaxMotionSpeed}]");
        if (!speed && !SafeGeometry(range))
            throw Error(pointer, "actual position offsets must stay within ±1e15 chart units");
    }

    private void CheckPoint(double center, double width, Range offset, string pointer) =>
        CheckPoint(Range.At(center), width, offset, pointer);

    private void CheckPoint(Range center, double width, Range offset, string pointer)
    {
        var halfWidth = width / 2;
        var bounds = Add(Add(center, offset), new(-halfWidth, halfWidth));
        if (!SafeGeometry(center) || !(width <= MaxGeometry) || !SafeGeometry(offset) || !SafeGeometry(bounds))
            throw Error(pointer, "base geometry and combined position bounds must stay within ±1e15 chart units");
    }

    private static bool SafeGeometry(Range range) => range.Min >= -MaxGeometry && range.Max <= MaxGeometry;

    private static Range CustomRange(double from, double to, CustomCurve curve)
    {
        var (min, max) = CustomCurveGeometry.Range(from, to, curve);
        return new(min, max);
    }

    private static Range Add(Range a, Range b) => new(a.Min + b.Min, a.Max + b.Max);

    private readonly record struct Range(double Min, double Max)
    {
        public static Range At(double value) => new(value, value);
        public static Range Between(double a, double b) => new(Math.Min(a, b), Math.Max(a, b));
        public static Range Union(Range a, Range b) => new(Math.Min(a.Min, b.Min), Math.Max(a.Max, b.Max));
    }

    private V2DiagnosticException Error(string pointer, string message) => new(source, pointer, message);
}
