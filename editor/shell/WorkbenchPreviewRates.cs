using System.Text.Json;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Steps start from the last local intent. The stage's rate watermark is independent
/// of the position clock, so an older rate sample need not suppress a valid playback position.</summary>
internal sealed class WorkbenchPreviewRates
{
    private sealed class Rate(double minimum)
    {
        internal double Value { get; private set; } = 1;
        private long _requested;

        internal void Step(int direction, long request, Func<double, long, bool> send)
        {
            Value = Math.Clamp(Math.Round((Value + direction * .1) * 10) / 10, minimum, 2);
            if (send(Value, request)) _requested = request;
        }

        internal bool Accept(JsonElement data, string property, long applied)
        {
            if (applied < _requested || !data.TryGetProperty(property, out var field) ||
                field.ValueKind != JsonValueKind.Number || !field.TryGetDouble(out var value) ||
                !double.IsFinite(value) || value < minimum || value > 2 || value == Value) return false;
            Value = value;
            return true;
        }

        internal void ForgetRequest() => _requested = 0;
    }

    private readonly Rate _speed = new(.1), _music = new(.2);
    private long _issued;
    private long? _applied;
    internal double PlayerSpeed => _speed.Value;
    internal double PlaybackRate => _music.Value;

    internal void ChangePlayerSpeed(int direction, Func<double, long, bool> send) => _speed.Step(direction, ++_issued, send);
    internal void ChangePlaybackRate(int direction, Func<double, long, bool> send) => _music.Step(direction, ++_issued, send);

    internal bool Accept(JsonElement data)
    {
        long applied = 0;
        if (data.TryGetProperty("rateRequest", out var field))
        {
            if (field.ValueKind != JsonValueKind.Number || !field.TryGetInt64(out applied) ||
                applied < (_applied ?? 0) || applied > _issued) return false;
            _applied = applied;
        }
        else if (_applied.HasValue) return false;

        // Legacy stage: there is no receipt identifying which rate intent produced a tick.
        // Only Shell writes these settings, so keep its last step for a locally edited rate.
        bool speedChanged = _speed.Accept(data, "playerSpeed", applied);
        bool musicChanged = _music.Accept(data, "playbackRate", applied);
        return speedChanged || musicChanged;
    }

    internal void StageStopped()
    {
        // Keep the outgoing sequence monotone across retries: a command may already be
        // queued on the new pipe before its ready message reaches the workbench.
        _applied = null;
        _speed.ForgetRequest(); _music.ForgetRequest();
    }
}
