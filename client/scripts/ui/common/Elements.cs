using Godot;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

internal static class Elements
{
    internal static void Handle(this Paint p, float x, float center, bool open, string name, int direction, Color face, float heat, float width = 125)
    {
        float y = center - 148;
        var tint = face.Lightened(.18f).Lerp(Cyan, heat * .54f);
        bool right = direction < 0;
        var points = new Vector2[]{
            V(x+(right?29:0),y),V(x+width,y),V(x+width,y+(right?296:237)),V(x+width-(right?0:29),y+296),
            V(x,y+296),V(x,y+(right?58:0))};
        if (!right) points = [points[0], points[1], points[2], points[3], points[4]];
        else points = [points[0], points[1], points[3], points[4], points[5]];
        p.Poly(tint, points);
        var edge = x + (right ? 1 : width - 1);
        p.Beam(V(edge, y + (right ? 58 : 0)), V(edge, y + (right ? 296 : 237)), open ? Cyan : DarkViolet, 4);
        float cx = x + width * .5f;
        if (name == "配置" || name == "收起") p.Settings(V(cx, center - 69), Navy, .79f);
        else if (name == "预览")
        {
            var eye = V(cx, center - 67);
            p.Dot(eye, 6, Navy);
            p.Arc(eye + V(0, 9), 23, -2.68f, -.46f, Navy, 3);
            p.Arc(eye - V(0, 9), 23, .46f, 2.68f, Navy, 3);
        }
        else for (int i = 0; i < 3; i++) p.Line(cx - 15 + i * 15, center - 53, cx - 15 + i * 15, center - 64 - (i == 1 ? 18 : 7), Navy, 6);
        var label = open ? "收起" : name;
        p.Type(label[..1], cx, center - 17, 29, Navy, align: .5f);
        p.Type(label[1..], cx, center + 19, 29, Navy, align: .5f);
        p.Arrow(V(cx, center + 70), 13, Navy, direction, 3);
    }
    internal static void Toggle(this Paint p, Vector2 at, bool value, float amount, Color? highlight = null)
    {
        var a = highlight ?? Cyan;
        p.Cut(new(at.X - 60, at.Y - 23, 120, 46), 12, Shadow.Lerp(a.Darkened(.52f), amount), Grey.Lerp(a.Darkened(.31f), amount));
        p.Cut(new(at.X - 54 + amount * 61, at.Y - 19, 47, 38), 10, Steel.Lerp(a, amount), White.Lerp(a, amount), 3);
        p.Type(value ? "开" : "关", at.X - 89, at.Y, 24, value ? a : Steel, align: 1);
    }
    internal static void Panel(this Paint p, Rect2 r, Color color)
    {
        p.Fill(new(0, 0, 1920, 1080), Navy.A(.79f));
        p.Cut(r, 0, Night, Shadow, 8);
        p.Cut(new(r.Position.X + r.Size.X * .63f, r.Position.Y, r.Size.X * .37f, r.Size.Y), r.Size.X * .165f, Navy.A(.2f), color.A(.058f));
        p.Line(r.Position.X, r.Position.Y, r.End.X, r.Position.Y, color, 3);
        p.Cut(new(r.Position.X - 2, r.Position.Y, 81, 11), 9, color);
    }
    internal static void Stepper(this Paint p, float mid, float y, string value, float leftHeat, float rightHeat, bool minus = true, bool plus = true, float spacing = 132)
    {
        for (int d = -1; d <= 1; d += 2)
        {
            float x = mid + d * spacing;
            bool available = d < 0 ? minus : plus;
            p.Cut(new(x - 54, y - 43, 108, 86), 23, Shadow.Lerp(Cyan, d < 0 ? leftHeat : rightHeat), Grey.A(.71f), 3);
            var tint = White.A(available ? 1 : .24f);
            p.Line(x - 14, y, x + 14, y, tint, 3); if (d > 0) p.Line(x, y - 14, x, y + 14, tint, 3);
        }
        p.Type(value, mid, y, 33, White, 2 * spacing - 106, Display, .5f);
    }
}
