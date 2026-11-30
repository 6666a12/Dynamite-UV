using Godot;
using DynamiteUniverse.Audio;

namespace DynamiteUniverse.Game;

/// <summary>Owns the Godot player plus SongClock without changing clock policy or pause semantics.</summary>
internal sealed class SongPlayback
{
    private readonly AudioStreamPlayer _player;
    private bool _ended;

    public SongPlayback(Node parent, LoadedChart chart, double userOffsetMs,
        V2IntegrationVerification? verification)
    {
        _player = new AudioStreamPlayer
        {
            Stream = Video.VideoCaptureAudio.Load(chart),
            Bus = "Music",
        };
        parent.AddChild(_player);

        Clock = new SongClock();
        if (verification is { FixedClockEnabled: true } fixedVerification)
            Clock.EnableFixedFrameClock(fixedVerification.FixedFps);
        else if (Video.VideoCaptureInvocation.Active)
            Clock.EnableMovieClock(Video.VideoCaptureInvocation.FramesPerSecond);
        else if (OS.HasFeature("editor") && OS.HasFeature("movie") &&
            Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--chart-capture-prototype"))
            Clock.EnableMovieClock();
        Clock.Attach(_player);
        Clock.UserOffsetMs = Clock.MovieClockEnabled ? 0 : userOffsetMs;
        parent.AddChild(Clock);
    }

    public SongClock Clock { get; }

    /// <summary>真音频时钟才可能观察到"流播完"；固定帧/headless 回退时钟没有这个信号。</summary>
    public bool TracksNaturalEnd => !Clock.FixedFrameEnabled && !Clock.ManualFallback;

    public bool HasNaturallyEnded => _ended || (TracksNaturalEnd && Clock.IsPlaying && !_player.Playing);
    public bool IsAudioPlaying => _player.Playing;
    public double AudioDurationSeconds => _player.Stream?.GetLength() ?? 0;

    public void Play(double startSecond)
    {
        _ended = false;
        Clock.Play(startSecond);
    }

    public void Pause()
    {
        _ended = HasNaturallyEnded;
        Clock.Pause();
    }

    public void Resume()
    {
        if (!_ended) Clock.Resume();
    }

    public void Seek(double second)
    {
        var resumeTail = _ended && !Clock.IsPlaying;
        _ended = false;
        if (resumeTail) Clock.Play(second);
        else Clock.Seek(second);
    }
    public void AdvanceFrame(double delta)
    {
        Clock.AdvanceFixedFrame();
        Clock.AdvanceMovieFrame(delta);
    }
    public double GetSongTime() => Clock.GetSongTime();
}
