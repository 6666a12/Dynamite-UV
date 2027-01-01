using Godot;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

internal sealed class CoverArt
{
    private readonly Finish _style;
    internal Texture2D Seed { get; }
    private readonly Texture2D _rails;
    public CoverArt(Finish style)
    {
        _style = style;
        _rails = GD.Load<Texture2D>(style.File("-rail.png"));
        Seed = GD.Load<Texture2D>(style.File("-seed.png"));
    }
    public Color Reflection(Texture2D? cover)
    {
        using var im = cover?.GetImage();
        if (im == null || im.IsEmpty()) return _style.Lamp;
        if (im.IsCompressed() && im.Decompress() != Error.Ok) return _style.Lamp;
        return Sample(im) ?? _style.Lamp;
    }
    internal static Color? Sample(Image im)
    {
        int w = im.GetWidth(), h = im.GetHeight();
        var rgb = new Vector3(); float weights = 0;
        for (int y = 0; y < 12; y++) for (int x = 0; x < 12; x++)
        {
            var c = im.GetPixel((2 * x + 1) * w / 24, (2 * y + 1) * h / 24);
            float weight = c.S * c.V * c.A;
            if (weight < .1f) continue;
            rgb += V3(c) * weight; weights += weight;
        }
        if (weights < 1) return null;
        rgb /= weights;
        var result = new Color(rgb.X, rgb.Y, rgb.Z);
        return result.S < .1f ? null : result.Lightened(.18f);
        static Vector3 V3(Color c) => new(c.R, c.G, c.B);
    }
    public void Sleeve(CanvasItem target, Texture2D? cover, float breath, float alpha, Color tint, float reveal = 1, bool pending = false)
    {
        var p = new Paint(target);
        // Brackets sit behind the sleeve. Only the light inset changes at idle.
        for (int i = 0; i < 2; i++)
        {
            int sign = i == 0 ? -1 : 1;
            var origin = V(492 + sign * 235, 377 - sign * 43);
            target.DrawSetTransform(origin, i == 0 ? Mathf.Pi + .15f : .15f);
            var size = _rails.GetSize() * Math.Min(301f / _rails.GetWidth(), 514f / _rails.GetHeight());
            target.DrawTextureRect(_rails, new(-size * .5f, size), false, Colors.White.A(alpha * .92f));
            target.DrawSetTransformMatrix(Transform2D.Identity);
            float x = 492 + sign * 259;
            p.Beam(V(x, 216), V(x, 533), tint.A(alpha * (.31f + .36f * breath)), 2.8f);
        }
        p.Fill(new(225, 132, 536, 528), Navy.A(.18f * alpha));
        p.Cut(new(234, 126, 516, 516), 0, _style.Paper.A(alpha), White.A(.78f * alpha), 3);
        p.Fill(new(240, 132, 504, 504), Night.A(alpha));
        if (cover != null) p.Image(cover, new(240, 132, 504, 504), Colors.White.A(alpha * reveal));
        else
        {
            p.Image(Seed, new(359, 182, 266, 296), Colors.White.A(alpha));
            if (!pending) p.Type("暂无曲绘", 492, 540, 29, Steel.A(alpha), align: .5f);
        }
    }
}
