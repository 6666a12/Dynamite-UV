using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Game;

/// <summary>Owns the temporary visual overrides for one gameplay session. Stock HUD and input own their base state.</summary>
internal sealed class GameplayStoryboardHud(StoryboardSampler sampler, GameplayHud hud, GameplayStageRenderer stage,
    GameSettings settings)
{
    private static readonly StoryboardHudStyle Stock = new(1f, null);
    private static readonly StoryboardHudTarget[] Targets =
    [
        StoryboardHudTarget.JudgmentStats, StoryboardHudTarget.BleedHealth,
        StoryboardHudTarget.JudgmentLineLeft, StoryboardHudTarget.JudgmentLineCenter, StoryboardHudTarget.JudgmentLineRight,
        StoryboardHudTarget.DifficultyLabel,
    ];
    private readonly StoryboardHudStyle[] _applied = [Stock, Stock, Stock, Stock, Stock, Stock];
    private bool _changed;

    internal void Sample(double mediaSeconds)
    {
        if (!settings.StoryboardHudEnabled)
        {
            Reset();
            return;
        }

        _changed = false;
        for (var i = 0; i < Targets.Length; i++)
        {
            var style = sampler.SampleHud(Targets[i], mediaSeconds);
            Apply(i, style);
            _changed |= style != Stock;
        }
    }

    internal void Reset()
    {
        if (!_changed) return;
        for (var i = 0; i < Targets.Length; i++) Apply(i, Stock);
        _changed = false;
    }

    private void Apply(int index, StoryboardHudStyle style)
    {
        if (_applied[index] == style) return;
        switch (Targets[index])
        {
            case StoryboardHudTarget.JudgmentLineLeft: stage.ApplyStoryboardJudgmentLineStyle(Track.Left, style); break;
            case StoryboardHudTarget.JudgmentLineCenter: stage.ApplyStoryboardJudgmentLineStyle(Track.Center, style); break;
            case StoryboardHudTarget.JudgmentLineRight: stage.ApplyStoryboardJudgmentLineStyle(Track.Right, style); break;
            default: hud.ApplyStoryboardStyle(Targets[index], style); break;
        }
        _applied[index] = style;
    }
}
