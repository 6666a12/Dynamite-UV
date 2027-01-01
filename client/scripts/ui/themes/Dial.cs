using Godot;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

internal sealed partial class Dial : Node2D
{
    private Finish _style = Finish.All[0];
    private float _phase, _light, _focus, _radius, _built;
    public void Set(Finish theme, Vector2 center, float radius, float phase, float built, float focus, float light)
    {
        Position = center; _radius = radius; _style = theme; _phase = phase; _built = built; _light = light; _focus = focus;
        QueueRedraw();
    }
    public override void _Draw()
    {
        if (_built <= 0) return;
        var p = new Paint(this);
        var hue = _style.Lamp.Lerp(Cyan, .48f);
        float r = _radius;
        float turn = Mathf.Sin(_phase * Mathf.Pi / 4) * .049f;
        Vector2 At(float a, float distance) => V(Mathf.Cos(a), Mathf.Sin(a)) * distance;
        for (int j = 0; j < 4; j++)
        {
            float s = j * 1.5707963f + .147f, e = s + 1.175f * _built;
            p.Arc(default, r, s, e, Steel.A(.46f * _built), 1.25f);
            p.Arc(default, r - 17, s + .04f, e - .04f, hue.A(.16f * _built), 1);
            if (j == 0 || j == 2) p.Dot(At(s, r), 3.4f, hue.A(.86f * _built));
        }
        for (int j = 0; j < 3; j++)
        {
            float a = (j == 0 ? -3f : j == 1 ? -.882f : 1.395f) + turn + .062f * _focus;
            for (int n = -12; n <= 12; n++)
            {
                float u = a + .025f * n, length = n % 6 == 0 ? 17 : 7;
                var center = At(u, r + 9);
                p.Line(center, At(u, r + 9 + length), Steel.A((_light * .21f + .43f) * _built), n % 6 == 0 ? 1.9f : 1.13f);
            }
            p.Arc(default, r - 9, a - .225f, a - .225f + .45f * _built, hue.A(.83f * _built), 2);
            if (_light > 0) p.Arc(default, r - 9, a - .053f, a + .08f, White.A(_light * .74f), 3.6f);
        }
        for (int j = 0; j < 6; j++)
        {
            var point = At(j * Mathf.Tau / 6 + .13f, r + 25);
            p.Line(point - V(6, 0), point + V(6, 0), Steel.A(.72f * _built), 1.6f);
            p.Line(point - V(0, 6), point + V(0, 6), Steel.A(.72f * _built), 1.6f);
        }
    }
}
