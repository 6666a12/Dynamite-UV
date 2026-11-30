using System.Buffers.Binary;
using DynamiteUniverse.Shared.Chart.V2;

namespace CoreTests;

internal static class LocalRecordingSnapshotTests
{
    internal static void Run(Action<bool, string> check)
    {
        Console.WriteLine("[v2] local recording snapshot, decoder, and digest identity");
        var root = Directory.CreateTempSubdirectory("du-local-recording-");
        try
        {
            const string recording = "recording.wav";
            const string chartId = "hard";
            var entry = new V2ChartEntry
            {
                Id = chartId, Difficulty = V2Difficulty.Hard, Unrated = true,
                Charters = ["Synthetic fixture"], File = "hard.json",
            };
            var pack = new V2Pack
            {
                Id = "recording-snapshot", Revision = 1, Title = "Synthetic recording",
                Artist = "Core test", Audio = recording, Charts = [entry],
            };
            var chart = new V2Chart
            {
                ChartId = chartId, AudioOffsetSec = 0,
                Bpms = [new V2BpmEvent(ExactBarTime.Zero, 120)],
                NotesLeft = [], NotesRight = [],
                NotesCenter = [new V2BasicNote
                {
                    Id = "tap", Type = V2NoteType.Tap, Time = ExactBarTime.FromFraction(1, 4),
                    Center = 0, Width = 1,
                }],
            };
            File.WriteAllBytes(Path.Combine(root.FullName, "meta.json"), V2JsonEncoder.EncodePack(pack));
            File.WriteAllBytes(Path.Combine(root.FullName, entry.File), V2JsonEncoder.EncodeChart(chart));
            var path = Path.Combine(root.FullName, recording);
            var oldBytes = Wave(1024);
            var newBytes = Wave(-2048);
            File.WriteAllBytes(path, oldBytes);
            var timestamp = File.GetLastWriteTimeUtc(path);
            var length = new FileInfo(path).Length;

            var calls = 0;
            var first = V2Integration.LoadStrict(root.FullName, chartId, (resolved, captured, sha256) =>
            {
                calls++;
                // Replace the path after the strict reader has captured it but before this host
                // would decode it. A path-based decoder would now play the other recording.
                var staged = Path.Combine(root.FullName, "replacement.wav");
                File.WriteAllBytes(staged, newBytes);
                File.Move(staged, path, overwrite: true);
                File.SetLastWriteTimeUtc(path, timestamp);
                check(resolved == path && captured.AsSpan().SequenceEqual(oldBytes) &&
                    sha256 == V2GameplayDigest.Sha256Hex(captured) &&
                    BinaryPrimitives.ReadInt16LittleEndian(captured.AsSpan(44)) == 1024,
                    "strict host decodes the captured old samples, not whichever file now occupies their path");
                return 1.0;
            });
            check(calls == 1 && new FileInfo(path).Length == length && File.GetLastWriteTimeUtc(path) == timestamp,
                "selected audio callback runs once and replacement preserves filename, size and timestamp");
            var second = V2Integration.LoadStrict(root.FullName, chartId, (_, captured, sha256) =>
            {
                check(captured.AsSpan().SequenceEqual(newBytes) && sha256 == V2GameplayDigest.Sha256Hex(captured) &&
                    BinaryPrimitives.ReadInt16LittleEndian(captured.AsSpan(44)) == -2048,
                    "strict reload selects the replacement's exact PCM bytes despite identical file metadata");
                return 1.0;
            });
            check(first.GameplayDigest == V2GameplayDigest.Compute(chart, entry, oldBytes).Sha256 &&
                second.GameplayDigest == V2GameplayDigest.Compute(chart, entry, newBytes).Sha256 &&
                first.GameplayDigest != second.GameplayDigest,
                "each score digest identifies the same bytes its host got, including replacement during decoding");

            try
            {
                V2Integration.LoadStrict(root.FullName, chartId, (_, _, _) => 0.25);
                check(false, "strict validation must reject a host stream ending before the last judgement");
            }
            catch (V2DiagnosticException ex)
            {
                check(ex.Message.Contains("last main judgement", StringComparison.Ordinal),
                    "strict validation enforces chart duration using the decoded snapshot, not another file read");
            }
        }
        finally
        {
            Directory.Delete(root.FullName, recursive: true);
        }
    }

    private static byte[] Wave(short sample)
    {
        const int frames = 8_000;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + frames * sizeof(short));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(frames);   // 8 kHz
        writer.Write(frames * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(frames * sizeof(short));
        for (var i = 0; i < frames; i++) writer.Write(sample);
        return stream.ToArray();
    }
}
