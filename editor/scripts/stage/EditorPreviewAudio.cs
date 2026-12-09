using System.Security.Cryptography;

namespace DynamiteUniverse.Editor;

/// <summary>One installed recording, independent of chart/load identity. A full load (including
/// an explicit reopen or same-path replacement) validates bytes; ordinary note updates do no I/O.
/// The Windows editor holds a read share through the native decoder's open/read, so neither an
/// in-place writer nor a rename can splice a different file between the hash and the decoded stream.</summary>
internal sealed class EditorPreviewRecording<T>(Func<string, T> decode) where T : class
{
    private string? _path;
    // A failed request is not an installed media identity. Drop it on a full load or a new source.
    private (string? Path, string? ExpectedHash)? _failedRequest;
    public string? Sha256 { get; private set; }
    public T? Stream { get; private set; }
    public int Decodes { get; private set; }

    // A chart can be edited without playable media. Catch only around the recording probe/decoder,
    // never around chart decoding, stage installation or document target validation.
    public (bool StreamChanged, string? Warning) RefreshForEditing(string? path, string? expectedSha256, bool fullLoad)
    {
        if (!fullLoad && _failedRequest is { } failed && string.Equals(path, failed.Path, StringComparison.OrdinalIgnoreCase) &&
            SameHash(expectedSha256, failed.ExpectedHash)) return (false, null);
        _failedRequest = null;
        try { return (Refresh(path, expectedSha256, fullLoad), null); }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            var changed = Stream is not null;
            Stream = null;
            _path = Sha256 = null;
            _failedRequest = (path, expectedSha256);
            return (changed, $"音频预览不可用，可继续静音制谱。 / Audio preview unavailable; editing continues without sound. {ex.Message}");
        }
    }

    public bool Refresh(string? path, string? expectedSha256, bool fullLoad)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            if (expectedSha256 is not null) throw new InvalidDataException("Recording fingerprint has no source.");
            var changed = Stream is not null;
            _path = Sha256 = null;
            Stream = null;
            return changed;
        }
        // Shell resolves package slots and pending imports to local absolute paths. A Godot
        // virtual resource is never a physical package recording or a System.IO hash input.
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException("Expected an absolute local recording path.");
        var samePath = string.Equals(_path, path, StringComparison.OrdinalIgnoreCase);
        if (!fullLoad && samePath && (expectedSha256 is null || SameHash(Sha256, expectedSha256))) return false;

        using var lease = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.SequentialScan);
        var hash = Convert.ToHexString(SHA256.HashData(lease));
        if (expectedSha256 is not null && !SameHash(expectedSha256, hash))
            throw new InvalidDataException("Recording changed on disk; reopen the package before previewing it.");
        // Same bytes and format can retain the native stream (including after committing a
        // pending external import). Re-evaluate even when size and timestamps happen to match.
        if (SameHash(hash, Sha256) && string.Equals(Path.GetExtension(path), Path.GetExtension(_path), StringComparison.OrdinalIgnoreCase))
        {
            _path = path;
            return false;
        }
        var next = decode(path); // A failing decode must not publish its path, hash or duration.
        Stream = next;
        Sha256 = hash;
        _path = path;
        Decodes++;
        return true;
    }

    private static bool SameHash(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Owns audio transport intent. A negative clock is silent pre-roll, never an offset
/// passed to Play. Crossing zero consumes a single start, independent of mixer acknowledgement.</summary>
internal sealed class EditorPreviewTransport(Action stop, Action<bool> pause, Action<double> start, Action<double> pitch)
{
    private bool _started;
    public bool Playing { get; private set; }
    public bool PanSuspended { get; private set; }
    public double Rate { get; private set; } = 1;
    public int Starts { get; private set; }

    public void SetRate(double value) { Rate = Math.Clamp(value, .2, 2); pitch(Rate); }

    public void SetPlaying(bool playing, double second, double? duration)
    {
        Playing = playing;
        if (!playing) Cancel();
        else TryStart(second, duration);
    }

    public void Seek(double second, double? duration)
    {
        Cancel(); // Always revoke the old position, including a jump into pre-roll during PAN.
        TryStart(second, duration);
    }

    public void BeginPan() { PanSuspended = true; pause(true); }
    public void EndPan(double second, double? duration, bool samePosition = false)
    {
        if (!PanSuspended) return;
        PanSuspended = false;
        if (samePosition && Playing && _started) pause(false);
        else if (Playing) Seek(second, duration);
    }

    public double Advance(double second, double delta, double? duration)
    {
        if (!Playing || PanSuspended) return second;
        second += delta * Rate;
        if (duration is { } length) second = Math.Min(second, length);
        TryStart(second, duration);
        return second;
    }

    private void Cancel() { stop(); _started = false; pause(true); }
    private void TryStart(double second, double? duration)
    {
        if (_started || !Playing || PanSuspended || duration is not { } end || second < 0 || second >= end) return;
        pause(false);
        start(second);
        _started = true;
        Starts++;
    }
}
