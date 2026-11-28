using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public sealed class BuildContext
{
    private readonly BuildState _state;
    internal BuildContext(BuildState state, AssetRegistry assets, ChartView? chart, ulong seed)
    {
        _state = state;
        Assets = assets;
        Chart = chart;
        Random = new(state, seed);
    }
    public AssetRegistry Assets { get; }
    public ChartView? Chart { get; }
    public BuildRandom Random { get; }
    public void ThrowIfCancelled() => _state.AssertAuthoring();
}

public sealed record PlannedNote(string Id, V2NoteType Type, Track Track, BarTime Time, BarTime EndTime);

public sealed class ChartView
{
    private readonly BuildState _state;
    private readonly V2BpmTimeline _timeline;
    private readonly PlannedNote[] _notes;
    internal ChartView(BuildState state, V2ResolvedChart selected)
    {
        _state = state;
        Id = selected.Entry.Id;
        _timeline = selected.BpmTimeline;
        _notes = selected.Chart.AllNotes.Select(pair => new PlannedNote(pair.Note.Id, pair.Note.Type, pair.Track,
            BarTime.FromExact(pair.Note.Time), BarTime.FromExact(pair.Note is V2PathNote path ? path.EndTime : pair.Note.Time)))
            .OrderBy(note => note.Time).ThenBy(note => note.Id, StringComparer.Ordinal).ToArray();
    }

    public string Id { get; }

    public IReadOnlyList<PlannedNote> NotesIn(BarTime from, BarTime until)
    {
        CheckRange(from, until);
        var first = LowerBound(from);
        var last = LowerBound(until);
        return Array.AsReadOnly(_notes[first..last]);
    }

    public IReadOnlyList<BarTime> BeatGrid(BarTime from, BarTime until, int subdivisions = 1)
    {
        CheckRange(from, until);
        if (subdivisions < 1) throw AuthorErrors.Create(BuildPhase.Generate, "Beat grid subdivisions must be positive.");
        var resolution = 4L * subdivisions;
        var first = Ceiling(from.Exact * resolution);
        var end = Ceiling(until.Exact * resolution);
        if (end - first > StoryboardLimits.MaxNodes)
            throw AuthorErrors.Create(BuildPhase.Generate, $"Beat grid exceeds {StoryboardLimits.MaxNodes} points.");
        var values = new BarTime[(int)(end - first)];
        for (var i = 0; i < values.Length; i++) values[i] = BarTime.FromExact(ExactBarTime.FromFraction(first + i, resolution));
        return Array.AsReadOnly(values);
    }

    public double BpmAt(BarTime at)
    {
        _state.AssertAuthoring();
        return _timeline.BpmAt(at.Exact);
    }

    public MediaMs ToMediaMs(BarTime at, Rounding rounding)
    {
        _state.AssertAuthoring();
        var value = _timeline.ToExactSeconds(at.Exact) * 1000;
        if (!value.IsNonNegative || value > new ExactBarTime(MediaMs.Maximum, 0, 1))
            throw AuthorErrors.Create(BuildPhase.Generate, "The exact media position is outside the UVSB millisecond range.");
        var rounded = rounding switch
        {
            Rounding.Floor => value.Bar,
            Rounding.Ceiling => Ceiling(value),
            Rounding.NearestEven => 2 * value.Numerator > value.Denominator ||
                2 * value.Numerator == value.Denominator && !value.Bar.IsEven ? value.Bar + 1 : value.Bar,
            _ => throw AuthorErrors.Create(BuildPhase.Generate, "Unknown media time rounding mode."),
        };
        return MediaMs.At((int)rounded);
    }

    private static BigInteger Ceiling(ExactBarTime value) => value.Numerator.IsZero ? value.Bar : value.Bar + 1;

    private void CheckRange(BarTime from, BarTime until)
    {
        _state.AssertAuthoring();
        if (from.CompareTo(until) > 0) throw AuthorErrors.Create(BuildPhase.Generate, "The beginning of a chart range cannot follow its end.");
    }

    private int LowerBound(BarTime time)
    {
        var low = 0;
        var high = _notes.Length;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (_notes[mid].Time.CompareTo(time) < 0) low = mid + 1;
            else high = mid;
        }
        return low;
    }
}

public sealed class BuildRandom
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly BuildState _state;
    private readonly ulong _seed;
    internal BuildRandom(BuildState state, ulong seed) => (_state, _seed) = (state, seed);

    public RandomStream ForKey(string key)
    {
        _state.AssertAuthoring();
        if (string.IsNullOrEmpty(key)) throw AuthorErrors.Create(BuildPhase.Generate, "Random keys must be nonempty.");
        try
        {
            var input = new byte[16 + StrictUtf8.GetByteCount(key)];
            BinaryPrimitives.WriteUInt64BigEndian(input, _seed);
            StrictUtf8.GetBytes(key.AsSpan(), input.AsSpan(16));
            return new(_state, input);
        }
        catch (EncoderFallbackException) { throw AuthorErrors.Create(BuildPhase.Generate, "Random keys must encode as valid UTF-8."); }
    }
}

public sealed class RandomStream
{
    private readonly BuildState _state;
    private readonly byte[] _input;
    private ulong _counter;
    private bool _exhausted;
    internal RandomStream(BuildState state, byte[] input) => (_state, _input) = (state, input);

    public double NextUnit()
    {
        _state.AssertAuthoring();
        if (_exhausted) throw AuthorErrors.Create(BuildPhase.Generate, "Random stream counter is exhausted.");
        BinaryPrimitives.WriteUInt64BigEndian(_input.AsSpan(8), _counter);
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(_input, digest);
        if (_counter == ulong.MaxValue) _exhausted = true;
        else _counter++;
        return (BinaryPrimitives.ReadUInt64BigEndian(digest) >> 11) * (1.0 / (1UL << 53));
    }
}
