using Godot;

namespace DynamiteUniverse.Ui;

/// <summary>v3 menu appearance only; no settings, input or navigation state.</summary>
internal static class MenuStyle
{
    public static readonly Color Background = new("0D1524");
    public static readonly Color Surface = new("18283D");
    public static readonly Color Idle = new("192D3F");
    public static readonly Color Active = new("24445A");
    public static readonly Color Text = new("F0F5FF");
    public static readonly Color Secondary = new("AFBED2");
    public static readonly Color Muted = new("899DB7");
    public static readonly Color Accent = new("54E2EC");
    public static readonly Color Ink = new("082A37");
    public static readonly Font HeadingFont = UiFonts.WithCjk(GD.Load<Font>("res://assets/fonts/SpaceGrotesk-SemiBold.ttf"), 600);

    public static void Heading(Label label) => UiLabels.Apply(label, HeadingFont, 36, Text);

    public static float Baseline(Font font, int size, float height) =>
        (height - font.GetHeight(size)) * 0.5f + font.GetAscent(size);

    public static void BackChevron(Control target, Color color)
    {
        // The joined tip extends farther than the open ends, so center the stroke, not its path bounds.
        var center = target.Size * 0.5f + new Vector2(0.5f, 0f);
        target.DrawPolyline([center + new Vector2(7f, -12f), center + new Vector2(-7f, 0f),
            center + new Vector2(7f, 12f)], color, 2f, true);
    }

    public static void BackArrow(CanvasItem target, Vector2 center, Color color, float scale = 1f)
    {
        // The arrowhead carries more ink than the tail; offset the path slightly to balance it.
        center.X += 2f * scale;
        Vector2 Point(float x, float y) => center + new Vector2(x, y) * scale;
        var tip = Point(-12f, 0f);
        var stroke = 2f * scale;
        target.DrawLine(tip, Point(12f, 0f), color, stroke, true);
        target.DrawPolyline([Point(-4f, -7.5f), tip, Point(-4f, 7.5f)], color, stroke, true);
    }
}
