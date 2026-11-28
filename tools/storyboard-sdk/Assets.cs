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
    internal AssetRef(AssetRegistry owner, string id, AssetSnapshot snapshot, SourceCall? call) : base(id) =>
        (Owner, Snapshot, Call) = (owner, snapshot, call);
    internal AssetRegistry Owner { get; }
    internal AssetSnapshot Snapshot { get; }
    internal SourceCall? Call { get; }
    internal const string ExportPrefix = "assets/";
    internal string SourceRelativePath => Snapshot.RelativePath;
    internal string ExportRelativePath => ExportPrefix + SourceRelativePath;
    internal ImageInfo Info => Snapshot.Info;
}

internal sealed record AssetSnapshot(string RelativePath, string SnapshotPath, ImageInfo Info);

public sealed class AssetRegistry
{
    private readonly string _snapshotDirectory;
    private readonly Dictionary<string, AssetRef> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SourceCall?> _regionIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AssetSnapshot> _byPath = new(StringComparer.OrdinalIgnoreCase);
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
            if (StringComparer.Ordinal.Equals(prior.SourceRelativePath, relativePath)) return prior;
            throw AuthorErrors.Create(BuildPhase.Generate, $"Image ID '{id}' cannot refer to two different paths.", call, prior.Call, id);
        }
        if (_byId.Count >= StoryboardLimits.MaxAssetCount)
            throw AuthorErrors.Create(BuildPhase.Generate, $"An author build may register at most {StoryboardLimits.MaxAssetCount} whole-image IDs.", call, objectId: id);
        if (!SceneSerializer.FitsQuotedToken(relativePath, AssetRef.ExportPrefix.Length))
            throw AuthorErrors.Create(BuildPhase.Generate,
                $"Asset export path exceeds the KDL token length of {StoryboardLimits.MaxTokenLength} including quotes and escapes.", call, objectId: id);
        try
        {
            StrictUtf8.GetByteCount(relativePath);
            var parts = StoryboardLocalFiles.ValidatePath(AssetRef.ExportPrefix + relativePath, ".png");
            StoryboardLocalFiles.ValidatePath(relativePath, ".png");
            // Compare every directory prefix as well as the leaf. Foo/a.png and foo/b.png
            // would otherwise export differently on case-sensitive and insensitive filesystems.
            var prefix = "";
            foreach (var segment in parts)
            {
                prefix = prefix.Length == 0 ? segment : prefix + "/" + segment;
                if (_pathComponents.TryGetValue(prefix, out var existing) && !StringComparer.Ordinal.Equals(prefix, existing))
                    throw new InvalidDataException($"Asset path '{relativePath}' has a case collision with '{existing}'.");
                _pathComponents.TryAdd(prefix, prefix);
            }

            if (!_byPath.TryGetValue(relativePath, out var snapshot))
            {
                var source = StoryboardLocalFiles.SafePath(State.ProjectDirectory, relativePath, ".png");
                var bytes = StoryboardLocalFiles.Read(source, StoryboardAttachment.MaxPngBytes);
                var size = StoryboardAttachment.ReadPngSize(bytes, relativePath);
                var saved = Path.Combine(_snapshotDirectory, $"{_byPath.Count}.png");
                File.WriteAllBytes(saved, bytes);
                snapshot = new(relativePath, saved, new(size.Width, size.Height));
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

    internal bool Owns(AssetRef? image) => ReferenceEquals(image?.Owner, this);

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
