using System.Numerics;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace DynamiteUniverse.Shared.Storyboard;

public enum StoryboardPartKind { Material, Camera, Box, Plane, Mesh, Model, Sun, Point, Spot, Node, Surface, Filter }
public readonly record struct StoryboardVertex(Vector3 Position, Vector2 Uv, Vector3 Normal);
public sealed record StoryboardPart(string Id, StoryboardPartKind Kind, string? Shader, string? Model,
    string? Animation, IReadOnlyDictionary<string, string> Textures, IReadOnlyList<StoryboardVertex> Vertices,
    IReadOnlyList<int> Indices, IReadOnlyList<string> Channels)
{
    public string? Parent { get; init; }
    public string? Definition { get; init; }
    public string? Surface { get; init; }
    public string? Albedo { get; init; }
    public bool Billboard { get; init; }
    public float? ImageWidth { get; init; }
    public bool Pbr { get; init; }
    public IReadOnlyDictionary<int, string> Slots { get; init; } = new Dictionary<int, string>();
    public int Line { get; init; }
    public int Column { get; init; }
}
public sealed record StoryboardStage(string Id, float Width, float Height, IReadOnlyList<StoryboardPart> Parts)
{
    public double MaxScale { get; internal init; } = 1;
    public bool IsFilter => Parts[0].Kind == StoryboardPartKind.Filter;
    public bool IsWorld => !IsFilter && Parts[0].Kind != StoryboardPartKind.Material;
    public StoryboardStage? FilterParent { get; internal init; }
}

internal sealed record StageChannel(float Base, Key[]? Keys);
internal sealed record StageSpec(StoryboardStage Stage, StageChannel[][] Channels);
internal sealed record StageCurve(float Base, SamplerKey[]? Keys, bool IsProgress);
internal sealed record StageBinding(StoryboardStage Stage, StageCurve[][] Curves);

/// <summary>A stable sample at an explicit time, including the placement's tempo mapping.</summary>
public sealed record StoryboardStageSample
{
    private readonly StageBinding _binding;
    private readonly SamplerTimeTable _moments;
    public StoryboardStage Stage => _binding.Stage;
    public double Seconds { get; }
    public double LocalSeconds { get; }

    internal StoryboardStageSample(StageBinding binding, SamplerTimeTable moments, double seconds, double start)
    {
        _binding = binding;
        _moments = moments;
        Seconds = seconds;
        LocalSeconds = seconds - start;
    }

    public float Value(int part, int channel)
    {
        var curve = _binding.Curves[part][channel];
        return curve.Keys is { } keys
            ? StoryboardSampler.TrackAt(keys, new(curve.Base, 0, 0), _moments, Seconds, curve.IsProgress).X
            : curve.Base;
    }
}

internal sealed record StageFile(string Path, string Extension, string ObjectId, SourcePoint Point)
{
    internal HashSet<string> Animations { get; } = new(StringComparer.Ordinal);
}

/// <summary>Read only declared local files. Embedded GLB buffers and images must not resolve external files.</summary>
internal static class StageResources
{
    internal const int MaxBytes = 64 * 1024 * 1024;
    internal static int Limit(string extension) => extension switch
    {
        ".gdshader" => 256 * 1024,
        ".glb" => MaxBytes,
        ".png" => StoryboardAttachment.MaxPngBytes,
        _ => throw new InvalidDataException("Expected .gdshader, .png or .glb.")
    };

    internal static void Validate(byte[] data, string extension, IReadOnlySet<string>? requiredAnimations = null)
    {
        if (extension == ".png")
        {
            StoryboardAttachment.ReadPngSize(data, "stage texture");
            return;
        }
        if (extension == ".gdshader")
        {
            var code = new UTF8Encoding(false, true).GetString(data);
            if (string.IsNullOrWhiteSpace(code) || code.Contains('\0') || code.Contains("uvsb_compile_marker", StringComparison.Ordinal) ||
                System.Text.RegularExpressions.Regex.IsMatch(code, @"#\s*include\b"))
                throw new InvalidDataException("Expected self-contained Godot shader source without includes.");
            return;
        }
        uint Word(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
        if (data.Length < 24 || Word(0) != 0x46546c67 || Word(4) != 2 || Word(8) != data.Length ||
            Word(16) != 0x4e4f534a || Word(12) > data.Length - 20 || Word(12) % 4 != 0)
            throw new InvalidDataException("Invalid GLB 2 header.");
        int jsonSize = (int)Word(12);
        var bin = 20 + jsonSize;
        if (data.Length - bin < 8 || Word(bin + 4) != 0x004e4942 || Word(bin) != data.Length - bin - 8)
            throw new InvalidDataException("Expected one embedded GLB binary chunk.");
        try
        {
            ValidateGlbJson(data.AsMemory(20, jsonSize), Word(bin), requiredAnimations);
        }
        catch (InvalidOperationException error)
        {
            // JsonDocument can defer decoding malformed UTF-16 escapes until a string is read.
            throw new InvalidDataException("Invalid GLB JSON string.", error);
        }
    }

    private static void ValidateGlbJson(ReadOnlyMemory<byte> json, uint binarySize, IReadOnlyCollection<string>? requiredAnimations)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("asset", out var asset) ||
            asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("version", out var version) ||
            version.ToString() != "2.0" || !root.TryGetProperty("buffers", out var buffers) ||
            buffers.ValueKind != JsonValueKind.Array || buffers.GetArrayLength() != 1 ||
            !root.TryGetProperty("meshes", out var meshes) || meshes.ValueKind != JsonValueKind.Array ||
            meshes.GetArrayLength() == 0)
            throw new InvalidDataException("Expected glTF 2.0 mesh data with one embedded buffer.");
        var buffer = buffers[0];
        if (buffer.ValueKind != JsonValueKind.Object || !buffer.TryGetProperty("byteLength", out var length) ||
            length.ValueKind != JsonValueKind.Number || !length.TryGetInt32(out var size) || size < 1 ||
            binarySize % 4 != 0 || binarySize - (long)size is < 0 or > 3)
            throw new InvalidDataException("GLB buffer length does not match its binary chunk.");
        CheckEmbedded(root);
        if (requiredAnimations is { Count: > 0 })
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (root.TryGetProperty("animations", out var animations) && animations.ValueKind == JsonValueKind.Array)
                foreach (var clip in animations.EnumerateArray())
                    if (clip.ValueKind == JsonValueKind.Object && clip.TryGetProperty("name", out var name) &&
                        name.ValueKind == JsonValueKind.String && !names.Add(name.GetString()!))
                        throw new InvalidDataException($"Ambiguous GLB animation '{name.GetString()}'.");
            foreach (var name in requiredAnimations)
                if (!names.Contains(name)) throw new InvalidDataException($"Missing GLB animation '{name}'.");
        }
    }

    private static void CheckEmbedded(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) CheckEmbedded(child);
        if (element.ValueKind != JsonValueKind.Object) return;
        foreach (var property in element.EnumerateObject())
        {
            if (property.NameEquals("uri")) throw new InvalidDataException("External GLB resources are unsupported.");
            CheckEmbedded(property.Value);
        }
    }

    internal static IReadOnlyDictionary<string, byte[]> Prepare(StoryboardDocument document, string root) =>
        Prepare(document, file => StoryboardLocalFiles.SafePath(root, file.Path, file.Extension));

    internal static IReadOnlyDictionary<string, byte[]> Prepare(StoryboardDocument document, Func<StageFile, string> resolve)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long bytes = 0, pixels = 0;
        foreach (var file in document.StageFiles)
        {
            try
            {
                var data = StoryboardLocalFiles.Read(resolve(file), Limit(file.Extension));
                if ((bytes += data.Length) > MaxBytes) throw new InvalidDataException("Stage file budget exceeded.");
                Validate(data, file.Extension, file.Animations);
                if (file.Extension == ".png")
                {
                    var size = StoryboardAttachment.ReadPngSize(data, file.Path);
                    if ((pixels += (long)size.Width * size.Height) > 16 * 1024 * 1024)
                        throw new InvalidDataException("Stage texture pixel budget exceeded.");
                }
                result.Add(file.Path, data);
            }
            catch (Exception e) when (StoryboardAttachmentException.IsReadFailure(e) || e is JsonException or DecoderFallbackException)
            {
                throw new StoryboardAttachmentException(new("UVSB100", document.SourceName, file.Point.Line,
                    file.Point.Column, file.ObjectId, $"{file.Path}: {e.Message}"));
            }
        }
        return result;
    }
}
