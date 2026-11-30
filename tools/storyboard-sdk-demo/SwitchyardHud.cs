using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Sdk;

namespace StoryboardSdkDemo;

/// <summary>Optional showcase for the six stock HUD targets; Switchyard's ordinary output is unchanged.</summary>
internal static class SwitchyardHud
{
    internal static void Add(SceneBuilder scene)
    {
        var cyan = new Rgb(80, 211, 255);
        var amber = new Rgb(255, 175, 86);
        var mint = new Rgb(90, 236, 176);

        scene.Hud(StoryboardHudTarget.JudgmentLineLeft, At(0), At(5200))
            .Tint(cyan).Opacity(0).TrackOpacity(t => t.Key(At(600), 0, Ease.SineOut).Key(At(1700), 1));
        scene.Hud(StoryboardHudTarget.JudgmentLineRight, At(0), At(5200))
            .Tint(amber).Opacity(0).TrackOpacity(t => t.Key(At(1050), 0, Ease.SineOut).Key(At(2200), 1));
        scene.Hud(StoryboardHudTarget.JudgmentLineCenter, At(0), At(5200))
            .Tint(mint).TrackTint(t => t.Key(At(0), mint).Key(At(3000), cyan).Key(At(5100), amber));

        scene.Hud(StoryboardHudTarget.JudgmentStats, At(0), At(5200))
            .Tint(cyan).Opacity(0).TrackOpacity(t => t.Key(At(1800), 0, Ease.SineOut).Key(At(2600), 1));
        scene.Hud(StoryboardHudTarget.BleedHealth, At(0), At(5200))
            .Opacity(0).TrackOpacity(t => t.Key(At(1850), 0, Ease.SineOut).Key(At(2900), 1))
            .TrackTint(t => t.Key(At(0), cyan).Key(At(3000), mint).Key(At(5150), amber));
        scene.Hud(StoryboardHudTarget.DifficultyLabel, At(0), At(5200))
            .Tint(amber).TrackOpacity(t => t.Key(At(2900), 1).Key(At(3650), 0, Ease.Step)
                .Key(At(4450), 0, Ease.SineOut).Key(At(5100), 1));
    }

    private static MediaMs At(int value) => MediaMs.At(value);
}
