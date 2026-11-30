using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Game;

/// <summary>Caches the sampled style and its one conversion from linear RGB to canvas RGB.</summary>
internal struct StoryboardHudVisualStyle()
{
    private StoryboardHudStyle _style = new(1f, null);
    private Color? _tint;
    public readonly float Opacity => _style.Opacity;
    public readonly Color AlphaModulation => new(1f, 1f, 1f, Opacity);
    public readonly Color? Tint => _tint;

    public (bool Opacity, bool Tint) Update(StoryboardHudStyle style)
    {
        if (_style == style) return default;
        var opacityChanged = _style.Opacity != style.Opacity;
        var previousTint = _tint;
        if (_style.Tint != style.Tint)
            _tint = style.Tint is { } rgb ? new Color(Encode(rgb.X), Encode(rgb.Y), Encode(rgb.Z)) : null;
        _style = style;
        return (opacityChanged, _tint != previousTint);
    }

    public readonly Color TintOr(Color stock) => _tint is { } tint ? new Color(tint, stock.A) : stock;

    private static float Encode(float channel) => channel == 1f ? 1f : StoryboardCanvas.Encode(channel);
}
