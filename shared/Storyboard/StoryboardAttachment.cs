using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>One local binding index. No chart-specific work is done while reading it.</summary>
public static class StoryboardAttachmentIndex
{
    public const string SourceName = "storyboard/index.json";
    public const int MaxIndexBytes = 64 * 1024;

    internal static Dictionary<string, string> Read(string packRoot)
    {
        var root = Path.Combine(packRoot, "storyboard");
        try
        {
            if (!StoryboardLocalFiles.Exists(root, directory: true)) return new(StringComparer.Ordinal);
            StoryboardLocalFiles.CheckDirectoryChain(root);
            var path = Path.Combine(root, "index.json");
            if (!StoryboardLocalFiles.Exists(path)) return new(StringComparer.Ordinal);
            return Decode(StoryboardLocalFiles.Read(path, MaxIndexBytes));
        }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error) && error is not StoryboardAttachmentException)
        {
            throw Invalid(error.Message);
        }
    }

    /// <summary>Strict, case-sensitive binding projection. Does not open scripts or assets.</summary>
    public static Dictionary<string, string> Decode(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxIndexBytes) throw Invalid("Invalid Storyboard index size.");
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw Invalid("Storyboard index must be an object.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var charts = default(JsonElement);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                var pointer = "/" + PointerPart(property.Name);
                if (!seen.Add(property.Name)) throw Invalid($"Duplicate Storyboard index field '{property.Name}'.", pointer);
                if (property.Name == "version" && property.Value.ValueKind == JsonValueKind.Number &&
                    property.Value.TryGetInt32(out var version) && version == 0) continue;
                if (property.Name == "charts" && property.Value.ValueKind == JsonValueKind.Object) charts = property.Value;
                else throw Invalid($"Invalid Storyboard index field '{property.Name}'.", pointer);
            }
            if (!seen.Contains("version") || charts.ValueKind != JsonValueKind.Object)
                throw Invalid("Storyboard index requires version 0 and charts.");
            foreach (var entry in charts.EnumerateObject())
            {
                var pointer = BindingPointer(entry.Name);
                if (entry.Value.ValueKind != JsonValueKind.String || entry.Value.GetString() is not { Length: > 0 } file || !bindings.TryAdd(entry.Name, file))
                    throw Invalid($"Invalid or duplicate Storyboard chart binding '{entry.Name}'.", pointer);
                try { StoryboardLocalFiles.ValidatePath(file, ".uvsb"); }
                catch (InvalidDataException error) { throw Invalid(error.Message, pointer); }
            }
            return bindings;
        }
        catch (JsonException error)
        {
            throw new StoryboardAttachmentException(new("UVSB100", SourceName,
                (int)(error.LineNumber ?? 0) + 1, (int)(error.BytePositionInLine ?? 0) + 1, null, error.Message));
        }
        catch (InvalidOperationException)
        {
            // JsonDocument validates grammar before lazily unescaping strings, including property names.
            throw Invalid("Storyboard index contains an invalid Unicode string.");
        }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error) && error is not StoryboardAttachmentException)
        {
            throw Invalid(error.Message);
        }
    }

    internal static string BindingPointer(string id) => "/charts/" + PointerPart(id);
    private static string PointerPart(string value) => value.Replace("~", "~0", StringComparison.Ordinal)
        .Replace("/", "~1", StringComparison.Ordinal);

    private static StoryboardAttachmentException Invalid(string message, string? pointer = null) =>
        new(new StoryboardDiagnostic("UVSB100", SourceName, 1, 1, null, message) { JsonPointer = pointer });
}

/// <summary>Shared source, PNG and video metadata preflight, before chart context or renderer allocation.</summary>
internal static class StoryboardAttachment
{
    internal const int MaxPngBytes = 16 * 1024 * 1024;

    internal static StoryboardDocument ReadSource(string absolutePath, string sourceName, out long sourceBytes, out double readMs, out double parseMs)
    {
        var start = Stopwatch.GetTimestamp();
        string text;
        try
        {
            StoryboardLocalFiles.CheckDirectoryChain(Path.GetDirectoryName(absolutePath)!);
            if (!Path.GetExtension(absolutePath).Equals(".uvsb", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Storyboard source requires a .uvsb file.");
            text = StoryboardLocalFiles.ReadUtf8Source(absolutePath, out sourceBytes);
        }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
        {
            throw new StoryboardAttachmentException(new(error is StoryboardFileSizeException ? "UVSB002" : "UVSB001",
                sourceName, 1, 1, null, error.Message));
        }
        readMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        start = Stopwatch.GetTimestamp();
        var document = Require(StoryboardDocument.Parse(text, sourceName));
        parseMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return document;
    }

    internal static PreparedStoryboard Prepare(string packRoot, string script, Action<StoryboardDiagnostic>? reportPlaybackVideoError = null,
        bool skipVideoMedia = false)
    {
        var root = Path.Combine(packRoot, "storyboard");
        var sourceName = "storyboard/" + script;
        string scriptPath;
        try
        {
            StoryboardLocalFiles.CheckDirectoryChain(root);
            scriptPath = StoryboardLocalFiles.SafePath(root, script, ".uvsb");
        }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
        {
            throw new StoryboardAttachmentException(new("UVSB001", sourceName, 1, 1, null, error.Message));
        }
        var document = ReadSource(scriptPath, sourceName, out var sourceBytes, out var readMs, out var parseMs);
        var sources = new Dictionary<string, StoryboardPngSource>(StringComparer.OrdinalIgnoreCase);
        var sourcesById = new Dictionary<string, StoryboardPngSource>(StringComparer.Ordinal);
        var dimensions = new Dictionary<string, StoryboardTextureSize>(StringComparer.Ordinal);
        var scriptDir = Path.GetDirectoryName(scriptPath)!;
        var start = Stopwatch.GetTimestamp();
        Span<byte> header = stackalloc byte[33];
        foreach (var asset in document.AssetDeclarations)
        {
            try
            {
                var path = StoryboardLocalFiles.SafePath(scriptDir, asset.Path, ".png");
                if (sources.TryGetValue(path, out var source))
                {
                    if (!StringComparer.Ordinal.Equals(path, source.Path))
                        throw new InvalidDataException($"Case-colliding texture paths '{source.Path}' and '{path}'.");
                }
                else
                {
                    using var stream = StoryboardLocalFiles.Open(path, MaxPngBytes, out var length);
                    stream.ReadExactly(header);
                    source = new(path, length, ReadPngSize(header, asset.Path));
                    sources.Add(path, source);
                }
                dimensions.Add(asset.Id, source.Size);
                sourcesById.Add(asset.Id, source);
            }
            catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
            {
                throw new StoryboardAttachmentException(new("UVSB101", sourceName, asset.Point.Line, asset.Point.Column,
                    asset.Id, $"Asset '{asset.Path}': {error.Message}"));
            }
        }
        var videos = skipVideoMedia ? Array.Empty<StoryboardPreparedVideoClip>() :
            StoryboardVideoPreflight.Prepare(document, scriptDir, reportPlaybackVideoError);
        var stageData = StageResources.Prepare(document, scriptDir);
        return new(document, sourcesById, dimensions, sourceBytes, readMs, parseMs, Stopwatch.GetElapsedTime(start).TotalMilliseconds,
            scriptDir) { VideoClips = videos, StageData = stageData };
    }

    internal static StoryboardTextureSize ReadPngSize(ReadOnlySpan<byte> bytes, string file)
    {
        if (bytes.Length < 33 || BinaryPrimitives.ReadUInt64BigEndian(bytes) != 0x89504e470d0a1a0aUL ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]) != 13 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException($"Invalid PNG header for Storyboard asset '{file}'");
        var width = BinaryPrimitives.ReadInt32BigEndian(bytes[16..]);
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes[20..]);
        if (width is <= 0 or > StoryboardLimits.MaxTextureDimension || height is <= 0 or > StoryboardLimits.MaxTextureDimension)
            throw new InvalidDataException($"Storyboard PNG '{file}' exceeds dimension limit {StoryboardLimits.MaxTextureDimension}");
        var depth = bytes[24];
        if (bytes[25] switch { 0 => depth is not (1 or 2 or 4 or 8 or 16), 3 => depth is not (1 or 2 or 4 or 8),
            2 or 4 or 6 => depth is not (8 or 16), _ => true } || bytes[26] != 0 || bytes[27] != 0 || bytes[28] > 1)
            throw new InvalidDataException($"Unsupported PNG encoding for Storyboard asset '{file}'");
        return new(width, height);
    }

    internal static T Require<T>(StoryboardResult<T> result) where T : class =>
        result.Value ?? throw new StoryboardAttachmentException(result.Diagnostic!);
}

internal sealed class StoryboardAttachmentException(StoryboardDiagnostic diagnostic) : IOException(diagnostic.ToString())
{
    internal StoryboardDiagnostic Diagnostic { get; } = diagnostic;

    internal static bool IsReadFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or NotSupportedException;
}

internal sealed record PreparedStoryboard(StoryboardDocument Document, Dictionary<string, StoryboardPngSource> Sources,
    Dictionary<string, StoryboardTextureSize> Sizes, long SourceBytes, double ReadMs, double ParseMs, double AssetPreflightMs,
    string ScriptDirectory)
{
    internal IReadOnlyList<StoryboardPreparedVideoClip> VideoClips { get; init; } = Array.Empty<StoryboardPreparedVideoClip>();

    internal IReadOnlyDictionary<string, byte[]> StageData { get; init; } = new Dictionary<string, byte[]>();
    internal LoadedStoryboard Compile(V2BpmTimeline? timeline, double audioDuration)
    {
        var start = Stopwatch.GetTimestamp();
        var sampler = StoryboardAttachment.Require(StoryboardSampler.Compile(Document, Sizes, timeline));
        // Keep the per-instance input budget even when a world reuses its imported prototype.
        long importBytes = 0;
        foreach (var pose in sampler.InitialStages)
        foreach (var part in pose.Stage.Parts)
            if (part.Model is { } path && (importBytes += StageData[path].Length) > 2L * StageResources.MaxBytes)
            {
                var file = Document.StageFiles.First(f => f.Path == path);
                throw new StoryboardAttachmentException(new("UVSB002", Document.SourceName, file.Point.Line,
                    file.Point.Column, part.Id, "Total GLB instance input exceeds 128 MiB."));
            }
        var end = sampler.PlaybackEndSeconds(audioDuration);
        foreach (var clip in Document.VideoClips) end = Math.Max(end, clip.EndSeconds);
        var plan = StoryboardTexturePlan.Build(sampler, Sources, end);
        return new(Document, sampler, plan, SourceBytes, ReadMs, ParseMs, AssetPreflightMs, Stopwatch.GetElapsedTime(start).TotalMilliseconds,
            ScriptDirectory, end) { VideoClips = VideoClips, StageData = StageData };
    }
}

internal static class StoryboardPlaybackTiming
{
    // A backdrop-only attachment has no timed drawables but remains mounted for the recording.
    internal static double DisplayEnd(double authoredEnd, double recordingDuration) =>
        authoredEnd > 0 ? authoredEnd : recordingDuration;
}

internal sealed record LoadedStoryboard(StoryboardDocument Document, StoryboardSampler Sampler,
    StoryboardTexturePlan TexturePlan, long SourceBytes, double ReadMs, double ParseMs, double AssetPreflightMs, double CompileMs,
    string ScriptDirectory, double PlaybackEndSeconds)
{
    internal IReadOnlyList<StoryboardPreparedVideoClip> VideoClips { get; init; } = Array.Empty<StoryboardPreparedVideoClip>();

    internal IReadOnlyDictionary<string, byte[]> StageData { get; init; } = new Dictionary<string, byte[]>();
    internal LoadedStoryboard WithoutStageData() => StageData.Count == 0 ? this
        : this with { StageData = System.Collections.ObjectModel.ReadOnlyDictionary<string, byte[]>.Empty };

    /// <summary>Probes only referenced videos; does not touch the sampler, texture plan, or any engine state.</summary>
    internal (IReadOnlyList<StoryboardPreparedVideoClip> Clips, IReadOnlyList<StoryboardDiagnostic> Diagnostics)
        PreparePlaybackVideos(CancellationToken cancellationToken) =>
        StoryboardVideoPreflight.PreparePlayback(Document, ScriptDirectory, cancellationToken);
}
