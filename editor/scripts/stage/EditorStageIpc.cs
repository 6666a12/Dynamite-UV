using System.Collections.Concurrent;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using Godot;

namespace DynamiteUniverse.Editor;

public sealed class EditorStageIpc : IDisposable
{
    private const string EventPrefix = "DYNA_STAGE ";
    // Backpressure stays on the stdin reader, never on Godot's scene thread. Without a bound the
    // reader could drain an unlimited number of full chart strings while a long chart was adapting.
    private readonly BlockingCollection<string> _pending = new(4);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _outputLock = new();
    private StreamReader? _reader;
    private Thread? _readerThread;
    private volatile bool _stopping;
    internal Action<string>? InProcessOutput { get; init; }

    private volatile bool _inputEnded;
    public bool Ended => _inputEnded && _pending.Count == 0;
    // Every event carries the interaction boundary at which it was produced. The Shell can
    // discard stale authoring input even if its dispatcher delivers it after a sheet closed.
    public long WorkbenchEpoch { get; set; }
    internal long ViewRequest { get; set; }

    internal void SendStageViewReady(StageViewMode mode) => Emit("stageViewReady", writer =>
    {
        writer.WriteNumber("viewRequest", ViewRequest);
        writer.WriteString("mode", mode.ToString());
    });

    public void Start()
    {
        if (InProcessOutput is not null) return;
        _reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        _readerThread = new Thread(ReadLoop) { IsBackground = true, Name = "DynaEditorStdin" };
        _readerThread.Start();
    }

    public void Drain(Action<string, JsonElement> handle)
    {
        // One queue slice per frame. Never drain indefinitely while the background producer refills it.
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var count = 0; count < 12 && (count == 0 || System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds < 4) && _pending.TryTake(out var line); ++count)
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                if (!root.TryGetProperty("command", out var command) || command.ValueKind != JsonValueKind.String)
                {
                    SendError("missing string command");
                    continue;
                }
                handle(command.GetString()!, root);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                SendError(ex.Message);
            }
        }
    }

    public void SendReady(long hwnd, Vector2I size) => Emit("ready", writer =>
    {
        writer.WriteNumber("hwnd", hwnd);
        writer.WriteNumber("width", size.X);
        writer.WriteNumber("height", size.Y);
    });

    public void SendTimelineDuration(long revision, double seconds) => Emit("timelineDuration", writer =>
    {
        writer.WriteNumber("revision", revision);
        writer.WriteNumber("seconds", seconds);
    });

    public void SendTick(double second, double bar, bool playing, double playerSpeed, double playbackRate,
        long revision, long clockRequest, long rateRequest, bool frame, long? positionSeek = null) => Emit("tick", writer =>
        {
            writer.WriteNumber("revision", revision);
            writer.WriteNumber("clockRequest", clockRequest);
            writer.WriteNumber("rateRequest", rateRequest);
            if (positionSeek is { } id) writer.WriteNumber("positionSeek", id);
            writer.WriteBoolean("frame", frame);
            writer.WriteNumber("second", second);
            writer.WriteNumber("bar", bar);
            writer.WriteBoolean("playing", playing);
            writer.WriteNumber("playerSpeed", playerSpeed);
            writer.WriteNumber("playbackRate", playbackRate);
        });

    public void SendSelection(IReadOnlyList<string> ids, string primary, string parentId,
        IReadOnlyList<string> noteIds, EditorSelectionClock clock, string? nodeId = null) =>
        Emit("selection", writer =>
        {
            writer.WriteNumber("shellSelection", clock.Shell);
            writer.WriteNumber("stageSelection", clock.Stage);
            writer.WriteStartArray("ids");
            foreach (var id in ids) writer.WriteStringValue(id);
            writer.WriteEndArray();
            writer.WriteStartArray("noteIds");
            foreach (var id in noteIds) writer.WriteStringValue(id);
            writer.WriteEndArray();
            writer.WriteString("primary", primary);
            writer.WriteString("parentId", parentId);
            if (nodeId is not null) writer.WriteString("nodeId", nodeId);
        });

    public void SendPlacement(StagePlacementIntent intent) => Emit("place", intent.WriteFields);

    public void SendPathAdd(StagePathAddRequest request) => Emit("pathAdd", request.WriteFields);

    public void SendPathMove(StagePathMoveRequest request) => Emit("pathMove", writer =>
    {
        writer.WriteString("noteId", request.NoteId);
        if (request.NodeId is not null) writer.WriteString("nodeId", request.NodeId);
        writer.WriteNumber("startBar", request.StartBar);
        writer.WriteNumber("endBar", request.EndBar);
        writer.WriteNumber("startCenter", request.StartCenter);
        writer.WriteNumber("endCenter", request.EndCenter);
        writer.WriteNumber("positionStep", request.PositionStep);
        writer.WriteBoolean("snap", request.Snap);
        if (request.BarDelta is { } delta) writer.WriteString("barDelta", SignedBarText(delta));
        if (request.CenterDelta is { } center) writer.WriteNumber("centerDelta", center);
        if (request.EditRequest is { } edit) writer.WriteNumber("editRequest", edit);
    });

    public void SendNoteMove(StageNoteMoveRequest request) => Emit("noteMove", writer =>
    {
        writer.WriteString("noteId", request.NoteId);
        writer.WriteStartArray("noteIds");
        foreach (var id in request.NoteIds ?? [request.NoteId]) writer.WriteStringValue(id);
        writer.WriteEndArray();
        if (request.TranslatePath) writer.WriteBoolean("translatePath", true);
        writer.WriteNumber("startBar", request.StartBar);
        writer.WriteNumber("endBar", request.EndBar);
        writer.WriteNumber("startCenter", request.StartCenter);
        writer.WriteNumber("endCenter", request.EndCenter);
        writer.WriteNumber("positionStep", request.PositionStep);
        writer.WriteBoolean("snap", request.Snap);
        if (request.BarDelta is { } delta) writer.WriteString("barDelta", SignedBarText(delta));
        if (request.CenterDelta is { } center) writer.WriteNumber("centerDelta", center);
        if (request.EditRequest is { } edit) writer.WriteNumber("editRequest", edit);
    });

    public void SendNoteResize(StageNoteResizeRequest request) => Emit("noteResize", writer =>
    {
        writer.WriteString("noteId", request.NoteId);
        writer.WriteBoolean("moveStartEdge", request.MoveStartEdge);
        writer.WriteNumber("edge", request.Edge);
        writer.WriteNumber("widthStep", request.WidthStep);
        writer.WriteNumber("fixedEdge", request.FixedEdge);
        writer.WriteNumber("track", (int)request.Track);
        writer.WriteNumber("type", (int)request.Type);
        if (request.Center is { } center) writer.WriteNumber("center", center);
        if (request.Width is { } width) writer.WriteNumber("width", width);
        if (request.EditRequest is { } edit) writer.WriteNumber("editRequest", edit);
    });

    private static string SignedBarText(DynamiteUniverse.Shared.Chart.V2.ExactBarTime delta) =>
        delta.IsNonNegative ? ExactBarTimeText.Format(delta) :
            "-" + ExactBarTimeText.Format(DynamiteUniverse.Shared.Chart.V2.ExactBarTime.Zero - delta);

    // Set only when Load has installed the chart; never label old pixels with a requested target.
    public JsonElement? DocumentTarget { get; set; }
    public long BaseRevision { get; set; } = -1;
    public long LoadRevision { get; set; } = -1;
    public void SendKey(Key key, bool ctrl, bool shift, bool alt, bool pressed = true, bool echo = false) => Emit("key", writer =>
    {
        writer.WriteString("key", key.ToString());
        writer.WriteBoolean("pressed", pressed);
        writer.WriteBoolean("echo", echo);
        writer.WriteNumber("loadRevision", LoadRevision);
        writer.WriteBoolean("ctrl", ctrl);
        writer.WriteBoolean("shift", shift);
        writer.WriteBoolean("alt", alt);
    });

    public void SendAudioSnapshot(long requestId, double second, double audioSecond,
        bool playing, bool paused, bool panSuspended, int loads, int restarts, string? audioSha256) => Emit("audioSnapshot", writer =>
        {
            writer.WriteNumber("requestId", requestId);
            writer.WriteNumber("second", second);
            writer.WriteNumber("audioSecond", audioSecond);
            writer.WriteBoolean("audioPlaying", playing);
            writer.WriteBoolean("audioPaused", paused);
            writer.WriteBoolean("panSuspended", panSuspended);
            writer.WriteString("audioSha256", audioSha256);
            writer.WriteNumber("audioLoads", loads);
            writer.WriteNumber("audioRestarts", restarts);
        });

    internal void SendGuide(double? bar) => Emit("stageGuide", writer =>
    {
        if (bar is { } beat) writer.WriteNumber("bar", beat);
        else writer.WriteNull("bar");
    });

    public void SendContextAction(string kind, string value) => Emit("contextAction", writer =>
    {
        writer.WriteString("kind", kind);
        writer.WriteString("value", value);
    });

    public void SendInput(string detail) => Emit("input", writer => writer.WriteString("detail", detail));
    public void SendError(string message) => Emit("error", writer => writer.WriteString("message", message));
    internal void RequestSnapshot(long revision) => Emit("snapshotRequired", writer => writer.WriteNumber("revision", revision));

    public void Dispose()
    {
        _stopping = true;
        _shutdown.Cancel();
        try { _reader?.Dispose(); }
        catch (Exception) { }
        _reader = null;
        _readerThread = null;
    }

    private void ReadLoop()
    {
        try
        {
            while (!_stopping)
            {
                var line = _reader?.ReadLine();
                if (line is null) break;
                _pending.Add(line, _shutdown.Token);
            }
        }
        catch (Exception) { }
        _inputEnded = !_stopping;
    }

    private void Emit(string name, Action<Utf8JsonWriter> body)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteString("event", name);
            writer.WriteNumber("workbenchEpoch", WorkbenchEpoch);
            // Frame ticks already carry their own revision. Stamp every authoring route,
            // including keyboard shortcuts that may mutate the document or its history.
            if (name is "selection" or "place" or "pathAdd" or "pathMove" or "noteMove" or "noteResize" or "key" or "contextAction" or "stageGuide")
            {
                if (DocumentTarget is { } target) { writer.WritePropertyName("target"); target.WriteTo(writer); }
                writer.WriteNumber("baseRevision", BaseRevision);
                writer.WriteNumber("viewRequest", ViewRequest);
            }
            body(writer);
            writer.WriteEndObject();
        }
        var line = EventPrefix + Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
        if (InProcessOutput is { } receive) { receive(line); return; }
        lock (_outputLock)
        {
            Console.Out.Write(line);
            Console.Out.Flush();
        }
    }
}
