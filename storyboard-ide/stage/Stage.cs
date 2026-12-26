using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Godot;
using StoryboardIde.Stage;

public partial class Stage : Node2D
{
    private sealed record Command(Playback? State, Snapshot? Load, string? Capture, Placement? Bounds,
        int Resize = 0, bool Park = false, bool Surface = false, bool Png = false, bool Monitor = false, bool Picking = false);
    private static readonly Stream Output = Console.OpenStandardOutput();
    private readonly BlockingCollection<Command> _queue = new(2);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private StageWindow? _window;
    private GamePreview? _preview;
    private string? _captures;
    private bool _capturing;
    private Command? _pending;
    private bool _monitor, _picking;
    private Playback? _dragFrame;
    private volatile string? _failure;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        if (args is ["--check", var directory]) _captures = directory;
        if (args is ["--embed", var handle])
        {
            try { _window = new(long.Parse(handle)); }
            catch (Exception ex) { Send(new { error = ex.Message }); GetTree().Quit(1); return; }
        }
        new Thread(Read) { IsBackground = true, Name = "StudioInput" }.Start();
        Send(new { ready = true });
    }

    // Keep image payloads out of Godot's persistent log.
    private static void Send(object value)
    {
        Output.Write(Encoding.UTF8.GetBytes("STUDIO_STAGE " + JsonSerializer.Serialize(value, Json) + "\n"));
        Output.Flush();
    }

    private void Read()
    {
        try
        {
            using var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            while (reader.ReadLine() is { } line) _queue.Add(JsonSerializer.Deserialize<Command>(line, Json)!);
        }
        catch (Exception ex) { _failure = ex.Message; }
        finally { _queue.CompleteAdding(); }
    }

    public override void _Process(double delta)
    {
        if (_capturing) return;
        if (_pending != null)
        {
            try
            {
                if (!_preview!.PollVideo()) return;
                var pending = _pending;
                _pending = null;
                Present(pending, pending.State!);
            }
            catch (Exception ex) { _pending = null; Send(new { error = ex.Message }); }
            return;
        }
        if (_queue.IsCompleted)
        {
            if (_failure != null) Send(new { error = _failure });
            GetTree().Quit(_failure == null ? 0 : 1);
            return;
        }
        if (!_queue.TryTake(out var command)) return;
        try
        {
            if (command.State is not { } state)
            {
                _window?.Place(null);
                _preview?.Hide();
                Send(new { hidden = true, visible = _window?.Visible });
                return;
            }
            if (command.Load is { } load)
            {
                if (load.SceneId != state.SceneId) throw new InvalidDataException("Stale scene");
                var next = new GamePreview(this, load, state.Mirror);
                try { next.Draw(state); }
                catch { next.Dispose(); throw; }
                _preview?.Dispose();
                _preview = next;
            }
            else (_preview ?? throw new InvalidDataException("Missing snapshot")).Draw(state);
            if (!_preview.PollVideo()) { _pending = command; return; }
            Present(command, state);
        }
        catch (Exception ex) { Send(new { error = ex.Message }); }
    }

    private void Present(Command command, Playback state)
    {
        _monitor = command.Monitor;
        _picking = command.Picking;
        if (_window != null && command.Bounds is { } bounds)
        {
            if (command.Surface || command.Png)
            {
                var size = command.Png ? new Placement(0,0,1920,1080) : new Placement(0,0,1280,720);
                bool changed = !_window.Parked || DisplayServer.WindowGetSize().X != size.Width;
                _window.ParkAtSize(size);
                CaptureDragFrame(state, 0, command.Png, changed ? 3 : 1);
                return;
            }
            if (command.Resize > 0)
            {
                if (command.Park && !_window.Parked)
                {
                    _window.Park(bounds);
                    // Release layout immediately. Don't wait for the next GPU readback.
                    Reply(state, command.Resize);
                }
                else if (!command.Park || state != _dragFrame) CaptureDragFrame(state, command.Resize);
                else Reply(state, command.Resize);
                return;
            }
            if (_window.Parked)
            {
                Restore(state, bounds);
                return;
            }
            _window.Place(bounds);
        }
        if (_captures != null && command.Capture is { } name) Capture(name, state);
        else Reply(state);
    }

    private async void Capture(string name, Playback state)
    {
        _capturing = true;
        try
        {
            if (!name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) throw new ArgumentException("Invalid capture");
            for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng(Path.Combine(_captures!, name + ".png")) != Error.Ok)
                throw new IOException("Capture failed");
            Reply(state);
        }
        catch (Exception ex) { Send(new { error = ex.Message }); }
        finally { _capturing = false; }
    }

    private async void CaptureDragFrame(Playback state, int resize, bool png = false, int frames = 1)
    {
        _capturing = true;
        try
        {
            for (int i = 0; i < frames; i++)
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (png)
            {
                if (image.GetSize() != new Vector2I(1920,1080)) throw new IOException("Invalid PNG dimensions");
                Reply(state, png: image.SavePngToBuffer());
                return;
            }
            if (image.GetWidth() > 1280)
                image.Resize(1280, 720, Image.Interpolation.Bilinear);
            var jpeg = image.SaveJpgToBuffer(.94f);
            if (jpeg.Length == 0) throw new IOException("Empty drag frame");
            _dragFrame = state;
            Reply(state, resize, jpeg);
        }
        catch (Exception ex) { Send(new { error = ex.Message }); }
        finally { _capturing = false; }
    }

    private async void Restore(Playback state, Placement bounds)
    {
        _capturing = true;
        try
        {
            _window!.ParkAtSize(bounds);
            // Wait for the resize to reach the swap chain before revealing the child.
            for (int i = 0; i < 2; i++)
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            _window.Place(bounds);
            Reply(state);
        }
        catch (Exception ex) { Send(new { error = ex.Message }); }
        finally { _capturing = false; }
    }

    private void Reply(Playback state, int resize = 0, byte[]? jpeg = null, byte[]? png = null) => Send(new
    {
        state.SceneId, state.Mode, state.Time, notes = _preview!.NoteCount, _preview.Combo,
        attached = _window?.Attached, visible = _window?.Visible, size = DisplayServer.WindowGetSize().ToString(),
        resize, parked = _window?.Parked, jpeg, png, _preview.VideoFrame, _preview.VideoError,
        masks = _picking && resize == 0 && jpeg != null ? _preview.PickMasks() : null,
        metrics = !_monitor ? null : new {
            fps = Engine.GetFramesPerSecond(),
            ms = Godot.Performance.GetMonitor(Godot.Performance.Monitor.TimeProcess) * 1000,
            objects = _preview.ActiveCount,
            bytes = Godot.Performance.GetMonitor(Godot.Performance.Monitor.RenderTextureMemUsed)
        }
    });
    public override void _ExitTree() => _preview?.Dispose();
}
