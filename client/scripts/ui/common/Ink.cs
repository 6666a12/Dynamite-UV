using Godot;
namespace DynamiteUniverse.Ui;

internal static class Ink
{
    public static readonly Color
        White = new("f3f8ff"), Steel = new("adbed7"), Navy = new("0a1323"), Night = new("101b30"),
        Shadow = new("233550"), Grey = new("52637d"), Violet = new("aa9bff"), Cyan = new("74ebff"),
        Lamp = new("40effc"), Warning = new("ff6997"), Gold = new("ffc879"), DarkViolet = new("5741a3");
    public static readonly Font Bold = UiFonts.TechBold, Normal = UiFonts.Tech;
    public static readonly Font Display = Orbit(820);
    public static readonly Font Regular = Orbit(560);
    private static Font Orbit(int weight) => new FontVariation
    {
        BaseFont = UiFonts.WithCjk(GD.Load<Font>("res://assets/fonts/Orbitron.woff2"), 700),
        VariationOpentype = new Godot.Collections.Dictionary { { 0x77676874, weight } }
    };
    public static Color A(this Color c, float alpha) => new(c.R, c.G, c.B, c.A * Math.Clamp(alpha, 0, 1));
    public static float Smooth(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    public static float Range(float t, float a, float b) => Smooth((t - a) / (b - a));
    public static float Out(float u) => 1 - MathF.Pow(1 - Math.Clamp(u, 0, 1), 3);
    public static float Mix(float a, float b, float u) => a + (b - a) * u;
    public static Vector2 V(float x, float y) => new(x, y);
}

// Immediate vector shapes; type is always live and measured with the actual CJK fallback.
internal readonly struct Paint(CanvasItem c, float opacity = 1)
{
    private readonly float _halfPixel = EdgeCoverage.HalfPixel(c);
    public Paint Fade(float amount) => new(c, opacity * amount);
    private Color Tone(Color color) => opacity == 1 ? color : color.A(opacity);
    public void Fill(Rect2 r, Color color) => c.DrawRect(r, Tone(color));
    // At phone scale a hairline and its antialias fringe can both fall between
    // adjacent pixel centres. Spread that ink over a pixel at lower opacity.
    private Color Stroke(Color color, ref float width)
    {
        float pixel = 2 * _halfPixel;
        if (width >= pixel) return Tone(color);
        var tint = Tone(color).A((width + .5f) / (pixel + .5f));
        width = pixel;
        return tint;
    }
    public void Line(float x, float y, float xx, float yy, Color color, float width = 1)
        => Line(new(x, y), new(xx, yy), color, width);
    public void Line(Vector2 start, Vector2 end, Color color, float width = 1)
    {
        var tint = Stroke(color, ref width);
        c.DrawLine(start, end, tint, width, true);
    }
    public void Beam(Vector2 from, Vector2 to, Color color, float width = 2)
    {
        Line(from, to, color.A(.08f), width * 6);
        Line(from, to, color.A(.16f), width * 2.6f);
        Line(from, to, color, width);
    }
    public void Poly(Color color, params Vector2[] p)
    {
        var tint = Tone(color);
        if (_halfPixel > 0 && EdgeCoverage.TryDraw(c, p, [tint], _halfPixel)) return;
        c.DrawColoredPolygon(p, tint);
    }
    public void Quad(Vector2 a, Vector2 b, Vector2 d, Vector2 e, Color ca, Color cb, Color cd, Color ce)
    {
        ReadOnlySpan<Vector2> vertices = [a, b, d, e];
        ReadOnlySpan<Color> colors = [Tone(ca), Tone(cb), Tone(cd), Tone(ce)];
        if (_halfPixel > 0 && EdgeCoverage.TryDraw(c, vertices, colors, _halfPixel)) return;
        c.DrawPolygon(vertices, colors, ReadOnlySpan<Vector2>.Empty, null);
    }
    public void Cut(Rect2 r, float slope, Color left, Color? right = null, float depth = 0)
    {
        if (r.Size.X <= Mathf.Abs(slope) || r.Size.Y < 1) return;
        var a = r.Position + new Vector2(Math.Max(0, slope), 0);
        var b = new Vector2(r.End.X + Math.Min(slope, 0), r.Position.Y);
        var d = r.End - new Vector2(Math.Max(slope, 0), 0);
        var e = new Vector2(r.Position.X - Math.Min(slope, 0), r.End.Y);
        var tint = right ?? left;
        if (depth > 0)
        {
            Poly(Ink.Navy.A(left.A * .56f), e, d, d + new Vector2(-depth * .4f, depth), e + new Vector2(-depth * .4f, depth));
            Line(e, d, Ink.White.A(left.A * .48f), 1.2f);
        }
        Quad(a, b, d, e, left, tint, tint, left);
        if (depth > 0)
        {
            Line(a, b, Ink.White.A(left.A * .36f), 1.7f);
            Line(b, d, Ink.White.A(left.A * .29f), 1.3f);
        }
    }
    public void Focus(Rect2 r, float slope, Vector2 at, float power, Color accent)
    {
        if (power <= 0) return;
        float width = r.Size.X - slope;
        for (int j = 0; j < 11; j++)
        {
            float v = j / 11f;
            Vector2 a = r.Position + V(slope * (1 - v), r.Size.Y * v);
            Vector2 b = r.Position + V(slope * (1 - v - 1 / 11f), r.Size.Y * (v + 1 / 11f));
            float m = Math.Clamp(at.X - a.X, 0, width);
            float left = Math.Max(0, m - 166), right = Math.Min(width, m + 166);
            float fade = Math.Max(0, 1 - Math.Abs(a.Y - at.Y) / r.Size.Y);
            var hot = accent.A(.19f * power * fade);
            var cold = accent.A(0);
            if (m - left > 1) Quad(a + V(left, 0), a + V(m, 0), b + V(m, 0), b + V(left, 0), cold, hot, hot, cold);
            if (right - m > 1) Quad(a + V(m, 0), a + V(right, 0), b + V(right, 0), b + V(m, 0), hot, cold, cold, hot);
        }
    }
    private static Vector2 V(float x, float y) => new(x, y);
    public void Vertical(Rect2 r, Color a, Color b) => Quad(r.Position, new(r.End.X, r.Position.Y), r.End, new(r.Position.X, r.End.Y), a, a, b, b);
    public void Arc(Vector2 center, float radius, float start, float end, Color color, float w = 1)
    {
        var tint = Stroke(color, ref w);
        c.DrawArc(center, radius, start, end, Math.Clamp((int)(Math.Abs(end - start) * radius * .16f) + 10, 12, 180), tint, w, true);
    }
    public void Dot(Vector2 center, float radius, Color col) => c.DrawCircle(center, radius, Tone(col), true, -1, true);
    public void Arrow(Vector2 center, float len, Color col, int dir = 1, float width = 3)
    {
        var p = center + new Vector2(len * .31f * dir, 0);
        var tint = Stroke(col, ref width);
        c.DrawPolyline([p - new Vector2(len * .77f * dir, len), p, p + new Vector2(-len * .77f * dir, len)], tint, width, true);
    }
    public void Type(string text, float x, float y, int size, Color color, float width = 0, Font? font = null, float align = 0, float slant = 0, bool fit = false)
    {
        color = Tone(color);
        if (string.IsNullOrEmpty(text) || color.A < .002f) return;
        font ??= Ink.Bold;
        var dim = font.GetStringSize(text, fontSize: size);
        float scale = width > 0 && (fit || dim.X > width) ? width / Math.Max(1, dim.X) : 1;
        if (scale < .71f && !fit)
        {
            text = Trim(font, text, size, width / .8f);
            dim = font.GetStringSize(text, fontSize: size);
            scale = Math.Min(1, width / Math.Max(1, dim.X));
        }
        float baseline = (font.GetAscent(size) - font.GetDescent(size)) * .5f;
        var pos = new Vector2(x - dim.X * scale * align, y);
        if (slant == 0 && scale == 1) c.DrawString(font, pos + new Vector2(0, baseline), text, fontSize: size, modulate: color);
        else
        {
            c.DrawSetTransformMatrix(new Transform2D(new(scale, 0), new(-slant, 1), pos));
            c.DrawString(font, new(0, baseline), text, fontSize: size, modulate: color);
            c.DrawSetTransformMatrix(Transform2D.Identity);
        }
    }
    private static string Trim(Font f, string text, int size, float max)
    {
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        int begin = 0, end = starts.Length;
        while (begin + 1 < end)
        {
            int mid = (begin + end) / 2;
            if (f.GetStringSize(text[..starts[mid]] + "…", fontSize: size).X <= max) begin = mid; else end = mid;
        }
        return text[..starts[begin]] + "…";
    }
    public void Logo(Vector2 origin, Color baseColor, Color tint, float scale = 1)
    {
        for (int j = 0; j < 3; j++)
        {
            var p = origin + new Vector2(29 * j, -11 * j) * scale;
            var u = new Vector2(23, -9) * scale; var v = new Vector2(0, 45) * scale;
            Poly(j == 2 ? tint : baseColor.A(1 - j * .18f), p, p + u, p + u + v, p + v);
        }
    }
    public void Settings(Vector2 p, Color c, float s = 1)
    {
        for (int i = 0; i < 3; i++)
        {
            var y = p.Y + (i - 1) * 13 * s;
            Line(p.X - 20 * s, y, p.X + 20 * s, y, c, 3 * s); Dot(new(p.X + (i == 1 ? 8 : -7) * s, y), 5 * s, c);
        }
    }
    public void User(Vector2 p, Color col)
    {
        Arc(p + new Vector2(0, -9), 10, 0, Mathf.Tau, col, 3);
        Arc(p + new Vector2(0, 18), 16, Mathf.Pi, Mathf.Tau, col, 3);
    }
    public void Lock(Vector2 p, Color col)
    {
        Arc(p + new Vector2(0, -4), 10, Mathf.Pi, Mathf.Tau, col, 3);
        Fill(new Rect2(p.X - 14, p.Y - 4, 28, 23), col); Dot(p + new Vector2(0, 4), 3, Ink.White);
        Line(p.X, p.Y + 5, p.X, p.Y + 10, Ink.White, 2);
    }
    public void Image(Texture2D image, Rect2 rect, Color? color = null, bool cover = false)
    {
        var tint = Tone(color ?? Colors.White);
        var size = image.GetSize();
        var s = rect.Size / size;
        if (cover)
        {
            var r = rect.Size / Math.Max(s.X, s.Y);
            c.DrawTextureRectRegion(image, rect, new Rect2((size - r) * .5f, r), tint);
        }
        else
        {
            var r = size * Math.Min(s.X, s.Y);
            c.DrawTextureRect(image, new Rect2(rect.GetCenter() - r * .5f, r), false, tint);
        }
    }
}
