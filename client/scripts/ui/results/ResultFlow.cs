using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Score;

namespace DynamiteUniverse.Ui;

internal sealed record ResultScreenData(GameplayRunContext Track, ScoreRecord Score,
    int TotalUnits, int? PreviousBest, bool NewRecord, bool Auto,
    bool Hardcore, bool Bleed, bool Mirror, Texture2D? Cover, ResultOutcomeKind Outcome,
    Network.PlayUpload? Upload = null)
{
    public double Reached { get; init; }
    public double Duration { get; init; }
    public bool Failure => Outcome == ResultOutcomeKind.StageFailure;
    public ResultOutcomeKind Badge => ResultOutcome.BadgeOf(Outcome);
    public bool Special => NewRecord || Outcome is not (ResultOutcomeKind.None or ResultOutcomeKind.TrackComplete);
    public int Judged => Score.Perfect + Score.Great + Score.Good + Score.Miss;
    public string Mode => (Hardcore ? "Hardcore" : "Standard") + (Bleed ? " · BLEED" : "") + (Mirror ? " · Mirror" : "");
    public string OutcomeText => Auto ? "AUTO · 自动演示 · 不计成绩" : Failure ? "挑战失败" : Badge switch
    {
        ResultOutcomeKind.AllPerfect => "ALL PERFECT",
        ResultOutcomeKind.FullCombo => "FULL COMBO",
        _ => "演奏完成"
    };
    public Color Accent => Auto ? Ink.Cyan : Failure ? Ink.Warning : Badge == ResultOutcomeKind.AllPerfect ? Ink.Gold :
        Badge == ResultOutcomeKind.FullCombo ? Ink.Cyan : Ink.White;
    public int Count(int n) => n switch { 0 => Score.Perfect, 1 => Score.Great, 2 => Score.Good, _ => Score.Miss };
    public static string Clock(double s) => !double.IsFinite(s) || s < 0 ? "—" : $"{(int)s / 60:00}:{(int)s % 60:00}";
}

// GameplayMain computes and persists the score before handing its immutable display data here.
internal sealed class ResultFlow
{
    private readonly Func<UiMotionProfile> _motion;
    private readonly ResultOutcomePrelude _prelude = new();
    private readonly ResultScreen _screen = new() { Name = "ResultV2", Visible = false, ZIndex = 100 };
    private readonly ResultRunSequence _sequence = new();
    internal bool PreludeVisible => _prelude.IsVisibleInTree();
    internal bool RevealComplete => _screen.RevealComplete;
    internal ResultFlow(Node host, Func<UiMotionProfile> motion)
    {
        _motion = motion;
        host.AddChild(_screen); host.AddChild(_prelude);
    }
    internal void Begin(ResultScreenData data, Action covered, Action back, Action retry)
    {
        if (!_sequence.TryBegin()) return;
        var profile = _motion();
        int pref = MenuRuntime.Current.Pref.ResultStyle;
        bool compact = pref == 2 || pref == 1 && !data.Special;
        if (compact && profile.Mode == UiMotionMode.Full) profile = UiMotionProfile.For(UiMotionMode.Reduced);
        void Present()
        {
            if (_sequence.TryCompletePrelude())
                _screen.Present(data, profile.Mode, () => { _prelude.Dismiss(); covered(); }, back, retry);
        }
        if (!compact && ResultPreludeTimeline.RunsFor(profile.Mode))
            _prelude.Present(data.Outcome, profile, Present);
        else Present();
    }
}
