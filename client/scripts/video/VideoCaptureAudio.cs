using DynamiteUniverse.Game;
using Godot;

namespace DynamiteUniverse.Video;

/// <summary>The dedicated worker plays the resolved track once without modifying the game audio cache.</summary>
internal static class VideoCaptureAudio
{
    private static AudioStreamWav? _original;
    private static AudioStreamWav? _unlooped;

    internal static AudioStream? Load(LoadedChart chart) => chart.DecodedAudio is { } stream
        ? ForPlayback(stream) : Load(chart.ResolvedAudioPath);

    internal static AudioStream? Load(string path) => ForPlayback(Res.LoadAudio(path));

    internal static AudioStream? ForPlayback(AudioStream? stream)
    {
        if (!VideoCaptureInvocation.Active ||
            stream is not AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled } wav)
            return stream;
        if (_unlooped is not null && ReferenceEquals(wav, _original)) return _unlooped;

        // A strict WAV may carry a smpl loop. The gameplay natural-end flag must still fire.
        var copy = (AudioStreamWav)wav.Duplicate();
        copy.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
        _original = wav;
        return _unlooped = copy;
    }
}
