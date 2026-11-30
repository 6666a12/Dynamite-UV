using System.Numerics;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Stock HUD elements whose visuals may be overridden by a storyboard.</summary>
public enum StoryboardHudTarget
{
    JudgmentStats, BleedHealth, JudgmentLineLeft, JudgmentLineCenter, JudgmentLineRight, DifficultyLabel
}

/// <summary>Opacity multiplier and optional absolute linear RGB color. Null tint preserves the stock color.</summary>
public readonly record struct StoryboardHudStyle(float Opacity, Vector3? Tint)
{
    internal static StoryboardHudStyle Stock => new(1, null);
}

internal static class StoryboardHudTargetCodec
{
    private static readonly string[] Names =
    ["judgment-stats", "bleed-health", "judgment-line-left", "judgment-line-center", "judgment-line-right", "difficulty-label"];

    internal static int Count => Names.Length;

    internal static bool TryParse(string name, out StoryboardHudTarget target)
    {
        var index = Array.IndexOf(Names, name);
        target = index >= 0 ? (StoryboardHudTarget)index : default;
        return index >= 0;
    }

    internal static string ToCanonicalName(StoryboardHudTarget target) => (uint)target < (uint)Names.Length
        ? Names[(int)target] : throw new ArgumentOutOfRangeException(nameof(target));
}

internal readonly record struct HudDeclaration(StoryboardHudTarget Target, SourcePoint Point, Clock Clock,
    Active Active, StoryboardHudStyle Base, Key[]? Opacity, Key[]? Tint);

internal readonly record struct SamplerHudWindow(SamplerWindow Window, StoryboardHudStyle Base,
    SamplerKey[]? Opacity, SamplerKey[]? Tint);
