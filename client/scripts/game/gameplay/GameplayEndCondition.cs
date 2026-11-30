namespace DynamiteUniverse.Game;

/// <summary>Gameplay owns the transport after the recording ends. The media timeline remains
/// uncalibrated for visual cues; the judge timeline keeps the same user offset through the tail.</summary>
public sealed class GameplayEndCondition
{
    public const double MaxStepSeconds = 0.5;
    public const double ChartGraceSeconds = 2;

    private readonly double _chartEndTime;
    private readonly bool _audioEndObservable;
    private readonly double _audioLength;
    private readonly double _storyboardEnd;
    private bool _observed;

    public GameplayEndCondition(double chartEndTime, bool audioEndObservable,
        double audioLength = 0, double storyboardEnd = 0)
    {
        if (!double.IsFinite(chartEndTime)) throw new ArgumentOutOfRangeException(nameof(chartEndTime));
        _chartEndTime = chartEndTime;
        _audioEndObservable = audioEndObservable;
        _audioLength = double.IsFinite(audioLength) && audioLength > 0 ? audioLength : 0;
        _storyboardEnd = double.IsFinite(storyboardEnd) && storyboardEnd > 0 ? storyboardEnd : 0;
    }

    public bool ChartEndReached { get; private set; }
    public bool AudioEnded { get; private set; }
    public bool StoryboardEnded { get; private set; }
    public bool ShouldFinish => ChartEndReached && (!_audioEndObservable || AudioEnded) && StoryboardEnded;
    public double MediaSeconds { get; private set; }
    public double EffectiveSeconds { get; private set; }

    // Called only for an advancing, unpaused frame, BEFORE any input flush or judgement.
    // Check ShouldFinish only after the frame has run the normal Tap/Hold/Mixer pipeline.
    public void Observe(double mediaSeconds, double judgeSeconds, bool audioEnded, double delta)
    {
        var offset = double.IsFinite(mediaSeconds) && double.IsFinite(judgeSeconds) ? judgeSeconds - mediaSeconds : 0;
        if (_audioEndObservable && audioEnded && !AudioEnded)
        {
            AudioEnded = true;
            // Godot may reset the position at EOF. Never rewind or pretend that more than
            // the actual recording (or the last known sample, for a missing stream) elapsed.
            MediaSeconds = Math.Max(_audioLength, _observed ? MediaSeconds : 0);
            if (double.IsFinite(mediaSeconds)) MediaSeconds = Math.Max(MediaSeconds, mediaSeconds);
        }
        else if (AudioEnded)
        {
            if (double.IsFinite(delta) && delta > 0) MediaSeconds += Math.Min(delta, MaxStepSeconds);
        }
        else if (double.IsFinite(mediaSeconds))
        {
            MediaSeconds = _observed ? Math.Max(MediaSeconds, mediaSeconds) : mediaSeconds;
        }
        _observed = true;
        EffectiveSeconds = !AudioEnded && double.IsFinite(judgeSeconds) && mediaSeconds == MediaSeconds
            ? judgeSeconds : MediaSeconds + offset;
        ChartEndReached |= EffectiveSeconds >= _chartEndTime;
        StoryboardEnded |= _storyboardEnd <= 0 || MediaSeconds >= _storyboardEnd;
    }

    // During the silent tail the player position has stopped. Inputs use the latest
    // frame value rather than being timestamped back at the end of the recording.
    public double InputSeconds(double sampledJudgeSeconds) =>
        AudioEnded ? EffectiveSeconds : !_observed || !double.IsFinite(sampledJudgeSeconds)
            ? sampledJudgeSeconds : Math.Max(EffectiveSeconds, sampledJudgeSeconds);

    public void ResetForSeek()
    {
        _observed = ChartEndReached = AudioEnded = StoryboardEnded = false;
        MediaSeconds = EffectiveSeconds = 0;
    }
}
