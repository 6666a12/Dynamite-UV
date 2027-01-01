using Godot;
using DynamiteUniverse.Video;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Game;
namespace DynamiteUniverse.Ui;

internal sealed class Audition : IDisposable
{
    private sealed record Snapshot(LoadedChart Data, AudioStream? Audio);
    private readonly AudioStreamPlayer _player;
    private readonly SongDetailRequest<Snapshot> _request = new();
    private readonly Action<Task> _watch;
    private readonly LibraryVisit _session;
    private readonly Func<ChartPack, ChartDiff, LoadedChart?> _preload;
    private readonly Action<ChartPack, ChartDiff, LoadedChart> _remember;
    private ChartPack? _p;
    private ChartDiff? _d;
    private Snapshot? _prepared;
    private float _gain, _delay, _start, _duration, _pausedAt;
    private bool _active, _ending;
    public string Problem { get; private set; } = "";
    internal ulong? CaptureStartFrame { get; private set; }
    public float Elapsed => CaptureStartFrame is { } frame
        ? Math.Min(_duration, (Engine.GetProcessFrames() - frame) / (float)VideoCaptureInvocation.FramesPerSecond)
        : !_active ? (_ending ? _duration : 0) :
        Math.Clamp(_player.StreamPaused ? _pausedAt : _player.GetPlaybackPosition() - _start, 0, _duration);
    public float Length => _duration;
    public bool SoundReady => _prepared?.Audio != null;
    public bool Playing => _active && !_player.StreamPaused;
    public float Progress => _duration > 0 ? Elapsed / _duration : 0;
    public bool IsLoading => _d != null && _prepared == null && Problem == "";
    public Audition(Node owner, LibraryVisit session, Action<Task> watch,
        Func<ChartPack, ChartDiff, LoadedChart?> preload, Action<ChartPack, ChartDiff, LoadedChart> remember)
    {
        _preload = preload;
        _remember = remember;
        _session = session; _watch = watch;
        _player = new AudioStreamPlayer { Name = "TrackPreview", Bus = "Music", VolumeDb = -80 };
        owner.AddChild(_player);
    }
    public LoadedChart? Valid(ChartPack? p, ChartDiff? d) => p == _p && d == _d && SoundReady ? _prepared?.Data : null;
    public void Choose(ChartPack? p, ChartDiff? d)
    {
        int generation = _request.Begin();
        bool sameClip = p != null && ReferenceEquals(p, _p) && d != null && _d != null &&
            (d.Audio ?? p.Audio) == (_d.Audio ?? p.Audio) && p.PreviewFor(d) == p.PreviewFor(_d);
        if (!sameClip) { _active = false; _ending = false; _duration = 0; }
        _prepared = null; _p = p; _d = d;
        Problem = ""; _delay = sameClip && _active ? 0 : .238f;
        if (p == null || d == null) return;
        var cached = _preload(p, d);
        if (VideoCaptureInvocation.Active)
        {
            // Capture preflight has validated and pinned the exact selection. No worker timing
            // or automatic preview can affect the first recorded frame.
            var data = cached ?? throw new InvalidDataException("Missing preflighted recording.");
            _prepared = new(data, VideoCaptureAudio.Load(data));
            return;
        }
        _watch(_request.Start(new(generation, p.LibraryId, d.ChartId), () =>
        {
            var data = cached ?? p.LoadChart(d);
            return new(data, data.DecodedAudio ?? Res.LoadAudio(data.ResolvedAudioPath));
        }));
    }
    internal void BeginCapturePreview()
    {
        if (!VideoCaptureInvocation.Active || _p == null || _d == null ||
            _prepared?.Audio is not { } audio || _p.PreviewFor(_d) is not { } preview ||
            !VideoCaptureTiming.HasPlayableStart(preview.StartSec, audio.GetLength()))
            throw new InvalidDataException("Invalid recording preview.");
        _start = (float)preview.StartSec;
        _duration = (float)Math.Min(preview.DurationSec, audio.GetLength() - preview.StartSec);
        _player.Stream = audio;
        _player.VolumeDb = 0;
        _player.Play(_start);
        _active = true;
        CaptureStartFrame = Engine.GetProcessFrames();
    }

    public void Step(float delta, bool loop, LibraryList library)
    {
        if (VideoCaptureInvocation.Active) return;
        if (!_active && _player.Stream != null)
        {
            _gain = Math.Max(0, _gain - delta / .13f);
            _player.VolumeDb = Mathf.LinearToDb(Math.Max(.0001f, _gain));
            if (_gain == 0) { _player.Stop(); _player.Stream = null; }
        }
        _delay -= delta;
        if (_p == null || _d == null) return;
        if (_request.TryTakeCompleted(out var result) && _request.IsCurrent(result.Key, _p.LibraryId, _d.ChartId))
        {
            if (result.Value is not { } snap)
            {
                _active = false; _duration = 0;
                Problem = result.Error is V2DiagnosticException problem
                    ? problem.JsonPointer + "   " + problem.Reason
                    : (result.Error?.Message ?? "谱面无法读取").Replace(_p.DirPath + "/", "");
                return;
            }
            _prepared = snap;
            library.Note(_d, snap.Data); _remember(_p, _d, snap.Data);
            if (snap.Audio == null) { _active = false; _duration = 0; Problem = "无法解码音频　" + _d.File; return; }
            // Keep the transport when two real chart loads resolve to the same recording and preview.
            if (_active && _player.Stream != snap.Audio) { _active = false; _delay = .13f; }
            var preview = _p.PreviewFor(_d);
            var total = (float)snap.Audio.GetLength();
            _start = (float)(preview?.StartSec ?? 0);
            if (_start < 0 || _start >= total || !float.IsFinite(_start)) _start = 0;
            _duration = (float)(preview?.DurationSec ?? 30);
            if (!float.IsFinite(_duration) || _duration <= 0) _duration = 30;
            if (total > 0) _duration = Math.Min(total - _start, _duration);
        }
        if (_session.MutedByUser || _delay > 0 || _ending || !_active && !SoundReady) return;
        if (!_active) { Start(); return; }
        if (_player.StreamPaused) return;
        if (Elapsed >= Length || !_player.Playing)
        {
            _player.Stop(); _active = false; _ending = !loop; return;
        }
        _gain = Math.Min(Math.Min(1, _gain + delta / .185f), Math.Max(0, (Length - Elapsed) / .12f));
        _player.VolumeDb = Mathf.LinearToDb(Math.Max(.0001f, _gain));
    }
    private void Start()
    {
        _gain = 0; _ending = false; _active = true;
        _player.Stream = _prepared!.Audio; _player.StreamPaused = false;
        _player.VolumeDb = -80; _player.Play(_start);
    }
    public void Toggle()
    {
        if (!SoundReady && !_active) return;
        if (_active)
        {
            // The mixer can finish its current buffer after the pause was accepted.
            if (!_player.StreamPaused) _pausedAt = Elapsed;
            _player.StreamPaused = !_player.StreamPaused;
            _session.MutedByUser = _player.StreamPaused;
        }
        else
        {
            _session.MutedByUser = false; Start();
        }
    }
    public void Stop()
    {
        CaptureStartFrame = null;
        _player.Stop(); _player.Stream = null; _active = false; _ending = true;
    }
    public void Dispose() { _request.Dispose(); Stop(); }
}
