using System.Diagnostics;
using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

public sealed record StageMessage(string Event, JsonElement Data);
public sealed record StageAudioSnapshot(double Second, double AudioSecond, bool Playing,
    bool Paused, bool PanSuspended, int Loads, int Restarts, string? AudioSha256 = null);

public sealed class GodotStageService : IDisposable
{
    private readonly object _writeLock = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<long,
        TaskCompletionSource<StageAudioSnapshot>> _audioSnapshots = new();
    private long _nextRequestId;
    private Process? _process;
    private StageCommandOutbox? _outbox;
    private StageWireHistory _history = new();
    private bool _disposed;

    public event Action<StageMessage>? MessageReceived;
    public event Action<string>? RuntimeError;
    public nint NativeHandle { get; private set; }
    public int ProcessId { get { lock (_writeLock) return _process?.Id ?? 0; } }
    public bool Running { get { lock (_writeLock) return !_disposed && _process is { HasExited: false }; } }

    public void Start(nint parentHandle)
    {
        lock (_writeLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_process is { HasExited: false }) return;
            _outbox?.Stop(false); _outbox = null;
            _process?.Dispose();
            _process = null;
            NativeHandle = 0;
            FailSnapshots(new IOException("The stage restarted"));
            var start = StageLaunch.Create(AppContext.BaseDirectory, Directory.GetCurrentDirectory(),
                Environment.GetEnvironmentVariable("DYNAMAKER_GODOT"));
            start.ArgumentList.Add("--resolution");
            start.ArgumentList.Add("1x1");
            if (parentHandle != 0)
            {
                start.ArgumentList.Add("--wid");
                start.ArgumentList.Add(parentHandle.ToString());
            }
            var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to launch Godot");
            _process = process;
            _history = new();
            _outbox = new(line => Write(process, line), error => StageWriteFailed(process, error));
            process.OutputDataReceived += (_, e) =>
            {
                lock (_writeLock) { if (!_disposed && ReferenceEquals(process, _process)) ParseLine(e.Data); }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                lock (_writeLock)
                    if (!_disposed && ReferenceEquals(process, _process) && !string.IsNullOrWhiteSpace(e.Data))
                        RuntimeError?.Invoke(e.Data);
            };
            process.Exited += (_, _) =>
            {
                lock (_writeLock)
                {
                    if (_disposed || !ReferenceEquals(process, _process)) return;
                    NativeHandle = 0;
                    _outbox?.Stop(false);
                    FailSnapshots(new IOException("The stage exited"));
                    MessageReceived?.Invoke(new StageMessage("exited", JsonSerializer.SerializeToElement(new { })));
                }
            };
            process.EnableRaisingEvents = true;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
    }

    public void Send(object command) => TrySend(command);

    private bool TrySend(object command)
    {
        var line = JsonSerializer.Serialize(command);
        return Enqueue(() => line);
    }

    private bool Enqueue(Func<string> line, StageDocumentTarget? replaceable = null, bool graph = false) =>
        Enqueue(outbox => outbox.Post(line, replaceable, graph), false);

    private T Enqueue<T>(Func<StageCommandOutbox, T> post, T unavailable)
    {
        Process? process = null;
        try
        {
            lock (_writeLock)
            {
                if (_disposed || _process is not { HasExited: false } current || _outbox is null) return unavailable;
                process = current;
                try { return post(_outbox); }
                catch (IOException) { _outbox.Stop(false); throw; }
            }
        }
        catch (IOException ex) { if (process is not null) StageWriteFailed(process, ex); return unavailable; }
    }

    private void StageWriteFailed(Process process, Exception error)
    {
        lock (_writeLock)
        {
            if (_disposed || process != _process) return;
            FailSnapshots(error);
        }
        RuntimeError?.Invoke("Preview connection stopped: " + error.Message);
        // A partially delivered command is not recoverable by resuming on this pipe. The normal exited/retry
        // lifecycle invalidates the stage target; no author document is closed or marked saved.
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private static void Write(Process process, string line)
    {
        process.StandardInput.WriteLine(line);
        process.StandardInput.Flush();
    }

    internal void SendDocument(bool incremental, StageDocumentTarget target, StageMediaSource media,
        DynamiteUniverse.Shared.Chart.V2.V2Chart snapshot, string title, string artist, double bar, long revision, IReadOnlyList<string> selection,
        string difficulty, int? level, long appliedPlacementThrough, EditorSelectionClock selectionClock, StageNotePatch? direct)
    {
        var ids = selection.ToArray();
        Enqueue(outbox =>
        {
            var history = _history;
            return outbox.PostDocument(() => EncodeDocument(incremental, target, media, snapshot, title, artist, bar,
                revision, ids, difficulty, level, appliedPlacementThrough, selectionClock, history, direct),
                target, incremental, delta: direct is not null);
        }, false);
    }

    // Owned by one process's serial writer. A replaced queue entry never advances this baseline.
    internal sealed class StageWireHistory
    {
        internal StageDocumentTarget? Target;
        internal long Revision;
        internal V2Chart? Chart;
    }

    internal static string EncodeDocument(bool incremental, StageDocumentTarget target, StageMediaSource media,
        DynamiteUniverse.Shared.Chart.V2.V2Chart snapshot, string title, string artist, double bar, long revision,
        string[] selection, string difficulty, int? level, long appliedPlacementThrough = 0,
        EditorSelectionClock selectionClock = default, StageWireHistory? history = null, StageNotePatch? direct = null)
    {
        // A direct delta depends on its exact predecessor. It is an ordered barrier and never
        // becomes the baseline for diffing a later full graph.
        var patch = direct ?? (incremental && history?.Target == target && history.Chart is { } previous
            ? StageNotePatch.Between(previous, snapshot) : null);
        var line = JsonSerializer.Serialize(new
        {
            command = patch is not null ? "patch" : incremental ? "update" : "load", target = target.Wire,
            baseRevision = direct is null ? history?.Revision : revision - 1, removed = patch?.Removed,
            chart = System.Text.Encoding.UTF8.GetString(V2JsonEncoder.EncodeChart(patch?.Changes ?? snapshot, false)),
            title, artist, audioPath = media.Path, audioSha256 = media.CommittedSha256, bar, revision, selection,
            difficulty, level, curveOwner = target.ChartKey, appliedPlacementThrough,
            shellSelection = selectionClock.Shell, stageSelection = selectionClock.Stage,
        });
        if (history is not null) (history.Target, history.Revision, history.Chart) = (target, revision, direct is null ? snapshot : null);
        return line;
    }

    internal bool SetStageView(StageViewMode mode, long viewRequest, bool fromMenu) =>
        TrySend(new { command = "stageView", mode = mode.ToString(), viewRequest, fromMenu });

    public bool TogglePlayback(bool playing, long clockRequest = 0) => TrySend(new { command = "play", playing, clockRequest });
    public bool Seek(double bar, long clockRequest = 0) => Seek(bar, clockRequest, null);
    internal bool Seek(double bar, long clockRequest, ExactBarTime? anchor)
    {
        var line = EncodeSeek(bar, clockRequest, anchor);
        return Enqueue(() => line);
    }
    internal StageSeekResult SeekTimeline(TimelineSeekSample sample, TimelineSeekTarget target, long clockRequest) =>
        Enqueue(outbox => outbox.PostTimelineSeek(sample, target, () => EncodeSeek(target.Bar, clockRequest, target.Anchor)), StageSeekResult.Unavailable);
    internal static string EncodeSeek(double bar, long clockRequest, ExactBarTime? anchor = null) => anchor is { } exact
        ? JsonSerializer.Serialize(new { command = "seek", bar, clockRequest, anchor = ExactBarTimeText.Format(exact) })
        : JsonSerializer.Serialize(new { command = "seek", bar, clockRequest });
    public bool SetPlayerSpeed(double multiplier, long rateRequest = 0) => TrySend(new { command = "playerSpeed", multiplier, rateRequest });
    public bool SetPlaybackRate(double multiplier, long rateRequest = 0) => TrySend(new { command = "playbackRate", multiplier, rateRequest });
    public void SetAuthoring(string tool, string type, string track, double width, int grid, bool positionSnap = true) =>
        Send(new { command = "authoring", tool, type, track, width, grid, positionSnap });
    public void Capture(string path) => Send(new { command = "capture", path });

    public async Task<StageAudioSnapshot> AudioSnapshotAsync()
    {
        var id = Interlocked.Increment(ref _nextRequestId);
        var source = new TaskCompletionSource<StageAudioSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        _audioSnapshots[id] = source;
        try
        {
            if (!TrySend(new { command = "audioSnapshot", requestId = id }))
                throw new IOException("The stage is not available");
            return await source.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { _audioSnapshots.TryRemove(id, out _); }
    }

    public void Dispose()
    {
        Process? process;
        lock (_writeLock)
        {
            if (_disposed) return;
            _disposed = true;
            NativeHandle = 0;
            process = _process;
            _process = null;
            FailSnapshots(new ObjectDisposedException(nameof(GodotStageService)));
            _outbox?.Stop(sendQuit: true); _outbox = null;
            if (process is null) return;
        }
        // Never hold the event/write lock while waiting for redirected readers to finish.
        try
        {
            if (!process.WaitForExit(1500))
            {
                process.Kill(true);
                process.WaitForExit(1500);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        { RuntimeError?.Invoke("Stage shutdown failed: " + ex.Message); }
        finally { process.Dispose(); }
    }

    private void FailSnapshots(Exception error)
    {
        foreach (var id in _audioSnapshots.Keys)
            if (_audioSnapshots.TryRemove(id, out var source)) source.TrySetException(error);
    }

    internal void ParseLine(string? line)
    {
        if (line is null || !line.StartsWith("DYNA_STAGE ", StringComparison.Ordinal)) return;
        long? request = null;
        try
        {
            using var json = JsonDocument.Parse(line["DYNA_STAGE ".Length..]);
            var root = json.RootElement;
            var name = root.GetProperty("event").GetString() ?? "unknown";
            if (name == "ready" && root.TryGetProperty("hwnd", out var hwnd))
                NativeHandle = (nint)hwnd.GetInt64();
            if (name == "audioSnapshot")
            {
                request = root.GetProperty("requestId").GetInt64();
                var snapshot = new StageAudioSnapshot(root.GetProperty("second").GetDouble(),
                    root.GetProperty("audioSecond").GetDouble(), root.GetProperty("audioPlaying").GetBoolean(),
                    root.GetProperty("audioPaused").GetBoolean(), root.GetProperty("panSuspended").GetBoolean(),
                    root.GetProperty("audioLoads").GetInt32(), root.GetProperty("audioRestarts").GetInt32(),
                    root.TryGetProperty("audioSha256", out var hash) ? hash.GetString() : null);
                if (!double.IsFinite(snapshot.Second) || !double.IsFinite(snapshot.AudioSecond))
                    throw new FormatException("Non-finite audio position");
                if (_audioSnapshots.TryRemove(request.Value, out var source)) source.TrySetResult(snapshot);
            }
            MessageReceived?.Invoke(new StageMessage(name, root.Clone()));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            if (request is { } id && _audioSnapshots.TryRemove(id, out var source)) source.TrySetException(ex);
            RuntimeError?.Invoke("Invalid stage event: " + ex.Message);
        }
    }
}
