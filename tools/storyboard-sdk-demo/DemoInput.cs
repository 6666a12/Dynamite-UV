using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

namespace StoryboardSdkDemo;

// Demo-only input generation. An author's real project would supply its own strict v2 pack and PNG.
internal static class DemoInput
{
    internal const string ChartId = "switchyard";
    private const int SampleRate = 16_000;

    // Original 32×16 RGBA atlas: cyan diamond in the left cell, amber outline in the right.
    private const string Atlas = "iVBORw0KGgoAAAANSUhEUgAAACAAAAAQCAYAAAB3AH1ZAAAAe0lEQVR42mNgoAH4fyzzPzbMQA+Ay3KyHKG3+OYEEKaW5SQ5AmY5sY7AZxHJjoBZanzl/38QJuQIYiwg2hHolhNyBCm+I6gWl+X4HIHPwP8v9t8BYaLUE7IclyMIWU7IEYPHAQMeBYMiEQ6KbDgoCqJBURQPisqIHtUxADLjtN/Qo8OiAAAAAElFTkSuQmCC";

    internal static void Write(string project, string pack, bool typography = false, bool materials = false, bool stage = false)
    {
        Directory.CreateDirectory(Path.Combine(project, "art"));
        File.WriteAllBytes(Path.Combine(project, "art", "signals.png"), Convert.FromBase64String(Atlas));
        Directory.CreateDirectory(Path.Combine(pack, "charts"));
        var chart = new V2Chart
        {
            ChartId = ChartId, AudioOffsetSec = 0.125,
            Bpms = [new(At(0), 120), new(At(2), 160)],
            NotesLeft = [Basic("left-a", At(0, 1, 4)), Basic("left-b", At(1), V2NoteType.ExTap),
                Basic("left-c", At(2, 1, 4)), Basic("left-d", At(3, 1, 4))],
            NotesCenter = [Basic("center-a", At(0, 1, 2)), Sustain("center-b", V2NoteType.Hold, At(1, 3, 4), At(2, 1, 4)),
                Basic("center-c", At(2, 1, 2), V2NoteType.ExTap), Basic("center-d", At(3, 1, 2))],
            NotesRight = [Basic("right-a", At(0, 3, 4)), Basic("right-b", At(1, 1, 4)),
                Basic("right-mine", At(1, 1, 2), V2NoteType.Mine),
                Sustain("right-c", V2NoteType.Mixer, At(2), At(2, 3, 4)), Basic("right-d", At(3, 3, 4))]
        };
        // At 120 BPM one full bar takes 2 seconds. Never schedule another
        // full bar beyond the material study; leave one second of audio tail.
        var studyMs = materials ? TypographyMaterials.DurationMs : 40_000;
        if (typography) chart = GalleryChart(studyMs / 2000);
        var meta = new V2Pack
        {
            Id = materials ? "fixture.sdk-materials" : typography ? "fixture.sdk-typography" : "fixture.sdk-switchyard", Revision = 1,
            Title = stage ? "Meridian" : materials ? "Chromatic Type Lab" : typography ? "Lumen Type Foundry" : "Switchyard", Artist = "SDK Demo",
            Audio = "switchyard.wav",
            Charts = [new V2ChartEntry { Id = ChartId, File = "charts/switchyard.json", Difficulty = V2Difficulty.Casual,
                Unrated = true, Charters = ["SDK Demo"] }]
        };
        File.WriteAllBytes(Path.Combine(pack, "meta.json"), V2JsonEncoder.EncodePack(meta));
        File.WriteAllBytes(Path.Combine(pack, "charts", "switchyard.json"), V2JsonEncoder.EncodeChart(chart));
        WriteWave(Path.Combine(pack, "switchyard.wav"), chart, typography ? studyMs + 1000 : stage ? 12000 : 8000, stage);
    }

    private static V2Chart GalleryChart(int bars) => new()
    {
        ChartId = ChartId, AudioOffsetSec = 0.125, Bpms = [new(At(0), 120)],
        NotesLeft = Enumerable.Range(0, bars).SelectMany(n => new[] { Basic($"a-{n}", At(n, 1, 4)), Basic($"b-{n}", At(n, 7, 8)) }).ToArray(),
        NotesCenter = Enumerable.Range(0, bars).Select(n => Basic($"c-{n}", At(n, 1, 2), n % 3 == 0 ? V2NoteType.ExTap : V2NoteType.Tap)).ToArray(),
        NotesRight = Enumerable.Range(0, bars).SelectMany(n => new[] { Basic($"d-{n}", At(n, 5, 8)), Basic($"e-{n}", At(n, 3, 4)) }).ToArray(),
    };

    private static void WriteWave(string path, V2Chart chart, int durationMs, bool stage)
    {
        var bpm = new V2BpmTimeline(chart.Bpms, chart.AudioOffsetSec);
        var samples = new double[SampleRate * durationMs / 1000];
        for (var beat = 0; beat < (stage ? 28 : durationMs / 500); beat++)
        {
            var at = bpm.ToSeconds(At(beat / 4, beat % 4, 4));
            AddTone(at, beat % 4 == 0 ? 116 : 78, .065, .10);
        }
        foreach (var (track, note) in chart.AllNotes)
        {
            if (note.Type is V2NoteType.Mine or V2NoteType.BarLine) continue;
            var hz = track switch { Track.Left => 261.626, Track.Center => 329.628, _ => 391.995 };
            AddTone(bpm.ToSeconds(note.Time), hz, .17, .20);
        }
        var bytes = samples.Length * sizeof(short);
        using var wave = new BinaryWriter(File.Create(path));
        wave.Write("RIFF"u8);
        wave.Write(36 + bytes);
        wave.Write("WAVEfmt "u8);
        wave.Write(16);
        wave.Write((short)1); // PCM, mono, 16-bit
        wave.Write((short)1);
        wave.Write(SampleRate);
        wave.Write(SampleRate * sizeof(short));
        wave.Write((short)sizeof(short));
        wave.Write((short)16);
        wave.Write("data"u8);
        wave.Write(bytes);
        foreach (var sample in samples)
            wave.Write((short)Math.Round(Math.Clamp(sample, -1, 1) * short.MaxValue));

        void AddTone(double seconds, double hz, double duration, double gain)
        {
            var start = (int)Math.Round(seconds * SampleRate);
            for (var i = 0; i < duration * SampleRate && start + i < samples.Length; i++)
            {
                var t = (double)i / SampleRate;
                var envelope = Math.Min(1, t / .004) * Math.Pow(1 - t / duration, 2);
                var phase = 2 * Math.PI * hz * t;
                samples[start + i] += gain * envelope * (.84 * Math.Sin(phase) + .16 * Math.Sin(phase * 2));
            }
        }
    }

    private static ExactBarTime At(long bar, long numerator = 0, long denominator = 1) => new(bar, numerator, denominator);
    private static V2BasicNote Basic(string id, ExactBarTime time, V2NoteType type = V2NoteType.Tap) => new()
        { Id = id, Type = type, Time = time, Center = 2.5, Width = 1 };
    private static V2PathNote Sustain(string id, V2NoteType type, ExactBarTime start, ExactBarTime end) => new()
    {
        Id = id, Type = type, Time = start, Center = 2, Width = 1.1,
        Nodes = [new V2PathNode { Id = id + "-tail", Time = end, Center = 3.1, Width = 1.1,
            Judge = type == V2NoteType.Hold ? true : null, JudgeWasExplicit = type == V2NoteType.Hold }]
    };
}
