using System.Globalization;
using Godot;
using DynamiteUniverse.Ui;

namespace DynamiteUniverse.Editor;

/// <summary>Playback HUD anchored to the viewport, independent of chart transforms.</summary>
internal sealed partial class EditorStageClockReadout : Control
{
    private const double ScientificTimeThreshold = 1_000_000_000;
    private const double ScientificBarThreshold = 1_000_000_000;
    private string _time = " 00:00.000", _bar = " 0.0000";
    private string _playerSpeed = "1.0×", _playbackRate = "1.0×";
    private string _timeLabel = "TIME", _barLabel = "BAR";
    private string _playerSpeedLabel = "HISPEED", _playbackRateLabel = "RATE";
    internal bool Authored { get; set; }
    internal (string Time, string Bar) Text => (_time, _bar);
    internal (string PlayerSpeed, string PlaybackRate) Rates => (_playerSpeed, _playbackRate);

    internal EditorStageClockReadout()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    internal void Sample(double second, double bar) => Sample(second, bar, 1, 1);

    internal void Sample(double second, double bar, double playerSpeed, double playbackRate)
    {
        var nextTime = FormatTime(second);
        var nextBar = FormatBar(bar);
        var nextPlayerSpeed = FormatRate(playerSpeed);
        var nextPlaybackRate = FormatRate(playbackRate);
        if (nextTime == _time && nextBar == _bar && nextPlayerSpeed == _playerSpeed && nextPlaybackRate == _playbackRate) return;
        _time = nextTime;
        _bar = nextBar;
        _playerSpeed = nextPlayerSpeed;
        _playbackRate = nextPlaybackRate;
        QueueRedraw();
    }

    internal void SetText(IReadOnlyDictionary<string, string> text)
    {
        _timeLabel = text.GetValueOrDefault("stageTime", "TIME");
        _barLabel = text.GetValueOrDefault("stageBar", "BAR");
        _playerSpeedLabel = text.GetValueOrDefault("stagePlayerSpeed", "HISPEED");
        _playbackRateLabel = text.GetValueOrDefault("stagePlaybackRate", "RATE");
        QueueRedraw();
    }

    private static string FormatTime(double second)
    {
        if (!double.IsFinite(second)) return "—";
        var milliseconds = Math.Round(Math.Abs(second) * 1_000, MidpointRounding.AwayFromZero);
        var sign = second < 0 && milliseconds > 0 ? "-" : " ";
        if (Math.Abs(second) >= ScientificTimeThreshold)
            return (second < 0 ? "-" : " ") + Math.Abs(second).ToString("0.###E+0", CultureInfo.InvariantCulture) + " s";
        return FormattableString.Invariant($"{sign}{Math.Floor(milliseconds / 60_000):00}:{Math.Floor(milliseconds / 1_000) % 60:00}.{milliseconds % 1_000:000}");
    }

    private static string FormatBar(double bar)
    {
        if (!double.IsFinite(bar)) return "—";
        var absolute = Math.Abs(bar);
        var rounded = Math.Round(absolute, 4, MidpointRounding.AwayFromZero);
        var sign = bar < 0 && rounded > 0 ? "-" : " ";
        if (absolute >= ScientificBarThreshold)
            return (bar < 0 ? "-" : " ") + absolute.ToString("0.###E+0", CultureInfo.InvariantCulture);
        return sign + rounded.ToString("0.0000", CultureInfo.InvariantCulture);
    }

    private static string FormatRate(double value)
    {
        if (!double.IsFinite(value)) return "—";
        if (Math.Abs(value) >= ScientificBarThreshold)
            return value.ToString("0.###E+0", CultureInfo.InvariantCulture) + "×";
        return value.ToString("0.0", CultureInfo.InvariantCulture) + "×";
    }

    private const int ValueSize = 24;
    private const int LabelSize = 19;
    private const float LabelGap = 8;

    private static float LabelWidth(string label) => UiFonts.Tech.GetStringSize(label, fontSize: LabelSize).X;
    private static float ValueWidth(string value) => UiFonts.TechBold.GetStringSize(value, fontSize: ValueSize).X;

    private void DrawMetric(string label, string value, float labelStart, float baseline, Color color)
    {
        DrawString(UiFonts.TechBold, new(labelStart - LabelGap - ValueWidth(value), baseline), value,
            modulate: color, fontSize: ValueSize);
        DrawString(UiFonts.Tech, new(labelStart, baseline), label, modulate: UiFonts.Dim, fontSize: LabelSize);
    }

    public override void _Draw()
    {
        if (Size.X <= 0 || Size.Y <= 0) return;
        var time = _time.Trim();
        var bar = _bar.Trim();
        var timeLabelStart = Size.X - 24 - Math.Max(LabelWidth(_timeLabel), LabelWidth(_barLabel));
        if (Authored)
        {
            DrawMetric(_barLabel, bar, timeLabelStart, Size.Y - 21, UiFonts.Cyan);
            var timeStart = timeLabelStart - LabelGap - ValueWidth(bar) - 48 - LabelWidth(_timeLabel);
            DrawMetric(_timeLabel, time, timeStart, Size.Y - 21, UiFonts.Text);
            return;
        }
        var leftmostTimeValue = timeLabelStart - LabelGap - Math.Max(ValueWidth(time), ValueWidth(bar));
        var ratesRight = Math.Min(Size.X * .82f, leftmostTimeValue - 36);
        var rateLabelStart = ratesRight - Math.Max(LabelWidth(_playbackRateLabel), LabelWidth(_playerSpeedLabel));
        var top = Size.Y - 57;
        var bottom = Size.Y - 29;
        DrawMetric(_playbackRateLabel, _playbackRate, rateLabelStart, top, UiFonts.Text);
        DrawMetric(_playerSpeedLabel, _playerSpeed, rateLabelStart, bottom, UiFonts.Text);
        DrawMetric(_timeLabel, time, timeLabelStart, top, UiFonts.Text);
        DrawMetric(_barLabel, bar, timeLabelStart, bottom, UiFonts.Cyan);
    }
}
