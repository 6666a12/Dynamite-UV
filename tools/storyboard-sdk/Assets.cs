using System.Text;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public readonly record struct ImageInfo(int Width, int Height);

public abstract class ImageRef
{
    private protected ImageRef(string id) => Id = id;
    public string Id { get; }
}

public sealed class AssetRef : ImageRef
{
    internal AssetRef(AssetRegistry owner, string id, AssetSnapshot<ImageInfo> snapshot, SourceCall? call) : base(id) =>
        (Owner, Snapshot, Call) = (owner, snapshot, call);
    internal AssetRegistry Owner { get; }
    internal AssetSnapshot<ImageInfo> Snapshot { get; }
    internal SourceCall? Call { get; }
    internal ImageInfo Info => Snapshot.Info;
}

public readonly record struct VideoInfo(StoryboardVideoCodec Codec, int Width, int Height,
    int FrameRateNumerator, int FrameRateDenominator, int FrameCount)
{
    public double FramesPerSecond => (double)FrameRateNumerator / FrameRateDenominator;
    public double DurationSeconds => (double)FrameCount * FrameRateDenominator / FrameRateNumerator;
}

public sealed class VideoRef
{
    internal VideoRef(AssetRegistry owner, string id, AssetSnapshot<StoryboardVideoMetadata> snapshot, SourceCall? call) =>
        (Owner, Id, Snapshot, Call) = (owner, id, snapshot, call);
    public string Id { get; }
    internal AssetRegistry Owner { get; }
    internal AssetSnapshot<StoryboardVideoMetadata> Snapshot { get; }
    internal SourceCall? Call { get; }
}

internal sealed record AssetFile(string RelativePath, string SnapshotPath, int MaxBytes)
{
    internal const string ExportPrefix = "assets/";
    internal string ExportRelativePath => ExportPrefix + RelativePath;
}

internal sealed record AssetSnapshot<T>(AssetFile File, T Info);

public sealed class AssetRegistry
{
    private readonly string _snapshotDirectory;
    private readonly Dictionary<string, AssetRef> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SourceCall?> _regionIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AssetSnapshot<ImageInfo>> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, VideoRef> _videosById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AssetSnapshot<StoryboardVideoMetadata>> _videosByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _pathComponents = new(StringComparer.OrdinalIgnoreCase);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal AssetRegistry(BuildState state, string snapshotDirectory) => (State, _snapshotDirectory) = (state, snapshotDirectory);
    internal BuildState State { get; }

    public AssetRef Register(string id, string relativePath)
    {
        State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        ValidateId(id, call);
        if (relativePath is null)
            throw AuthorErrors.Create(BuildPhase.Generate, "An asset needs a project-relative PNG path.", call, objectId: id);
        if (_regionIds.TryGetValue(id, out var priorRegion))
            throw AuthorErrors.Create(BuildPhase.Generate, $"Image ID '{id}' is already assigned to a region.", call, priorRegion, id);
        if (_byId.TryGetValue(id, out var prior))
        {
            if (StringComparer.Ordinal.Equals(prior.Snapshot.File.RelativePath, relativePath)) return prior;
            throw AuthorErrors.Create(BuildPhase.Generate, $"Image ID '{id}' cannot refer to two different paths.", call, prior.Call, id);
        }
        if (_byId.Count >= StoryboardLimits.MaxAssetCount)
            throw AuthorErrors.Create(BuildPhase.Generate, $"An author build may register at most {StoryboardLimits.MaxAssetCount} whole-image IDs.", call, objectId: id);
        CheckExportToken(id, relativePath, call);
        try
        {
            ValidateAssetPath(relativePath, ".png");
            if (!_byPath.TryGetValue(relativePath, out var snapshot))
            {
                var source = _stageFiles.GetValueOrDefault(AssetFile.ExportPrefix + relativePath)?.SnapshotPath
                    ?? StoryboardLocalFiles.SafePath(State.ProjectDirectory, relativePath, ".png");
                var bytes = StoryboardLocalFiles.Read(source, StoryboardAttachment.MaxPngBytes);
                var size = StoryboardAttachment.ReadPngSize(bytes, relativePath);
                var saved = Path.Combine(_snapshotDirectory, $"{_byPath.Count}.png");
                File.WriteAllBytes(saved, bytes);
                snapshot = new(new(relativePath, saved, StoryboardAttachment.MaxPngBytes), new(size.Width, size.Height));
                _byPath.Add(relativePath, snapshot);
            }
            var handle = new AssetRef(this, id, snapshot, call);
            _byId.Add(id, handle);
            return handle;
        }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
        {
            throw AuthorErrors.Create(BuildPhase.Generate, $"Cannot register '{relativePath}': {error.Message}", call, objectId: id);
        }
    }

    public VideoRef RegisterVideo(string id, string relativeMp4)
    {
        State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        ValidateId(id, call);
        if (relativeMp4 is null)
            throw AuthorErrors.Create(BuildPhase.Generate, "A video asset needs a project-relative MP4 path.", call, objectId: id);
        if (_videosById.TryGetValue(id, out var prior))
        {
            if (StringComparer.Ordinal.Equals(prior.Snapshot.File.RelativePath, relativeMp4)) return prior;
            throw AuthorErrors.Create(BuildPhase.Generate, $"Video asset ID '{id}' cannot refer to two different paths.", call, prior.Call, id);
        }
        if (_videosById.Count >= StoryboardVideoLimits.MaxAssetCount)
            throw AuthorErrors.Create(BuildPhase.Generate, $"An author build may register at most {StoryboardVideoLimits.MaxAssetCount} video asset IDs.", call, objectId: id);
        CheckExportToken(id, relativeMp4, call);
        try
        {
            ValidateAssetPath(relativeMp4, ".mp4");
            if (!_videosByPath.TryGetValue(relativeMp4, out var snapshot))
            {
                var source = StoryboardLocalFiles.SafePath(State.ProjectDirectory, relativeMp4, ".mp4");
                var saved = Path.Combine(_snapshotDirectory, $"{_videosByPath.Count}.mp4");
                BuildFiles.CopyRegular(source, saved, StoryboardVideoLimits.MaxFileBytes, State.Cancellation);
                // Validate the bytes that will actually ship, never probe one file and later copy another.
                using var stream = StoryboardLocalFiles.Open(saved, StoryboardVideoLimits.MaxFileBytes, out _);
                var metadata = StoryboardMp4Probe.Probe(stream, State.Cancellation);
                snapshot = new(new(relativeMp4, saved, StoryboardVideoLimits.MaxFileBytes), metadata);
                _videosByPath.Add(relativeMp4, snapshot);
            }
            var handle = new VideoRef(this, id, snapshot, call);
            _videosById.Add(id, handle);
            return handle;
        }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
        {
            State.Cancellation.ThrowIfCancellationRequested();
            throw AuthorErrors.Create(BuildPhase.Generate, $"Cannot register video '{relativeMp4}': {error.Message}", call, objectId: id);
        }
    }

    private static void CheckExportToken(string id, string relativePath, SourceCall? call)
    {
        if (!UvsbTokens.FitsQuotedToken(relativePath, AssetFile.ExportPrefix.Length))
            throw AuthorErrors.Create(BuildPhase.Generate,
                $"Asset export path exceeds the KDL token length of {StoryboardLimits.MaxTokenLength} including quotes and escapes.", call, objectId: id);
    }

    private void ValidateAssetPath(string relativePath, string extension)
    {
        StrictUtf8.GetByteCount(relativePath);
        var parts = StoryboardLocalFiles.ValidatePath(AssetFile.ExportPrefix + relativePath, extension);
        StoryboardLocalFiles.ValidatePath(relativePath, extension);
        // A shared export namespace compares every directory prefix as well as the leaf.
        // Foo/a.png and foo/b.mp4 would otherwise differ on case-sensitive and insensitive filesystems.
        var prefix = "";
        foreach (var segment in parts)
        {
            prefix = prefix.Length == 0 ? segment : prefix + "/" + segment;
            if (_pathComponents.TryGetValue(prefix, out var existing) && !StringComparer.Ordinal.Equals(prefix, existing))
                throw new InvalidDataException($"Asset path '{relativePath}' has a case collision with '{existing}'.");
            _pathComponents.TryAdd(prefix, prefix);
        }
    }

    private readonly Dictionary<string, AssetFile> _stageFiles = new(StringComparer.Ordinal);
    private long _stageBytes;

    public string RegisterStageFile(string path)
    {
        State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        try
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var max = StageResources.Limit(ext);
            ValidateAssetPath(path, ext);
            var export = AssetFile.ExportPrefix + path;
            if (_stageFiles.ContainsKey(export)) return export;
            if (_stageFiles.Count >= StoryboardLimits.MaxAssetCount) throw new InvalidDataException("Too many stage files.");
            var source = _byPath.GetValueOrDefault(path)?.File.SnapshotPath
                ?? StoryboardLocalFiles.SafePath(State.ProjectDirectory, path, ext);
            var data = StoryboardLocalFiles.Read(source, max);
            if (_stageBytes + data.Length > StageResources.MaxBytes) throw new InvalidDataException("Stage file budget exceeded.");
            StageResources.Validate(data, ext);
            var saved = Path.Combine(_snapshotDirectory, $"stage-{_stageFiles.Count}{ext}");
            File.WriteAllBytes(saved, data);
            _stageFiles.Add(export, new(path, saved, max));
            _stageBytes += data.Length;
            return export;
        }
        catch (Exception e) when (StoryboardAttachmentException.IsReadFailure(e) || e is System.Text.Json.JsonException)
        {
            throw AuthorErrors.Create(BuildPhase.Generate, $"Cannot register '{path}': {e.Message}", call);
        }
    }

    public AssetRef Image(string id)
    {
        State.AssertAuthoring();
        return id is not null && _byId.TryGetValue(id, out var image) ? image :
            throw AuthorErrors.Create(BuildPhase.Generate, $"Unknown registered image '{id}'.", objectId: id);
    }

    public ImageInfo Info(AssetRef image)
    {
        State.AssertAuthoring();
        if (!Owns(image)) throw AuthorErrors.Create(BuildPhase.Generate, "Image handle belongs to a different build.");
        return image.Info;
    }

    public VideoInfo Info(VideoRef video)
    {
        State.AssertAuthoring();
        if (!Owns(video)) throw AuthorErrors.Create(BuildPhase.Generate, "Video handle belongs to a different build.");
        var info = video.Snapshot.Info;
        return new(info.Codec, info.Width, info.Height, info.FrameRateNumerator, info.FrameRateDenominator, info.FrameCount);
    }

    internal IReadOnlyList<(string Id, AssetFile File)> ResolveOutput(StoryboardDocument document)
    {
        var files = new List<(string Id, AssetFile File)>();
        foreach (var image in document.AssetDeclarations)
            Add("Image", image.Id, image.Path, image.Point, _byId.GetValueOrDefault(image.Id)?.Snapshot.File);
        foreach (var (video, point) in document.VideoAssetDeclarations)
            Add("Video", video.Id, video.Path, point, _videosById.GetValueOrDefault(video.Id)?.Snapshot.File);
        foreach (var stage in document.StageFiles)
            Add("Stage", stage.ObjectId, stage.Path, stage.Point, _stageFiles.GetValueOrDefault(stage.Path));
        return files.OrderBy(entry => entry.Id, StringComparer.Ordinal).ToArray();

        void Add(string kind, string id, string path, SourcePoint point, AssetFile? file)
        {
            State.Cancellation.ThrowIfCancellationRequested();
            var problem = file is null ? $"{kind} asset '{id}' was not registered."
                : !StringComparer.Ordinal.Equals(path, file.ExportRelativePath)
                    ? $"{kind} asset '{id}' must use its registered export path '{file.ExportRelativePath}'." : null;
            if (problem is not null)
                throw new StoryboardAttachmentException(new("UVSDK004", document.SourceName, point.Line, point.Column, id, problem));
            files.Add((id, file!));
        }
    }

    internal void CheckOutputMedia(StoryboardDocument document)
    {
        var sizes = new Dictionary<string, StoryboardTextureSize>(StringComparer.Ordinal);
        foreach (var image in document.AssetDeclarations)
        {
            var info = _byId[image.Id].Info;
            sizes.Add(image.Id, new(info.Width, info.Height));
        }
        StoryboardScenePreflight.CheckAttachmentImages(document, sizes, State.Cancellation);
        if (document.StageFiles.Length > 0)
            StageResources.Prepare(document, file => _stageFiles[file.Path].SnapshotPath);
        foreach (var (clip, point) in document.VideoClipDeclarations)
        {
            State.Cancellation.ThrowIfCancellationRequested();
            var video = _videosById[clip.AssetId];
            StoryboardVideoPreflight.CheckSourceBounds(document, clip, point, video.Snapshot.File.ExportRelativePath, video.Snapshot.Info);
        }
    }

    internal bool Owns(AssetRef? image) => ReferenceEquals(image?.Owner, this);
    internal bool Owns(VideoRef? video) => ReferenceEquals(video?.Owner, this);

    internal void ReserveRegionId(string id, SourceCall? call = null)
    {
        if (_byId.TryGetValue(id, out var asset))
            throw AuthorErrors.Create(BuildPhase.Generate, $"Image ID '{id}' is already assigned to a whole image.", call, asset.Call, id);
        if (!_regionIds.TryAdd(id, call))
            throw AuthorErrors.Create(BuildPhase.Generate, $"Region ID '{id}' is already declared.", call, _regionIds[id], id);
    }

    internal static void ValidateId(string id, SourceCall? call = null)
    {
        if (!StoryboardDecoder.IsValidId(id))
            throw AuthorErrors.Create(BuildPhase.Generate, "An ID must be 1–128 characters without outer whitespace, controls or formatting characters.", call, objectId: id);
        try { StrictUtf8.GetByteCount(id); }
        catch (EncoderFallbackException) { throw AuthorErrors.Create(BuildPhase.Generate, "An ID must encode as valid UTF-8.", call, objectId: id); }
    }
}
