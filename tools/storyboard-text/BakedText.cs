using System.Collections.ObjectModel;
using System.Text;
using DynamiteUniverse.Storyboard.Sdk;

namespace DynamiteUniverse.Storyboard.Text;

internal sealed record BakeManifest(int Version, BakeLine[] Lines);
internal sealed record BakeLine(string Id, double Advance, double[] InkBounds, BakeLayer[] Layers);
internal sealed record BakeLayer(string Scope, string Span, string Id, string File, double X, double Y, int Width, int Height, int Scale);

public enum TextLayerScope { Back, Span, Front }
public readonly record struct TextLayerKey(TextLayerScope Scope, string Span, string Id)
{
    public static TextLayerKey Back(string id) => new(TextLayerScope.Back, "", id);
    public static TextLayerKey InSpan(string span, string id) => new(TextLayerScope.Span, span, id);
    public static TextLayerKey Front(string id) => new(TextLayerScope.Front, "", id);
}
public readonly record struct TextBounds(double Left, double Top, double Right, double Bottom);
public sealed record TextLineMetrics(double Advance, TextBounds InkBounds);

/// <summary>A completed author bake; paths are relative to the same project root passed to the scene build.</summary>
public sealed class BakedText
{
    private readonly string _directory;
    private readonly BakeLine[] _lines;
    private readonly Dictionary<string, BakeLine> _byId;
    private BakedText(string directory, BakeLine[] lines)
    {
        _directory = directory;
        _lines = lines;
        _byId = lines.ToDictionary(x => x.Id, StringComparer.Ordinal);
    }
    private BakeLine Line(string id) => _byId.TryGetValue(id, out var line) ? line :
        throw new ArgumentException($"Baked text has no line '{id}'.", nameof(id));

    public TextLineMetrics Metrics(string lineId)
    {
        var line = Line(lineId);
        var b = line.InkBounds;
        return new(line.Advance, new(b[0], b[1], b[2], b[3]));
    }

    public PlacedText<T, D> Place<T, D>(AssetRegistry assets, RootScope<T, D> scope, string lineId, string objectId,
        Point2 anchor, T from, T until, int order = 0) =>
        Place(assets, scope.Group, lineId, objectId, anchor, from, until, order);

    public PlacedText<T, D> Place<T, D>(AssetRegistry assets, BodyScope<T, D> scope, string lineId, string objectId,
        Point2 anchor, T from, T until, int order = 0) =>
        Place(assets, scope.Group, lineId, objectId, anchor, from, until, order);

    public PlacedText<T, D> Place<T, D>(AssetRegistry assets, GroupBuilder<T, D> scope, string lineId, string objectId,
        Point2 anchor, T from, T until, int order = 0) =>
        Place(assets, scope.Group, lineId, objectId, anchor, from, until, order);

    private PlacedText<T, D> Place<T, D>(AssetRegistry assets, Func<string, int, GroupBuilder<T, D>> addGroup,
        string lineId, string objectId, Point2 anchor, T from, T until, int order)
    {
        // addGroup validates objectId as a scene ID, rather than a bake key.
        var line = Line(lineId);
        var imageRefs = line.Layers.Select(layer =>
        {
            var path = $"{_directory}/{layer.File}";
            var digest = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(path));
            var image = assets.Register($"text-png:{Convert.ToHexStringLower(digest)}", path);
            if (assets.Info(image) != new ImageInfo(layer.Width, layer.Height))
                throw new InvalidDataException($"Baked PNG dimensions changed for line '{line.Id}', layer '{layer.Id}'. Rebuild the text output.");
            return image;
        }).ToArray();
        var group = addGroup(objectId, order).Active(from, until).Position(anchor.X, anchor.Y);
        var exposed = new Dictionary<TextLayerKey, SpriteBuilder<T>>();
        for (var i = 0; i < line.Layers.Length; i++)
        {
            var piece = line.Layers[i];
            var scale = 1.0 / piece.Scale;
            var childId = ChildId($"{objectId}:{piece.Scope}:{piece.Span}:{piece.Id}");
            var sprite = group.Sprite(childId, imageRefs[i], i).Active(from, until)
                .Pivot(0, 0).Position(piece.X, piece.Y).Scale(scale, scale);
            if (!piece.Id.StartsWith("__", StringComparison.Ordinal)) exposed.Add(Key(piece), sprite);
        }
        return new(group, new ReadOnlyDictionary<TextLayerKey, SpriteBuilder<T>>(exposed));
    }

    internal static BakedText Validate(string directory, BakeManifest manifest, string[] expectedIds, string pngDirectory)
    {
        if (manifest.Version != 1 || manifest.Lines is null || !manifest.Lines.Select(x => x?.Id).SequenceEqual(expectedIds))
            throw new InvalidDataException("Text raster manifest version or line identities do not match the request.");
        var filenames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in manifest.Lines)
        {
            var bounds = line.InkBounds;
            if (bounds is not { Length: 4 } || !bounds.All(Coordinate) || bounds[0] > bounds[2] || bounds[1] > bounds[3] ||
                !Coordinate(line.Advance) || line.Advance < 0 || line.Layers is not { Length: <= 1024 })
                throw new InvalidDataException($"Invalid output bounds or layers for line '{line.Id}'.");
            var keys = new HashSet<TextLayerKey>();
            var order = TextLayerScope.Back;
            foreach (var layer in line.Layers)
            {
                if (layer is null || !TextKeys.Valid(layer.Id) || layer.Scope is not ("back" or "span" or "front") ||
                    (layer.Span != "" && (layer.Scope != "span" || !TextKeys.Valid(layer.Span))) ||
                    !ImageName(layer.File) || !Coordinate(layer.X) || !Coordinate(layer.Y) ||
                    layer.Width is < 1 or > 4096 || layer.Height is < 1 or > 4096 || layer.Scale is not (1 or 2))
                    throw new InvalidDataException($"Invalid output paint layer for line '{line.Id}'.");
                var key = Key(layer);
                if (key.Scope < order || !keys.Add(key))
                    throw new InvalidDataException($"Out-of-order or duplicated output paint key for line '{line.Id}': {key}.");
                order = key.Scope;
                if (filenames.Add(layer.File) && !File.Exists(Path.Combine(pngDirectory, layer.File)))
                    throw new InvalidDataException($"Missing text PNG for line '{line.Id}': {layer.File}.");
            }
        }
        return new(directory, manifest.Lines);
    }

    internal string ToTsv()
    {
        var text = new StringBuilder("uv-text\t1\n");
        foreach (var line in _lines)
        {
            text.Append("line\t").Append(line.Id).Append('\t').Append(TextKeys.Invariant(line.Advance)).Append('\n');
            foreach (var l in line.Layers)
                text.Append(FormattableString.Invariant($"layer\t{l.Scope}\t{l.Span}\t{l.Id}\t{l.File}\t{l.X:R}\t{l.Y:R}\t{l.Width}\t{l.Height}\t{l.Scale}\n"));
            text.Append("end\n");
        }
        return text.ToString();
    }

    private static string ChildId(string value)
    {
        if (value.Length <= 128) return value;
        var hash = 14695981039346656037UL;
        foreach (var octet in Encoding.UTF8.GetBytes(value)) hash = unchecked((hash ^ octet) * 1099511628211UL);
        return $"text-layer:{hash:x16}";
    }

    private static bool Coordinate(double n) => double.IsFinite(n) && Math.Abs(n) <= 1_000_000;
    private static bool ImageName(string? name) => name is { Length: 68 } && name.EndsWith(".png", StringComparison.Ordinal) &&
        name.AsSpan(0, 64).IndexOfAnyExcept("0123456789abcdef") < 0;
    private static TextLayerKey Key(BakeLayer layer) => new(layer.Scope switch
    {
        "back" => TextLayerScope.Back, "span" => TextLayerScope.Span, _ => TextLayerScope.Front,
    }, layer.Span, layer.Id);
}

/// <summary>Native SDK tracks can be applied to the root group and to explicitly independent paint layers.</summary>
public sealed record PlacedText<T, D>(GroupBuilder<T, D> Group, IReadOnlyDictionary<TextLayerKey, SpriteBuilder<T>> Layers)
{
    public SpriteBuilder<T> Layer(TextLayerKey key) => Layers.TryGetValue(key, out var value) ? value :
        throw new ArgumentException($"Text layer '{key}' is absent or not marked Independent.", nameof(key));
}
