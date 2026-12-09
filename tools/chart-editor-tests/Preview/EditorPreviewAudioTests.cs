using System.Security.Cryptography;
using DynamiteUniverse.Editor;
using static EditorTestSupport;

/// <summary>Exercise the exact stage transport and recording cache, substituting only the
/// hardware player and native decoder. Each second of the synthetic PCM has an identifiable tone marker.</summary>
internal static class EditorPreviewAudioTests
{
    private const int Hz = 8000;
    private sealed record Pcm(short[] Samples)
    {
        internal double Duration => (double)Samples.Length / Hz;
        internal short Marker(double second) => Samples[(int)(second * Hz)];
    }

    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("editor-preview-audio-");
        try
        {
            var path = Path.Combine(root.FullName, "recording.wav");
            WriteTone(path, 20, 3000);
            var recording = VerifyRecordingVersions(path);
            VerifyTransport(recording);
            VerifySilentAuthoring(Path.Combine(root.FullName, "working.wav"));
        }
        finally { root.Delete(recursive: true); }
    }

    private static Pcm VerifyRecordingVersions(string path)
    {
        static string Hash(string p) { using var stream = File.OpenRead(p); return Convert.ToHexString(SHA256.HashData(stream)); }
        var recording = new EditorPreviewRecording<Pcm>(DecodeTone);
        var oldHash = Hash(path);
        Check(recording.Refresh(path, oldHash, fullLoad: true) && recording.Stream!.Duration == 20 &&
            recording.Stream.Marker(0) == 3000 && recording.Sha256 == oldHash && recording.Decodes == 1,
            "G3: preview snapshot owns the decoded 20 s signal, length and hash");
        var first = recording.Stream;
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(!recording.Refresh(path, oldHash, fullLoad: false), "G3: an ordinary note update never reopens the recording");
        Check(!recording.Refresh(path, oldHash, fullLoad: true) && ReferenceEquals(first, recording.Stream) && recording.Decodes == 1,
            "G3: a full sibling-chart load reuses the shared native recording");

        var stamp = File.GetLastWriteTimeUtc(path);
        WriteTone(path, 40, 5000); File.SetLastWriteTimeUtc(path, stamp);
        ExpectException<InvalidDataException>(() => recording.Refresh(path, oldHash, fullLoad: true),
            "G3: a file replaced after the package snapshot is not decoded against its old digest");
        Check(recording.Sha256 == oldHash && ReferenceEquals(first, recording.Stream) && recording.Decodes == 1,
            "G3: a mismatched load cannot publish a new stream or digest");
        var reopenedHash = Hash(path);
        Check(recording.Refresh(path, reopenedHash, fullLoad: true) && reopenedHash != oldHash &&
            recording.Sha256 == reopenedHash && recording.Stream!.Duration == 40 && recording.Stream.Marker(0) == 5000 &&
            !ReferenceEquals(first, recording.Stream) && recording.Decodes == 2,
            "G3: explicit reopen of the same path installs the 40 s recording, its new samples and SHA");

        // Pending media have no committed package hash. Size/mtime alone must not authorize reuse.
        WriteTone(path, 40, 7000); File.SetLastWriteTimeUtc(path, stamp);
        Check(recording.Refresh(path, null, fullLoad: true) && recording.Sha256 == Hash(path) && recording.Sha256 != reopenedHash &&
            recording.Stream!.Marker(0) == 7000 && recording.Decodes == 3,
            "G3: reselecting replacement PCM of identical size and timestamp refreshes its signal");
        Check(!recording.Refresh(path, null, fullLoad: true) && recording.Decodes == 3,
            "G3: sibling sharing the pending replacement does not decode again");
        return recording.Stream!;
    }

    private static void VerifySilentAuthoring(string path)
    {
        var attempts = 0;
        var recording = new EditorPreviewRecording<Pcm>(p => { attempts++; return DecodeTone(p); });
        WriteTone(path, 2, 3000);
        recording.RefreshForEditing(path, null, fullLoad: true);
        var previousHash = recording.Sha256!;

        // Broken container against a valid file hash: decoder failure is not a chart failure.
        File.WriteAllBytes(path, "RIFF"u8.ToArray());
        var badHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        var broken = recording.RefreshForEditing(path, badHash, fullLoad: true);
        Check(broken.StreamChanged && broken.Warning?.Contains("editing continues without sound") == true && attempts == 2 &&
            recording.Stream is null && recording.Sha256 is null && recording.Decodes == 1,
            "E6/G3: undecodable WAV clears previous audio, duration and digest; chart authoring can continue silently");
        // Repair on disk, but a note edit does not re-probe a known failure or report it again.
        WriteTone(path, 2, 3000);
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(recording.RefreshForEditing(path, badHash.ToLowerInvariant(), fullLoad: false) == (false, null) && attempts == 2,
                "E6/G3: an ordinary chart update on failed media does not reopen the locked file or warn again");
        var repaired = recording.RefreshForEditing(path, previousHash, fullLoad: true);
        Check(repaired == (true, null) && attempts == 3 && recording.Stream?.Duration == 2 && recording.Stream.Marker(0) == 3000,
            "E6/G3: full reload of a repaired recording resumes from the correct playable stream");

        var expected = recording.Sha256!;
        WriteTone(path, 3, 9000);
        var mismatch = recording.RefreshForEditing(path, expected, fullLoad: true);
        Check(mismatch.StreamChanged && mismatch.Warning?.Contains("changed on disk") == true && attempts == 3 &&
            recording.Stream is null && recording.Sha256 is null,
            "E6/G3: mismatched committed hash revokes the old recording immediately and never decodes wrong bytes");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(recording.RefreshForEditing(path, expected, fullLoad: false) == (false, null),
                "E6/G3: repeated edits stay silent after a hash mismatch, without retries");
        WriteTone(path, 2, 3000);
        Check(recording.RefreshForEditing(path, expected, fullLoad: true) == (true, null) && attempts == 4 &&
            recording.Sha256 == expected && recording.Stream?.Duration == 2,
            "E6/G3: explicit full load retries the identical failed request after restoring the expected bytes");
        WriteTone(path, 3, 9000);
        recording.RefreshForEditing(path, expected, fullLoad: true);
        var newHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        Check(recording.RefreshForEditing(path, newHash, fullLoad: false) == (true, null) && attempts == 5 &&
            recording.Sha256 == newHash && recording.Stream?.Duration == 3 && recording.Stream.Marker(0) == 9000,
            "E6/G3: a new import identity retries even at the same path and only publishes verified signal and duration");
        Check(recording.RefreshForEditing(path, newHash, fullLoad: true) == (false, null) && attempts == 5,
            "E6/G3: sibling chart reuses the repaired recording without a second decode");
    }

    private static void VerifyTransport(Pcm pcm)
    {
        var playingFrom = (double?)null;
        var paused = false;
        var pitch = 1d;
        var stops = 0;
        var starts = new List<(double Second, short Marker)>();
        var transport = new EditorPreviewTransport(() => { playingFrom = null; stops++; }, p => paused = p,
            s => { playingFrom = s; starts.Add((s, pcm.Marker(s))); }, p => pitch = p);
        var end = pcm.Duration;
        transport.SetPlaying(true, 8, end);
        Check(starts.SequenceEqual([(8d, pcm.Marker(8))]) && pcm.Marker(8) != pcm.Marker(0),
            "E9: old playback has a distinguishable 8 s PCM marker");
        transport.Seek(-1, end);
        Check(transport.Playing && stops == 1 && playingFrom is null && starts.Count == 1,
            "E9: seeking back into negative time immediately revokes the old sound, before a frame");
        transport.SetRate(2);
        var clock = transport.Advance(-1, .25, end);
        Check(clock == -.5 && pitch == 2 && starts.Count == 1 && playingFrom is null,
            "E9: the 2x pre-roll advances silently at the selected rate");
        clock = transport.Advance(clock, .25, end);
        clock = transport.Advance(clock, .125, end);
        transport.SetPlaying(true, clock, end);
        Check(clock == .25 && starts.Count == 2 && starts[^1] == (0, pcm.Marker(0)) && !paused,
            "E9: zero starts the recording head once; later frames and duplicate play never restart");
        transport.SetRate(.5);
        transport.Seek(4, end);
        Check(starts.Count == 3 && stops == 2 && starts[^1] == (4, pcm.Marker(4)) && pitch == .5,
            "E9: a positive seek stops/restarts once at its own PCM marker without losing pitch");

        transport.BeginPan();
        transport.Seek(-.125, end);
        transport.SetPlaying(false, -.125, end); transport.SetPlaying(true, -.125, end);
        clock = transport.Advance(-.125, 20, end);
        Check(transport.PanSuspended && paused && playingFrom is null && clock == -.125 && starts.Count == 3,
            "E9: a held PAN blocks both clock and sound across seek, pause and play");
        transport.EndPan(clock, end); transport.EndPan(clock, end);
        Check(!transport.PanSuspended && playingFrom is null && starts.Count == 3,
            "E9: PAN release in pre-roll remains silent");
        clock = transport.Advance(clock, .5, end); transport.Advance(clock, 1, end);
        Check(clock == .125 && starts.Count == 4 && starts[^1] == (.125, pcm.Marker(.125)),
            "E9: a frame spanning zero starts once at the elapsed recording offset, not the old position");

        transport.SetPlaying(false, clock, end); transport.Seek(6, end);
        Check(transport.Advance(6, 5, end) == 6 && playingFrom is null && starts.Count == 4,
            "E9: a paused positive seek stays silent and frozen");
        transport.BeginPan(); transport.SetPlaying(true, 6, end); transport.Seek(7, end);
        transport.EndPan(7, end); transport.EndPan(7, end);
        Check(starts.Count == 5 && starts[^1] == (7, pcm.Marker(7)) && !paused && pitch == .5,
            "E9: PAN release at positive time resumes once from the final position");
        transport.BeginPan(); transport.EndPan(7, end, samePosition: true);
        Check(starts.Count == 5 && playingFrom == 7 && !paused, "No-motion PAN resumes the original stream without a restart");
        transport.Seek(-1, end); transport.SetPlaying(false, -1, end);
        Check(transport.Advance(-1, 12, end) == -1 && playingFrom is null && starts.Count == 5,
            "E9: pausing in pre-roll cannot start the recording later");
    }

    private static void WriteTone(string path, int seconds, short marker)
    {
        using var wav = new BinaryWriter(File.Create(path));
        var count = seconds * Hz;
        wav.Write("RIFF"u8); wav.Write(36 + 2 * count); wav.Write("WAVEfmt "u8); wav.Write(16);
        wav.Write((short)1); wav.Write((short)1); wav.Write(Hz); wav.Write(2 * Hz);
        wav.Write((short)2); wav.Write((short)16); wav.Write("data"u8); wav.Write(2 * count);
        for (var i = 0; i < count; i++) wav.Write((short)((i / 20 % 2 == 0 ? 1 : -1) * (marker + i / Hz * 100)));
    }

    // Test double for the four-format native decoder: only the intentionally small PCM fixture.
    private static Pcm DecodeTone(string path)
    {
        using var file = File.OpenRead(path);
        using var wav = new BinaryReader(file);
        file.Position = 40;
        var samples = new short[wav.ReadInt32() / 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = wav.ReadInt16();
        return new(samples);
    }
}
