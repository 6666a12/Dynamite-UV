using System.Collections.ObjectModel;
using System.Globalization;

namespace DynamiteUniverse.Storyboard.Text;

public readonly record struct InkColor(byte R, byte G, byte B, byte A = 255)
{
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}{A:X2}";
}
public enum TextAlignment { Left, Center, Right }
public enum GradientSpace { Span, Line }
public enum PaintKind { Fill, Gradient, Stroke, Shadow, Glow, InnerStroke, Bitmap, Pattern }
public enum BitmapFit { Cover, Contain, Stretch }
public enum InkPattern { Grain, Brushed, Dots, Scanlines, Glint }
public readonly record struct GradientStop(double At, InkColor Color);
public readonly record struct GradientVector(double X0, double Y0, double X1, double Y1)
{
    public static GradientVector Horizontal => new(0, 0, 1, 0);
}
public readonly record struct FontAxis(string Tag, double Value);
public sealed record FontFace(string ProjectPath);
public sealed record TypeStyle(FontFace Font, double Size, double Tracking = 0, double BaselineOffset = 0)
{
    public IReadOnlyList<FontAxis> Axes { get; private init; } = Array.Empty<FontAxis>();

    /// <summary>Replaces the explicit design coordinates. Font-specific support and ranges are checked during bake.</summary>
    public TypeStyle WithAxes(params FontAxis[] axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        var copy = axes.ToArray();
        if (copy.Any(a => a.Tag is not { Length: 4 } || !a.Tag.All(c => c is >= ' ' and <= '~') || !double.IsFinite(a.Value)) ||
            copy.Select(a => a.Tag).Distinct(StringComparer.Ordinal).Count() != copy.Length)
            throw new ArgumentException("Use unique four-character printable ASCII axis tags and finite design coordinates.", nameof(axes));
        return this with { Axes = Array.AsReadOnly(copy) };
    }
}

public sealed record PaintLayer
{
    public string Id { get; }
    public PaintKind Kind { get; }
    public InkColor Color { get; }
    public InkColor EndColor { get; }
    public double Radius { get; }
    public double Dx { get; }
    public double Dy { get; }
    public GradientSpace Space { get; }
    public IReadOnlyList<GradientStop>? Stops { get; private init; }
    public GradientVector? Vector { get; private init; }
    public string? Texture { get; private init; }
    public BitmapFit? Fit { get; private init; }
    public InkPattern? PatternKind { get; private init; }
    public double? Period { get; private init; }
    public double? Strength { get; private init; }
    /// <summary>Keep this layer addressable after baking instead of compositing it with its neighbors.</summary>
    public bool Independent { get; init; }

    private PaintLayer(string id, PaintKind kind, InkColor color, InkColor end = default,
        double radius = 0, double dx = 0, double dy = 0, GradientSpace space = GradientSpace.Span)
    {
        TextKeys.Check(id);
        if (id.StartsWith("__", StringComparison.Ordinal)) throw new ArgumentException("Paint IDs beginning with '__' are reserved.", nameof(id));
        if (!double.IsFinite(radius) || radius < 0 || !double.IsFinite(dx) || !double.IsFinite(dy) || !Enum.IsDefined(space))
            throw new ArgumentException("Paint radius, offset or gradient space is invalid.");
        (Id, Kind, Color, EndColor, Radius, Dx, Dy, Space) = (id, kind, color, end, radius, dx, dy, space);
    }

    public static PaintLayer Fill(string id, InkColor color) => new(id, PaintKind.Fill, color);
    public static PaintLayer Gradient(string id, InkColor from, InkColor to, GradientSpace space = GradientSpace.Span) =>
        new(id, PaintKind.Gradient, from, to, space: space);
    public static PaintLayer Stroke(string id, InkColor color, double width, double dx = 0, double dy = 0) =>
        new(id, PaintKind.Stroke, color, radius: width, dx: dx, dy: dy);
    public static PaintLayer Shadow(string id, InkColor color, double dx, double dy, double blur = 0) =>
        new(id, PaintKind.Shadow, color, radius: blur, dx: dx, dy: dy);
    public static PaintLayer Glow(string id, InkColor color, double blur) =>
        new(id, PaintKind.Glow, color, radius: blur);

    public static PaintLayer Gradient(string id, GradientVector vector, GradientSpace space, params GradientStop[] stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        var copy = stops.ToArray();
        if (copy.Length is < 2 or > 32 || copy[0].At != 0 || copy[^1].At != 1 ||
            copy.Where((stop, i) => i > 0 && !(stop.At > copy[i - 1].At)).Any())
            throw new ArgumentException("Use 2–32 strictly increasing stops, starting at 0 and ending at 1.", nameof(stops));
        static bool Unit(double v) => v >= 0 && v <= 1;
        if (!Unit(vector.X0) || !Unit(vector.Y0) || !Unit(vector.X1) || !Unit(vector.Y1) ||
            (vector.X0 == vector.X1 && vector.Y0 == vector.Y1))
            throw new ArgumentException("Gradient vector needs distinct points in the normalized [0,1] frame.", nameof(vector));
        return new PaintLayer(id, PaintKind.Gradient, copy[0].Color, copy[^1].Color, space: space)
            { Stops = Array.AsReadOnly(copy), Vector = vector };
    }

    public static PaintLayer InnerStroke(string id, InkColor color, double width) =>
        width is > 0 and <= 64 ? new(id, PaintKind.InnerStroke, color, radius: width) :
            throw new ArgumentOutOfRangeException(nameof(width), "Inner stroke width must be >0 and ≤64 logical px.");

    public static PaintLayer Bitmap(string id, string projectRelativePng, BitmapFit fit = BitmapFit.Cover,
        GradientSpace space = GradientSpace.Span)
    {
        if (!TextKeys.RelativePath(projectRelativePng) || !Path.GetExtension(projectRelativePng).Equals(".png", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Bitmap fill needs a project-relative PNG path.", nameof(projectRelativePng));
        if (!Enum.IsDefined(fit)) throw new ArgumentOutOfRangeException(nameof(fit));
        return new PaintLayer(id, PaintKind.Bitmap, new(255, 255, 255), space: space) { Texture = projectRelativePng, Fit = fit };
    }

    public static PaintLayer Pattern(string id, InkPattern pattern, InkColor baseColor, InkColor accent,
        double period = 8, double strength = 1, GradientSpace space = GradientSpace.Span)
    {
        if (!Enum.IsDefined(pattern)) throw new ArgumentOutOfRangeException(nameof(pattern));
        if (period is not (> 0 and <= 4096)) throw new ArgumentOutOfRangeException(nameof(period));
        if (strength is not (>= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(strength));
        return new PaintLayer(id, PaintKind.Pattern, baseColor, accent, space: space)
            { PatternKind = pattern, Period = period, Strength = strength };
    }
}

/// <summary>Immutable back-to-front paint stack. Patches address stable layer IDs, not indices.</summary>
public sealed class PaintStack
{
    private readonly ReadOnlyCollection<PaintLayer> _layers;
    public IReadOnlyList<PaintLayer> Layers => _layers;
    private PaintStack(IEnumerable<PaintLayer> layers)
    {
        var list = layers.ToArray();
        if (list.Any(x => x is null) || list.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != list.Length)
            throw new ArgumentException("Paint layers must have unique, non-null IDs within one stack.");
        _layers = Array.AsReadOnly(list);
    }
    public static PaintStack BackToFront(params PaintLayer[] layers) => new(layers);
    public PaintStack Remove(string id) => Patch(id, 1, []);
    public PaintStack Replace(string id, PaintLayer layer)
    {
        if (layer.Id != id) throw new ArgumentException("A replacement must preserve the paint layer ID.", nameof(layer));
        return Patch(id, 1, [layer]);
    }
    public PaintStack InsertBefore(string id, PaintLayer layer) => Patch(id, 0, [layer]);
    public PaintStack InsertAfter(string id, PaintLayer layer) => Patch(id, 0, [layer], 1);
    private PaintStack Patch(string id, int remove, PaintLayer[] insert, int after = 0)
    {
        var index = _layers.ToList().FindIndex(item => item.Id == id);
        if (index < 0) throw new ArgumentException($"Unknown paint layer '{id}'.", nameof(id));
        index += after;
        return new(_layers.Take(index).Concat(insert).Concat(_layers.Skip(index + remove)));
    }
}

public sealed record TextSpan(string Id, string Text, TypeStyle? Type = null, PaintStack? Paint = null);
public sealed record TextLine(string Id, TypeStyle Type, PaintStack Paint, params TextSpan[] Spans)
{
    public TextAlignment Alignment { get; init; } = TextAlignment.Left;
    public int RasterScale { get; init; } = 1;
    public PaintStack Back { get; init; } = PaintStack.BackToFront();
    public PaintStack Front { get; init; } = PaintStack.BackToFront();

    public static TextLine Plain(string id, string text, TypeStyle type, PaintStack paint) =>
        new(id, type, paint, new TextSpan("text", text));
}

internal static class TextKeys
{
    internal static bool Valid(string? s) => s is { Length: >= 1 and <= 64 } &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    internal static void Check(string s)
    {
        if (!Valid(s)) throw new ArgumentException($"Invalid text key '{s}'; use 1–64 ASCII letters, digits, '_' or '-'.");
    }
    internal static void CheckOutputDirectory(string name)
    {
        Check(name); // ASCII key: no extension, trailing dot/space, '$', or superscript digit.
        var upper = name.ToUpperInvariant();
        if (upper is "CON" or "PRN" or "AUX" or "NUL" || upper.Length == 4 &&
            (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)) &&
            upper[3] is >= '0' and <= '9')
            throw new ArgumentException($"Reserved device name '{name}' cannot be a text output directory.", nameof(name));
    }
    internal static bool RelativePath(string? path) => !string.IsNullOrEmpty(path) &&
        !path.Contains('\\') && !path.Contains(':') && !path.Any(char.IsControl) &&
        path.Split('/').All(p => p is not ("" or "." or ".."));
    internal static string Invariant(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
