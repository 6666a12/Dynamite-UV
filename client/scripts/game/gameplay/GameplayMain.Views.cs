using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Ui;

namespace DynamiteUniverse.Game;

public partial class GameplayMain
{
    private GameplayNoteRenderer _noteRenderer = null!;
    private void ResolveNoteView(JudgeUnit unit, JudgeGrade grade,
        bool emitEffect = true, HitTiming timing = HitTiming.Exact, double? geometrySecond = null) =>
        _noteRenderer.ResolveNoteView(unit.NoteId, unit.Category, grade, emitEffect, timing, geometrySecond);

    // Only a contact judged against a timestamp has a measured delta. Automatic tail
    // settlements, expired notes, mines and AUTO must never acquire an invented offset.
    private static string GradeText(JudgeResult result)
    {
        var title = GradeText(result.Grade, result.Timing);
        if (!MenuRuntime.Current.Pref.TimingFeedback || !double.IsFinite(result.DeltaSec) ||
           result.Timing == HitTiming.Exact || result.Grade is not (JudgeGrade.Great or JudgeGrade.Good)) return title;
        int ms = (int)Math.Round(result.DeltaSec * 1000, MidpointRounding.AwayFromZero);
        if (ms == 0) return title;
        return title + "\n" + (ms > 0 ? "LATE   +" : "EARLY   ") + ms + " ms";
    }
    private static string GradeText(JudgeGrade grade, HitTiming timing) => grade switch
    {
        JudgeGrade.Perfect => "PERFECT",
        JudgeGrade.Great => "GREAT",
        JudgeGrade.Good => "GOOD",
        _ => "MISS"
    };
    internal bool AllowMenuPause => _playbackStarted && !_finished && !_pause.IsPaused;
    internal bool PlayingStage => _playbackStarted && !_finished;
    internal bool FrozenStage => _pause.IsPaused || !PlayingStage;
    internal double MediaReached => _endCondition?.MediaSeconds ?? 0;
    internal double TrackDuration => _playback.AudioDurationSeconds > 0 ? _playback.AudioDurationSeconds : _progressEnd;
    internal int ActiveCombo => _engine?.Combo ?? 0;
    internal bool Demonstration => _auto;
    internal void MountHudFeedback()
    {
        _hudRoot.AddChild(new GameplayHudFeedback { Stage = this, Name = "GameplayHudFeedback", ZIndex = 6 });
        _noteRoot.ChildEnteredTree += GameplayHudFeedback.AdaptFlash;
    }
}
