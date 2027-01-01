using Godot;
using static DynamiteUniverse.Ui.Ink;

namespace DynamiteUniverse.Ui;

// Two opposite bevels outside the sample area. The narrow moving reflection
// follows the actual lengths of the straight sections and the corner cut.
internal static class LightGuide
{
    public static void Corner(this Paint p, Finish style, Vector2 at, int direction,
        float width, float height, float light, float travel = -1, float arrival = 0)
    {
        const float bevel = 18;
        var a = at + V(0, direction * height);
        var b = at + V(0, direction * bevel);
        var c = at + V(direction * bevel, 0);
        var d = at + V(direction * width, 0);
        var lamp = style.Lamp.Lerp(White, .17f);
        float length = width + height - 2 * bevel + bevel * MathF.Sqrt(2);
        float head = Mix(-60, length + 60, travel);
        float offset = 0;
        void Edge(Vector2 start, Vector2 end)
        {
            var vector = end - start;
            float n = vector.Length();
            var axis = vector / n;
            var side = V(-axis.Y, axis.X);
            var outer = side * 4;
            p.Quad(start - outer, end - outer, end + outer, start + outer,
                style.Alloy.A(.56f), style.Alloy.A(.56f), Navy.A(.76f), Navy.A(.76f));
            p.Line(start.X, start.Y, end.X, end.Y, lamp.A(.23f + .23f * light), 1.7f);
            var rim = start - outer;
            p.Line(rim.X, rim.Y, rim.X + vector.X, rim.Y + vector.Y, White.A(.29f), 1.1f);
            if (travel >= 0)
            {
                float middle = head - offset;
                float left = Math.Max(0, middle - 55), right = Math.Min(n, middle + 55);
                if (right > left)
                {
                    p.Beam(start + axis * left, start + axis * right, lamp.A(.6f), 2);
                    if (middle >= 0 && middle < n) p.Dot(start + axis * middle, 2.7f, White);
                }
                offset += n;
            }
        }
        Edge(a, b); Edge(b, c); Edge(c, d);
        p.Beam(d - V(direction * 37, 0), d, lamp.A(.38f + .21f * light + .4f * arrival), 2.8f);
        if (arrival > 0) p.Dot(d, 3.4f, White.A(arrival));
    }
}
