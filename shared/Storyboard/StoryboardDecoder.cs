using System.Globalization;
using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Validates storyboard semantics without filesystem or renderer dependencies.</summary>
internal sealed class StoryboardDecoder
{
    private const int MaxMediaMilliseconds = 86_400_000;
    private const float MaxMeasure = 1_000_000;
    private const float MaxScale = 1_000_000;
    private readonly Dictionary<string, bool> _images = new(StringComparer.Ordinal);
    private readonly HashSet<string> _objects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FragmentDeclaration> _fragments = new(StringComparer.Ordinal);
    private readonly StoryboardCustomEasings _customEasings = new();
    // Index a trie by (parent ID, segment) rather than keeping a string for every full prefix.
    private readonly Dictionary<PathSegment, (string Spelling, int Id, bool IsFile)> _pathSpellings = new(new PathSegmentComparer());
    private int _assetCount;
    private int _repeatCount;

    internal static StoryboardDocument Decode(List<KdlNode> nodes, string sourceName) =>
        new StoryboardDecoder().DecodeDocument(nodes, sourceName);

    private StoryboardDocument DecodeDocument(List<KdlNode> nodes, string sourceName)
    {
        if (nodes.Count == 0 || nodes[0].Name != "storyboard")
            throw new StoryboardError("UVSB010", nodes.Count == 0 ? new(1, 1) : nodes[0].Point,
                null, "First node must be 'storyboard 0'.");
        var header = new NodeInput(nodes[0], null);
        header.Arity(1);
        if (header.Argument(0) is not { Kind: KdlKind.Integer, Text: "0" })
            throw header.Error(header.Argument(0).Point, "Only storyboard version 0 is supported.", "UVSB010");
        header.Leaf();

        // Index headers first so references can precede their definitions. Decode each body
        // once in source order with its own object namespace.
        foreach (var node in nodes)
            if (node.Name == "fragment") IndexFragment(node);

        var assets = new List<AssetDeclaration>();
        var regions = new List<RegionDeclaration>();
        var videoAssets = new Dictionary<string, VideoAssetDeclaration>(StringComparer.Ordinal);
        var videoClips = new List<VideoClipDeclaration>();
        var hud = new List<HudDeclaration>();
        var roots = new List<SceneNode>();
        var particleTemplates = new Dictionary<string, SceneNode>(StringComparer.Ordinal);
        StoryboardBackdrop? backdrop = null;
        for (var i = 1; i < nodes.Count; i++)
        {
            var node = nodes[i];
            switch (node.Name)
            {
                case "asset": assets.Add(ReadAsset(node)); break;
                case "region": regions.Add(ReadRegion(node)); break;
                case "hud": hud.Add(ReadHud(node)); break;
                case "video-asset": ReadVideoAsset(node, videoAssets); break;
                case "video":
                    if (videoClips.Count >= StoryboardVideoLimits.MaxClipCount)
                        throw new StoryboardError("UVSB002", node.Point, null, "Video clip count limit exceeded.");
                    videoClips.Add(ReadVideoClip(node));
                    break;
                case "backdrop":
                    if (backdrop.HasValue)
                        throw new NodeInput(node, null).Error(node.Point, "Duplicate backdrop declaration.");
                    backdrop = ReadBackdrop(node);
                    break;
                case "fragment": ReadFragmentBody(_fragments[node.Arguments[0].Text]); break;
                case "particle-template":
                    var template = ReadEmitter(Identified(node, null), template: true);
                    if (!particleTemplates.TryAdd(template.Id, template))
                        throw new StoryboardError("UVSB090", node.Point, template.Id, "Duplicate particle template ID.");
                    break;
                default: roots.Add(ReadScene(node, null, null, null, _objects)); break;
            }
        }
        foreach (var region in regions)
            if (!_images.TryGetValue(region.AssetId, out var isAsset) || !isAsset)
                throw new StoryboardError("UVSB030", region.Point, region.Id,
                    $"Region asset '{region.AssetId}' must refer to a declared whole image.");
        foreach (var root in roots)
            ValidateReferences(root);
        foreach (var template in particleTemplates.Values)
            ValidateReferences(template);
        var particles = ParticleGraph.Build(particleTemplates, roots);
        var fragments = _fragments.Values.Select(declaration => declaration.Definition).ToArray();
        foreach (var fragment in fragments)
        {
            try
            {
                foreach (var child in fragment.Children) ValidateReferences(child);
            }
            catch (StoryboardError error)
            {
                error.AddFragmentContext(fragment.Id);
                throw;
            }
        }
        var sortedVideos = videoClips.OrderBy(entry => entry.Clip.AtMilliseconds).ToArray();
        var previousUntil = 0;
        foreach (var (clip, point) in sortedVideos)
        {
            if (!videoAssets.ContainsKey(clip.AssetId))
                throw new StoryboardError("UVSB070", point, clip.Id, $"Unknown video asset '{clip.AssetId}'.");
            if (clip.AtMilliseconds < previousUntil)
                throw new StoryboardError("UVSB070", point, clip.Id, "Video intervals cannot overlap on the single video track.");
            previousUntil = clip.UntilMilliseconds;
        }
        CheckHudWindows(hud);
        return new StoryboardDocument(sourceName, assets.ToArray(), regions.ToArray(), Sort(roots), fragments,
            backdrop ?? new(StoryboardBackdropMode.Keep, new(0x10, 0x13, 0x1a)), videoAssets.Values.ToArray(), sortedVideos,
            hud.ToArray(), particles) { StageFiles = _stageFiles.Values.ToArray() };
    }

    private sealed record FragmentDeclaration(StoryboardFragment Definition, List<KdlNode> Body);

    private void IndexFragment(KdlNode node)
    {
        var input = Identified(node, null);
        var id = input.ObjectId!;
        try
        {
            var clock = ReadClock(input);
            var duration = ReadDuration(input, clock);
            var body = input.NonEmptyBlock();
            var definition = new StoryboardFragment(id, clock, duration, CountNodes(body));
            if (!_fragments.TryAdd(id, new(definition, body)))
                throw input.Error(input.Argument(0).Point, $"Duplicate fragment ID '{id}'.", "UVSB060");
        }
        catch (StoryboardError error)
        {
            error.AddFragmentContext(id);
            throw;
        }

        static int CountNodes(List<KdlNode> body)
        {
            var count = body.Count;
            foreach (var node in body)
                if (node.Children is { } children) count += CountNodes(children);
            return count;
        }
    }

    private void ReadFragmentBody(FragmentDeclaration declaration)
    {
        var fragment = declaration.Definition;
        try
        {
            var scope = new HashSet<string>(StringComparer.Ordinal);
            var children = new List<SceneNode>(declaration.Body.Count);
            foreach (var child in declaration.Body)
                children.Add(ReadScene(child, fragment.Clock, fragment.Duration, fragment.Id, scope));
            fragment.Children = Sort(children);
            fragment.SceneDepth = Depth(fragment.Children);
        }
        catch (StoryboardError error)
        {
            error.AddFragmentContext(fragment.Id);
            throw;
        }

        static int Depth(SceneNode[] nodes)
        {
            var depth = 0;
            foreach (var node in nodes) depth = Math.Max(depth, 1 + Depth(node.Children));
            return depth;
        }
    }

    private HudDeclaration ReadHud(KdlNode node)
    {
        var input = new NodeInput(node, null);
        input.Arity(1);
        var targetValue = input.Argument(0);
        var name = Text(input, targetValue);
        input = new(node, name);
        if (!StoryboardHudTargetCodec.TryParse(name, out var target))
            throw input.Error(targetValue.Point, $"Unknown HUD target '{name}'.", "UVSB080");
        var clock = ReadClock(input);
        Active? active = null;
        float? opacity = null;
        Vector3? tint = null;
        Key[]? opacityTrack = null, tintTrack = null;
        foreach (var child in input.Block())
        {
            var field = new NodeInput(child, name);
            switch (child.Name)
            {
                case "active" when active is null:
                    active = ReadActive(field, clock, null);
                    break;
                case "base":
                case "track":
                    var isBase = child.Name == "base";
                    field.Arity(isBase ? 2 : 1);
                    var argument = field.Argument(0);
                    var propertyName = Text(field, argument);
                    var property = propertyName switch
                    {
                        "opacity" => Property.Opacity,
                        "tint" => Property.Tint,
                        _ => throw field.Error(argument.Point, $"Unknown HUD property '{propertyName}'.")
                    };
                    if (isBase)
                    {
                        if (property == Property.Opacity ? opacity.HasValue : tint.HasValue)
                            throw field.Error(argument.Point, $"Duplicate HUD base '{propertyName}'.");
                        field.Leaf();
                        var value = PropertyValue(field, field.Argument(1), property);
                        if (property == Property.Opacity) opacity = value.X;
                        else tint = value;
                    }
                    else
                    {
                        ref var track = ref (property == Property.Opacity ? ref opacityTrack : ref tintTrack);
                        if (track is not null)
                            throw field.Error(argument.Point, $"Duplicate HUD track '{propertyName}'.", "UVSB041");
                        track = ReadKeys(field, clock, propertyName, (key, value) => PropertyValue(key, value, property));
                    }
                    break;
                default:
                    throw field.Error(child.Point, $"Unknown, repeated or unsupported '{child.Name}' in 'hud'.");
            }
        }
        if (active is not { } interval)
            throw input.Error(node.Point, "HUD override requires one explicit active interval.");
        if (opacity is null && tint is null && opacityTrack is null && tintTrack is null)
            throw input.Error(node.Point, "HUD override requires at least one base or track.");
        CheckTrackRange(input, opacityTrack, interval, null);
        CheckTrackRange(input, tintTrack, interval, null);
        return new(target, node.Point, clock, interval, new(opacity ?? 1, tint), opacityTrack, tintTrack);
    }

    private static void CheckHudWindows(List<HudDeclaration> windows)
    {
        foreach (var group in windows.GroupBy(window => (window.Target, window.Clock)))
        {
            var previousUntil = ExactBarTime.Zero;
            foreach (var window in group.OrderBy(window => window.Active.From))
            {
                if (window.Active.From < previousUntil)
                    throw new StoryboardError("UVSB080", window.Point, StoryboardHudTargetCodec.ToCanonicalName(window.Target),
                        "HUD active intervals for the same target cannot overlap.");
                previousUntil = window.Active.Until;
            }
        }
    }

    private static StoryboardBackdrop ReadBackdrop(KdlNode node)
    {
        var input = new NodeInput(node, null);
        input.Arity(0);
        var mode = input.Require("mode");
        var result = Text(input, mode) switch
        {
            "keep" => new StoryboardBackdrop(StoryboardBackdropMode.Keep, new(0x10, 0x13, 0x1a)),
            "replace" => new StoryboardBackdrop(StoryboardBackdropMode.Replace,
                input.Optional("color") is { } color ? Color(input, color, false) : new(0x10, 0x13, 0x1a)),
            _ => throw input.Error(mode.Point, "Backdrop mode must be 'keep' or 'replace'.")
        };
        input.Leaf();
        return result;
    }

    private AssetDeclaration ReadAsset(KdlNode node)
    {
        var input = Identified(node, null);
        var id = input.ObjectId!;
        if (++_assetCount > StoryboardLimits.MaxAssetCount)
            throw input.Error(node.Point, "Asset count limit exceeded.", "UVSB002");
        AddImage(input, id, isAsset: true);
        var path = input.Require("file");
        var text = Text(input, path);
        if (text.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            throw input.Error(path.Point, "Use a 'video-asset' declaration for MP4 files.", "UVSB031");
        ValidatePath(input, path.Point, text, ".png");
        input.Leaf();
        return new(id, text, node.Point);
    }

    private void ReadVideoAsset(KdlNode node, Dictionary<string, VideoAssetDeclaration> assets)
    {
        var input = Identified(node, null);
        var id = input.ObjectId!;
        if (assets.Count >= StoryboardVideoLimits.MaxAssetCount)
            throw input.Error(node.Point, "Video asset count limit exceeded.", "UVSB002");
        var file = input.Require("file");
        var path = Text(input, file);
        ValidatePath(input, file.Point, path, ".mp4");
        input.Leaf();
        if (!assets.TryAdd(id, new(new(id, path), node.Point)))
            throw input.Error(input.Argument(0).Point, $"Duplicate video asset ID '{id}'.", "UVSB070");
    }

    private VideoClipDeclaration ReadVideoClip(KdlNode node)
    {
        var input = Identified(node, null);
        var id = input.ObjectId!;
        if (!_objects.Add(id))
            throw input.Error(input.Argument(0).Point, $"Duplicate object ID '{id}'.");
        var assetId = Id(input, input.Require("use"));
        var at = Integer(input, input.Require("at"), 0, MaxMediaMilliseconds);
        var end = input.Require("until");
        var until = Integer(input, end, 0, MaxMediaMilliseconds);
        if (until <= at)
            throw input.Error(end.Point, "Video interval requires at < until.", "UVSB070");
        var sourceIn = input.Optional("source-in") is { } start ? Integer(input, start, 0, MaxMediaMilliseconds) : 0;
        input.Leaf();
        return new(new(id, assetId, at, until, sourceIn), node.Point);
    }

    private RegionDeclaration ReadRegion(KdlNode node)
    {
        var input = Identified(node, null);
        var id = input.ObjectId!;
        AddImage(input, id, isAsset: false);
        var asset = input.Require("asset");
        var assetId = Id(input, asset);
        var crop = new StoryboardCrop(Integer(input, input.Require("x"), 0, int.MaxValue),
            Integer(input, input.Require("y"), 0, int.MaxValue),
            Integer(input, input.Require("width"), 1, int.MaxValue),
            Integer(input, input.Require("height"), 1, int.MaxValue));
        input.Leaf();
        return new(id, assetId, crop, node.Point);
    }

    private void AddImage(NodeInput input, string id, bool isAsset)
    {
        if (!_images.TryAdd(id, isAsset))
            throw input.Error(input.Argument(0).Point, $"Duplicate image ID '{id}'.", "UVSB030");
    }

    private void ValidatePath(NodeInput input, SourcePoint point, string path, string extension)
    {
        string[] parts;
        try { parts = StoryboardLocalFiles.ValidatePath(path, extension); }
        catch (InvalidDataException error) { throw input.Error(point, error.Message, "UVSB031"); }
        var parent = 0;
        for (var i = 0; i < parts.Length; ++i)
        {
            var part = parts[i];
            var isFile = i == parts.Length - 1;
            var segment = new PathSegment(parent, part);
            if (_pathSpellings.TryGetValue(segment, out var existing))
            {
                if (!StringComparer.Ordinal.Equals(existing.Spelling, part))
                    throw input.Error(point, $"Asset path segment '{part}' has a case collision with '{existing.Spelling}'.", "UVSB031");
                if (existing.IsFile != isFile)
                    throw input.Error(point, $"Asset path segment '{part}' is declared as both file and directory.", "UVSB031");
                parent = existing.Id;
            }
            else
            {
                parent = _pathSpellings.Count + 1;
                _pathSpellings.Add(segment, (part, parent, isFile));
            }
        }
    }

    private readonly record struct PathSegment(int Parent, string Name);

    private sealed class PathSegmentComparer : IEqualityComparer<PathSegment>
    {
        public bool Equals(PathSegment x, PathSegment y) =>
            x.Parent == y.Parent && StringComparer.OrdinalIgnoreCase.Equals(x.Name, y.Name);

        public int GetHashCode(PathSegment segment) =>
            HashCode.Combine(segment.Parent, StringComparer.OrdinalIgnoreCase.GetHashCode(segment.Name));
    }

    private SceneNode ReadScene(KdlNode node, Clock? inheritedClock, ExactBarTime? clipDuration, string? parentId,
        HashSet<string> scope)
    {
        var input = new NodeInput(node, parentId);
        var kind = node.Name switch
        {
            "clip" => NodeKind.Clip,
            "group" => NodeKind.Group,
            "emitter" => NodeKind.Emitter,
            "sprite" => NodeKind.Sprite,
            "shape" => NodeKind.Rect,
            "fragment" => throw input.Error(node.Point, "Fragments can only be declared at the document root.", "UVSB060"),
            "hud" => throw input.Error(node.Point, "HUD overrides can only be declared at the document root.", "UVSB080"),
            _ => throw input.Error(node.Point, $"Unknown scene node '{node.Name}'.", "UVSB011")
        };
        input = Identified(node, parentId);
        var id = input.ObjectId!;
        if (!scope.Add(id))
            throw input.Error(input.Argument(0).Point, $"Duplicate object ID '{id}'.");
        if (kind == NodeKind.Rect)
        {
            var kindValue = input.Require("kind");
            kind = Text(input, kindValue) switch
            {
                "rect" => NodeKind.Rect,
                "ellipse" => NodeKind.Ellipse,
                _ => throw input.Error(kindValue.Point, "Shape kind must be 'rect' or 'ellipse'.")
            };
        }
        if (kind == NodeKind.Emitter)
        {
            if (parentId is not null || inheritedClock is not null || clipDuration is not null)
                throw input.Error(node.Point, "Emitters can only be declared at the storyboard root.", "UVSB020");
            return ReadEmitter(input);
        }
        if (kind == NodeKind.Clip)
        {
            if (clipDuration.HasValue)
            {
                var inFragment = !ReferenceEquals(scope, _objects);
                throw input.Error(node.Point, inFragment ? "Fragments cannot contain clips." : "Clips cannot be nested.",
                    inFragment ? "UVSB060" : "UVSB020");
            }
            return ReadClip(input, inheritedClock, scope);
        }
        var clock = inheritedClock ?? ReadClock(input);
        var scene = new SceneNode(id, node.Point, kind, clock, ReadOrder(input));
        if (kind == NodeKind.Sprite && input.Optional("asset") is { } asset)
            scene.ImageId = Id(input, asset);
        if (kind is NodeKind.Rect or NodeKind.Ellipse)
            scene.Size = new(PositiveMeasure(input, "width"), PositiveMeasure(input, "height"));
        var block = input.Block(required: kind != NodeKind.Group);
        var children = new List<SceneNode>();
        KdlNode? stage = null;
        List<KdlNode>? filters = null;
        var bases = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in block)
        {
            var field = new NodeInput(child, id);
            switch (child.Name)
            {
                case "active" when scene.Active is null: scene.Active = ReadActive(field, clock, clipDuration); break;
                case "base": ReadBase(field, scene, bases); break;
                case "track": ReadTrack(field, scene); break;
                case "path" when scene.Path is null: scene.Path = ReadPath(field, clock); break;
                case "filter" when kind == NodeKind.Group:
                    (filters ??= []).Add(child); break;
                case "material" when stage is null && kind is NodeKind.Rect or NodeKind.Sprite:
                case "scene3d" when stage is null && kind == NodeKind.Rect:
                    stage = child; break;
                case "sequence" when kind == NodeKind.Sprite && scene.Sequence is null:
                    scene.Sequence = ReadSequence(field); break;
                case "linear-gradient" when kind is NodeKind.Rect or NodeKind.Ellipse && scene.Gradient is null:
                    scene.Gradient = ReadGradient(field); break;
                case "clip-rect" when kind == NodeKind.Group && scene.ClipRect is null:
                    scene.ClipRect = ReadLocalRect(field, clock); break;
                case "sprite" or "shape" or "group" or "clip" or "fragment" or "hud" when kind == NodeKind.Group:
                    children.Add(ReadScene(child, clock, clipDuration, id, scope)); break;
                default: throw field.Error(child.Point, $"Unknown, repeated or unsupported '{child.Name}' in '{node.Name}'.");
            }
        }
        if (kind != NodeKind.Group && scene.Active is null)
            throw input.Error(node.Point, "Drawable requires one explicit active interval.");
        if (kind == NodeKind.Sprite && (scene.ImageId is null) == (scene.Sequence is null))
            throw input.Error(node.Point, "Sprite requires exactly one of 'asset' and 'sequence'.");
        if (scene.Path is not null && (scene.Tracks[(int)Property.X] is not null || scene.Tracks[(int)Property.Y] is not null))
            throw input.Error(node.Point, "Path cannot be combined with position.x or position.y tracks.");
        CheckTrackRanges(input, scene.Tracks, scene.Active, clipDuration);
        if (scene.ClipRect?.Tracks is { } clipTracks)
            CheckTrackRanges(input, clipTracks, scene.Active, clipDuration);
        if (scene.Path is not null)
            foreach (var key in scene.Path) CheckKeyRange(input, key.At, key.Point, scene.Active, clipDuration);
        if (filters != null)
        {
            if (scene.Active == null) throw input.Error(node.Point, "Filtered groups require an active interval.");
            stage = new("filters", filters[0].Point, [], new(), filters);
        }
        if (stage != null)
        {
            if (scene.Gradient != null) throw input.Error(stage.Point, "Stage and gradient cannot share the same surface.");
            if (stage.Name == "material" && (scene.Base[(int)Property.Blend].X != 0 || scene.Tracks[(int)Property.Blend] != null))
                throw input.Error(stage.Point, "A canvas shader controls blending. Set render_mode in its source.");
            scene.Stage = ReadStage(input, stage, scene, clipDuration);
        }
        scene.Children = Sort(children);
        return scene;
    }

    private readonly Dictionary<string, StageFile> _stageFiles = new(StringComparer.Ordinal);

    private string StagePath(NodeInput input, KdlValue value, string extension)
    {
        var path = Text(input, value);
        ValidatePath(input, value.Point, path, extension);
        _stageFiles.TryAdd(path, new(path, extension, input.ObjectId!, value.Point));
        if (_stageFiles.Count > StoryboardLimits.MaxAssetCount)
            throw input.Error(value.Point, "Stage resource limit exceeded.", "UVSB002");
        return path;
    }

    private StageSpec ReadStage(NodeInput owner, KdlNode block, SceneNode scene, ExactBarTime? duration)
    {
        var parts = new List<StoryboardPart>();
        var curves = new List<StageChannel[]>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var world = block.Name == "scene3d";
        var filtering = block.Name == "filters";
        var parents = new Dictionary<string, (int Depth, StoryboardGeometryBounds Bounds)>(StringComparer.Ordinal);
        var definitions = new Dictionary<string, StoryboardPart>(StringComparer.Ordinal);
        var surfaces = new Dictionary<string, int>(StringComparer.Ordinal);
        if (world && (scene.Size.X > 4096 || scene.Size.Y > 4096 ||
            scene.Size.X != MathF.Truncate(scene.Size.X) || scene.Size.Y != MathF.Truncate(scene.Size.Y)))
            throw owner.Error(block.Point, "3D target dimensions must be integers in [1,4096].");
        var input = new NodeInput(block, scene.Id);
        if (world || filtering) input.Arity(0);
        foreach (var child in world || filtering ? input.NonEmptyBlock() : new List<KdlNode> { block })
        {
            var part = Identified(child, scene.Id);
            var id = part.ObjectId!;
            if (!ids.Add(id)) throw part.Error(child.Point, "Duplicate stage part ID.");
            var definition = child.Name is "mesh-def" or "model-def";
            StoryboardPart? prototype = null;
            if (child.Name == "instance" && !definitions.TryGetValue(Id(part, part.Require("use")), out prototype))
                throw part.Error(child.Point, "Declare a mesh-def or model-def before using it.");
            var kind = child.Name switch
            {
                "filter" when filtering => StoryboardPartKind.Filter,
                "material" when !world => StoryboardPartKind.Material,
                "node" => StoryboardPartKind.Node,
                "surface" => StoryboardPartKind.Surface,
                "instance" => prototype!.Kind,
                "model-def" => StoryboardPartKind.Model,
                "mesh-def" => StoryboardPartKind.Mesh,
                "camera" => StoryboardPartKind.Camera,
                "plane" => StoryboardPartKind.Plane,
                "mesh" => StoryboardPartKind.Mesh,
                "box" => StoryboardPartKind.Box,
                "model" => StoryboardPartKind.Model,
                "sun" => StoryboardPartKind.Sun,
                "point" => StoryboardPartKind.Point,
                "spot" => StoryboardPartKind.Spot,
                _ => throw part.Error(child.Point, $"Unknown scene part '{child.Name}'.")
            };
            var shape = !definition && kind is StoryboardPartKind.Plane or StoryboardPartKind.Box or StoryboardPartKind.Mesh or StoryboardPartKind.Model;
            var isSurface = kind == StoryboardPartKind.Surface;
            var shader = !world ? StagePath(part, part.Require("shader"), ".gdshader")
                : (shape || isSurface) && part.Optional("shader") is { } sh ? StagePath(part, sh, ".gdshader") : null;
            var model = prototype?.Model ?? (kind == StoryboardPartKind.Model ? StagePath(part, part.Require("file"), ".glb") : null);
            var animation = !definition && model != null && part.Optional("animation") is { } anim ? Id(part, anim) : null;
            if (animation != null) _stageFiles[model!].Animations.Add(animation);
            var bases = new Dictionary<string, float>(StringComparer.Ordinal);
            var tracks = new Dictionary<string, Key[]>(StringComparer.Ordinal);
            var textures = new Dictionary<string, string>(StringComparer.Ordinal);
            List<StoryboardVertex> vertices = [];
            List<int> indices = [];
            string? parent = null, surface = null, albedo = null;
            var billboard = false;
            float? imageWidth = null;
            var slots = new Dictionary<int, string>();
            var members = part.Block(false);
            foreach (var member in members.Where(m => m.Name == "paint"))
            {
                var field = new NodeInput(member, id);
                field.Arity(1);
                field.Leaf();
                if (!shape || surface != null || shader != null ||
                    !surfaces.TryGetValue(surface = Id(field, field.Argument(0)), out int index))
                    throw field.Error(member.Point, "Expected one previously declared surface without a shader override.");
                shader = parts[index].Shader;
            }
            foreach (var member in members)
            {
                var field = new NodeInput(member, id);
                if (member.Name == "paint") continue;
                if (member.Name == "parent" && world && !definition && !isSurface && parent == null)
                {
                    field.Arity(1);
                    parent = Id(field, field.Argument(0));
                    if (!parents.TryGetValue(parent, out var ancestor) || ancestor.Depth >= StoryboardLimits.MaxDepth)
                        throw field.Error(member.Point, "Parent must be a previous node within the hierarchy depth limit.");
                    field.Leaf();
                    continue;
                }
                if (member.Name == "slot" && shape && model != null)
                {
                    field.Arity(2);
                    var slot = Integer(field, field.Argument(0), 0, 65535);
                    var paint = Id(field, field.Argument(1));
                    if (!surfaces.ContainsKey(paint) || !slots.TryAdd(slot, paint))
                        throw field.Error(member.Point, "Unknown surface or repeated GLB slot.");
                    field.Leaf();
                    continue;
                }
                if (member.Name == "billboard" && kind == StoryboardPartKind.Plane && !billboard)
                {
                    field.Arity(0);
                    field.Leaf();
                    billboard = true;
                    continue;
                }
                if (member.Name == "albedo" && (shape || isSurface) && shader == null && albedo == null)
                {
                    field.Arity(1);
                    albedo = StagePath(field, field.Argument(0), ".png");
                    if (kind == StoryboardPartKind.Plane && field.Optional("width") is { } width)
                        imageWidth = Number(field, width, .001f, MaxMeasure);
                    field.Leaf();
                    continue;
                }
                if (prototype == null && kind == StoryboardPartKind.Mesh && member.Name == "vertex")
                {
                    field.Arity(8);
                    float N(int i) => Measure(field, field.Argument(i));
                    var normal = new Vector3(N(5), N(6), N(7));
                    if (normal.LengthSquared() < 1e-12f) throw field.Error(member.Point, "Zero normal.");
                    vertices.Add(new(new(N(0), N(1), N(2)), new(N(3), N(4)), Vector3.Normalize(normal)));
                    field.Leaf();
                    continue;
                }
                if (prototype == null && kind == StoryboardPartKind.Mesh && member.Name == "triangle")
                {
                    field.Arity(3);
                    for (int i = 0; i < 3; ++i) indices.Add(Integer(field, field.Argument(i), 0, int.MaxValue));
                    field.Leaf();
                    continue;
                }
                var name = Id(field, field.Argument(0));
                if (member.Name == "texture" && shader != null && IsUniform(name))
                {
                    field.Arity(1);
                    if (!textures.TryAdd(name, StagePath(field, field.Require("file"), ".png")))
                        throw field.Error(member.Point, "Duplicate texture binding.");
                    field.Leaf();
                    continue;
                }
                ReadStageValue(member, field, name, child.Name, kind, scene, duration, bases, tracks,
                    transform: world && !definition && !isSurface, standard: (shape || isSurface) && shader == null,
                    animated: animation != null, custom: shader != null);
            }
            if (world && !definition && !isSurface)
            {
                var (depth, bounds) = parent == null ? (0, new StoryboardGeometryBounds(1, 0)) : parents[parent];
                bounds = bounds.IncludeStageTransform(id, child.Point, bases, tracks);
                if (kind == StoryboardPartKind.Node) parents.Add(id, (depth + 1, bounds));
            }
            if (isSurface) surfaces.Add(id, parts.Count);
            if (surface != null)
            {
                int index = surfaces[surface];
                var source = parts[index];
                albedo ??= source.Albedo;
                foreach (var texture in source.Textures) textures.TryAdd(texture.Key, texture.Value);
                for (int i = 0; i < source.Channels.Count; i++)
                {
                    var channel = source.Channels[i];
                    var curve = curves[index][i];
                    if (bases.TryAdd(channel, curve.Base) && curve.Keys != null) tracks.TryAdd(channel, curve.Keys);
                }
            }
            var pbr = (shape || isSurface) && shader == null && (isSurface || surface != null || albedo != null ||
                billboard || bases.Keys.Concat(tracks.Keys).Any(n => n is "red" or "green" or "blue" or "metallic" or "roughness"));
            if (billboard && shader != null) throw part.Error(child.Point, "Use billboard with a standard material.");
            if (slots.Count != 0 && (shader != null || pbr)) throw part.Error(child.Point, "Choose GLB slots or a whole-model material.");
            if (prototype == null && kind == StoryboardPartKind.Mesh && (indices.Count == 0 || indices.Any(i => i >= vertices.Count)))
                throw part.Error(child.Point, "Mesh needs triangles with valid vertex indices.");
            var names = bases.Keys.Union(tracks.Keys).Order(StringComparer.Ordinal).ToArray();
            if (names.Contains("fov") && names.Contains("ortho")) throw part.Error(child.Point, "Choose one projection.");
            if (textures.Keys.Any(n => names.Contains("u." + n))) throw part.Error(child.Point, "Conflicting uniform bindings.");
            var resolved = new StoryboardPart(id, kind, shader, model, animation, textures.AsReadOnly(),
                prototype?.Vertices ?? vertices.AsReadOnly(), prototype?.Indices ?? indices.AsReadOnly(), Array.AsReadOnly(names))
            {
                Definition = prototype?.Id, Parent = parent, Surface = surface, Slots = slots.AsReadOnly(),
                Albedo = albedo, Billboard = billboard, ImageWidth = imageWidth, Pbr = pbr,
                Line = child.Point.Line, Column = child.Point.Column
            };
            if (definition) { definitions.Add(id, resolved); continue; }
            parts.Add(resolved);
            curves.Add(Array.ConvertAll(names, n => new StageChannel(bases.GetValueOrDefault(n, n switch
            {
                "sx" or "sy" or "sz" or "energy" or "red" or "green" or "blue" or "ortho" or "roughness" => 1,
                "fov" => 75, "range" => 5, "angle" => 45, _ => 0
            }), tracks.GetValueOrDefault(n))));
        }
        if (world && parts.Count(p => p.Kind == StoryboardPartKind.Camera) != 1)
            throw input.Error(block.Point, "Each scene3d requires exactly one camera.");
        return new(new(scene.Id, filtering ? 1920 : scene.Size.X, filtering ? 1080 : scene.Size.Y, parts.AsReadOnly()), curves.ToArray());
    }

    private void ReadStageValue(KdlNode member, NodeInput field, string name, string partName, StoryboardPartKind kind,
        SceneNode scene, ExactBarTime? duration, Dictionary<string, float> bases, Dictionary<string, Key[]> tracks,
        bool transform, bool standard, bool animated, bool custom)
    {
        var light = kind is StoryboardPartKind.Point or StoryboardPartKind.Sun or StoryboardPartKind.Spot;
        var valid = name switch
        {
            "x" or "y" or "z" or "rx" or "ry" or "rz" => transform,
            "sx" or "sy" or "sz" => transform && !light && kind != StoryboardPartKind.Camera,
            "fov" or "ortho" => kind == StoryboardPartKind.Camera,
            "energy" => light,
            "red" or "green" or "blue" => light || standard,
            "metallic" or "roughness" => standard,
            "range" => kind is StoryboardPartKind.Point or StoryboardPartKind.Spot,
            "angle" => kind == StoryboardPartKind.Spot,
            "progress" => animated,
            _ => custom && name.StartsWith("u.", StringComparison.Ordinal) && IsParameter(name[2..])
        };
        if (!valid) throw field.Error(member.Point, $"Unsupported {partName} property '{name}'.");
        float Scalar(NodeInput f, KdlValue v) => name switch
        {
            "progress" or "red" or "green" or "blue" or "metallic" or "roughness" => Unit(f,v),
            "fov" or "angle" => Number(f,v,1,179),
            "energy" => Number(f,v,0,MaxMeasure),
            "range" or "ortho" => Number(f,v,0.001f,MaxMeasure),
            _ => Measure(f,v)
        };
        if (member.Name == "base")
        {
            field.Arity(2);
            if (!bases.TryAdd(name, Scalar(field, field.Argument(1)))) throw field.Error(member.Point, "Duplicate base.");
            field.Leaf();
        }
        else if (member.Name == "track")
        {
            field.Arity(1);
            var keys = ReadKeys(field, scene.Clock, name, (f,v) => new(Scalar(f,v),0,0));
            CheckTrackRange(field, keys, scene.Active, duration);
            if (!tracks.TryAdd(name, keys)) throw field.Error(member.Point, "Duplicate track.");
        }
        else throw field.Error(member.Point, $"Unknown field '{member.Name}'.");
    }

    private static bool IsParameter(string name) => IsUniform(name) ||
        (name.Length > 2 && name[^2] == '.' && "xyzw".Contains(name[^1]) && IsUniform(name[..^2]));

    private static bool IsUniform(string name) => name.Length > 0 && !char.IsAsciiDigit(name[0]) &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && name is not ("uv_song_time" or "uv_local_time" or "uv_size" or "uvsb_compile_marker");

    private SceneNode ReadEmitter(NodeInput input, bool template = false)
    {
        var clock = template ? Clock.Media : ReadClock(input);
        var order = template ? 0 : ReadOrder(input);
        var seed = input.Optional("seed") is { } seedValue ? Integer(input, seedValue, 0, int.MaxValue) : 0;
        var image = input.Optional("asset") is { } asset ? Id(input, asset) : null;
        var blend = input.Optional("blend") is { } blendValue ? Blend(input, blendValue) : StoryboardBlend.Normal;
        StoryboardParticleShape? look = null;
        if (input.Optional("look") is { } lookValue)
        {
            if (image is not null) throw input.Error(lookValue.Point, "Particle look and asset are mutually exclusive.", "UVSB090");
            look = Text(input, lookValue) switch
            {
                "soft-dot" => StoryboardParticleShape.SoftDot, "dot" => StoryboardParticleShape.Dot,
                "spark" => StoryboardParticleShape.Spark, "ring" => StoryboardParticleShape.Ring,
                "shard" => StoryboardParticleShape.Shard,
                _ => throw input.Error(lookValue.Point, "Unknown particle look.", "UVSB090")
            };
        }
        var active = (Active?)null;
        var origin = Vector2.Zero;
        var area = EmitterArea.Point;
        var areaSize = Vector2.Zero;
        var radius = 0f;
        var angle = 0f;
        var spread = 0f;
        var speedMin = 0f;
        var speedMax = 0f;
        var lifeMin = 0;
        var lifeMax = 0;
        var sizeMin = 0f;
        var sizeMax = 0f;
        var gravity = Vector2.Zero;
        var wind = Vector2.Zero;
        var drag = 0f;
        var rate = 0d;
        var fields = new HashSet<string>(StringComparer.Ordinal);
        var bursts = new List<BurstSpec>();
        var lifeKeys = new List<EmitterLifeKey>();
        var spin = default(ParticleSpin);
        var stretch = default(ParticleStretch);
        StoryboardParticleGlow? glow = null;
        var forces = new List<ParticleField>();
        var fieldIds = new HashSet<string>(StringComparer.Ordinal);
        var routes = new List<ParticleDeathRoute>();
        foreach (var child in input.NonEmptyBlock())
        {
            var field = new NodeInput(child, input.ObjectId);
            field.Arity(child.Name == "field" ? 1 : 0);
            if (child.Name is not ("life" or "burst" or "field" or "on-death") && !fields.Add(child.Name))
                throw field.Error(field.Point, $"Repeated emitter field '{child.Name}'.");
            switch (child.Name)
            {
                case "active" when !template: active = ReadActive(field, clock, null); break;
                case "spin":
                    spin = new(Number(field, field.Require("angle-min"), -360_000, 360_000),
                        Number(field, field.Require("angle-max"), -360_000, 360_000),
                        Number(field, field.Require("speed-min"), -36_000, 36_000),
                        Number(field, field.Require("speed-max"), -36_000, 36_000));
                    if (spin.AngleMax < spin.AngleMin || spin.SpeedMax < spin.SpeedMin)
                        throw field.Error(field.Point, "Particle spin minima must not exceed their maxima.", "UVSB090");
                    field.Leaf(); break;
                case "stretch":
                    stretch = new(Number(field, field.Require("factor"), 0, 1), Number(field, field.Require("max"), 1, 32));
                    field.Leaf(); break;
                case "glow":
                    Vector3? glowColor = null;
                    if (field.Optional("color") is { } glowColorValue)
                    {
                        var rgb = Color(field, glowColorValue, false).ToLinearRgba();
                        glowColor = new(rgb.X, rgb.Y, rgb.Z);
                    }
                    glow = new(PositiveEmitter(field, "width", 64), Unit(field, field.Require("strength")), glowColor);
                    field.Leaf(); break;
                case "field":
                    var forceId = Id(field, field.Argument(0));
                    if (!fieldIds.Add(forceId)) throw field.Error(field.Point, $"Duplicate particle field '{forceId}'.", "UVSB090");
                    if (forces.Count == 32) throw field.Error(field.Point, "A particle type may declare at most 32 fields.", "UVSB002");
                    var center = new Vector2(Measure(field, field.Require("x")), Measure(field, field.Require("y")));
                    float? fieldRadius = field.Optional("radius") is { } rv ? Number(field, rv, 0.01f, 1_000_000) : null;
                    var strength = field.Optional("strength") is { } sv ? Number(field, sv, -32, 32) : 1;
                    var fieldFrom = field.Optional("from-ms") is { } fv ? Integer(field, fv, 0, MaxMediaMilliseconds) / 1000d : double.NegativeInfinity;
                    var fieldUntil = field.Optional("until-ms") is { } uv ? Integer(field, uv, 0, MaxMediaMilliseconds) / 1000d : double.PositiveInfinity;
                    if (fieldFrom >= fieldUntil) throw field.Error(field.Point, "Particle field requires from-ms < until-ms.", "UVSB090");
                    var ax = field.Require("ax"); var ay = field.Require("ay");
                    forces.Add(new(forceId, field.Point, center, fieldRadius, strength, fieldFrom, fieldUntil,
                        StoryboardParticleFormula.Parse(Text(field, ax), ax.Point, input.ObjectId!),
                        StoryboardParticleFormula.Parse(Text(field, ay), ay.Point, input.ObjectId!)));
                    field.Leaf(); break;
                case "on-death":
                    if (routes.Count == 64) throw field.Error(field.Point, "A particle type may declare at most 64 death branches.", "UVSB002");
                    var target = Id(field, field.Require("use"));
                    var children = Integer(field, field.Require("count"), 1, 4096);
                    var delay = field.Optional("delay-ms") is { } dv ? Integer(field, dv, 0, MaxMediaMilliseconds) : 0;
                    var inherit = NumberOptional(field, "inherit-velocity", -1, 1);
                    routes.Add(new(target, children, delay, inherit, field.Point));
                    field.Leaf(); break;
                case "origin":
                    origin = new(Number(field, field.Require("x"), -1_000_000, 1_000_000),
                        Number(field, field.Require("y"), -1_000_000, 1_000_000)); field.Leaf(); break;
                case "area":
                    var shape = Text(field, field.Require("shape"));
                    switch (shape)
                    {
                        case "point": field.Leaf(); area = EmitterArea.Point; break;
                        case "rect":
                            area = EmitterArea.Rect;
                            areaSize = new(PositiveEmitter(field, "width", 4096), PositiveEmitter(field, "height", 4096));
                            field.Leaf(); break;
                        case "circle":
                            area = EmitterArea.Circle;
                            radius = PositiveEmitter(field, "radius", 4096);
                            field.Leaf(); break;
                        default: throw field.Error(field.Point, "Emitter area shape must be 'point', 'rect' or 'circle'.");
                    }
                    break;
                case "velocity":
                    angle = Number(field, field.Require("angle"), -360_000, 360_000);
                    spread = Number(field, field.Require("spread"), 0, 180);
                    speedMin = Number(field, field.Require("speed-min"), 0, 8192);
                    speedMax = Number(field, field.Require("speed-max"), 0, 8192);
                    field.Leaf();
                    if (speedMax < speedMin) throw field.Error(field.Point, "Emitter speed-max must be at least speed-min.");
                    break;
                case "lifetime":
                    var minMs = Integer(field, field.Require("min-ms"), 1, 60_000);
                    var maxMs = Integer(field, field.Require("max-ms"), 1, 60_000);
                    field.Leaf();
                    if (maxMs < minMs) throw field.Error(field.Point, "Emitter max-ms must be at least min-ms.");
                    lifeMin = minMs; lifeMax = maxMs;
                    break;
                case "size":
                    sizeMin = (float)Number64(field, field.Require("min"), 0.01, 4096);
                    sizeMax = (float)Number64(field, field.Require("max"), 0.01, 4096);
                    field.Leaf();
                    if (sizeMax < sizeMin) throw field.Error(field.Point, "Emitter size max must be at least min.");
                    break;
                case "physics":
                    gravity = new(NumberOptional(field, "gravity-x", -8192, 8192), NumberOptional(field, "gravity-y", -8192, 8192));
                    wind = new(NumberOptional(field, "wind-x", -8192, 8192), NumberOptional(field, "wind-y", -8192, 8192));
                    drag = NumberOptional(field, "drag", 0, 20);
                    field.Leaf(); break;
                case "life":
                    var at = Number(field, field.Require("at"), 0, 1);
                    var lifeSize = Number(field, field.Require("size"), 0, 8);
                    var color = Color(field, field.Require("color"), false).ToLinearRgba();
                    var opacity = Unit(field, field.Require("opacity"));
                    field.Leaf();
                    if (lifeKeys.Count > 0 && at <= lifeKeys[^1].At)
                        throw field.Error(field.Point, "Emitter life keys must be strictly increasing.");
                    lifeKeys.Add(new(at, lifeSize, new(color.X, color.Y, color.Z), opacity, field.Point));
                    if (lifeKeys.Count > 32) throw field.Error(field.Point, "Emitter life key count exceeds 32.", "UVSB002");
                    break;
                case "rate" when !template:
                    rate = Number64(field, field.Require("per-second"), 0, 8192);
                    field.Leaf(); break;
                case "burst" when !template:
                    var burstAt = Time(field, field.Require("at"), clock);
                    var count = Integer(field, field.Require("count"), 1, 4096);
                    field.Leaf(); bursts.Add(new(burstAt, count, field.Point));
                    if (bursts.Count > 4096) throw field.Error(field.Point, "Emitter burst count exceeds 4096.", "UVSB002");
                    break;
                default: throw field.Error(child.Point, $"Unknown or repeated emitter field '{child.Name}'.");
            }
        }
        if (!fields.Contains("lifetime")) throw input.Error(input.Point, "Emitter requires one lifetime field.");
        if (!fields.Contains("size")) throw input.Error(input.Point, "Emitter requires one size field.");
        if (!template)
        {
            if (active is not { } window) throw input.Error(input.Point, "Emitter requires one explicit active interval.");
            if (!fields.Contains("rate") && bursts.Count == 0) throw input.Error(input.Point, "Emitter requires a rate or at least one burst.");
            if (fields.Contains("rate") && rate <= 0) throw input.Error(input.Point, "Emitter per-second rate must be positive.");
            for (var i = 0; i < bursts.Count; i++)
            {
                var burst = bursts[i];
                if (burst.At < window.From || burst.At >= window.Until)
                    throw input.Error(burst.Point, "Emitter bursts must be inside the half-open active interval.");
                if (i > 0 && burst.At <= bursts[i - 1].At)
                    throw input.Error(burst.Point, "Emitter burst times must be strictly increasing.");
            }
        }
        return new SceneNode(input.ObjectId!, input.Point, NodeKind.Emitter, clock, order)
        {
            Active = active,
            ImageId = image,
            Emitter = new(seed, blend, area, origin, areaSize, radius, angle, spread, speedMin, speedMax,
                lifeMin, lifeMax, sizeMin, sizeMax, gravity, wind, drag, rate, bursts.ToArray(), lifeKeys.ToArray())
            { Look = look, Spin = spin, Stretch = stretch, Glow = glow, Fields = forces.ToArray(), DeathRoutes = routes.ToArray() }
        };

        static float PositiveEmitter(NodeInput input, string name, float max) =>
            Number(input, input.Require(name), 0, max) is var value && value > 0 ? value :
                throw input.Error(input.Point, $"Emitter {name} must be positive.");
        static float NumberOptional(NodeInput input, string name, float min, float max) =>
            input.Optional(name) is { } value ? Number(input, value, min, max) : 0;
        static StoryboardBlend Blend(NodeInput input, KdlValue value) => Text(input, value) switch
        {
            "normal" => StoryboardBlend.Normal,
            "add" => StoryboardBlend.Add,
            _ => throw input.Error(value.Point, "Emitter blend must be 'normal' or 'add'.")
        };
    }

    private SceneNode ReadClip(NodeInput input, Clock? inheritedClock, HashSet<string> scope)
    {
        if (input.Optional("use") is not { } use)
            return ReadClipBody(input, inheritedClock ?? ReadClock(input), scope, null);

        var id = Id(input, use);
        try
        {
            if (!_fragments.TryGetValue(id, out var declaration))
                throw input.Error(use.Point, $"Unknown fragment '{id}'.", "UVSB060");
            var fragment = declaration.Definition;
            if ((input.Optional("clock") ?? input.Optional("duration")) is { } unexpected)
                throw input.Error(unexpected.Point, "A referenced clip inherits clock and duration from its fragment.", "UVSB060");
            if (inheritedClock is { } clock && clock != fragment.Clock)
                throw input.Error(use.Point, "Fragment clock must match the enclosing group's clock.", "UVSB060");
            return ReadClipBody(input, fragment.Clock, scope, fragment);
        }
        catch (StoryboardError error)
        {
            error.AddFragmentContext(id, input.ObjectId);
            throw;
        }
    }

    private SceneNode ReadClipBody(NodeInput input, Clock clock, HashSet<string> scope, StoryboardFragment? fragment)
    {
        var scene = new SceneNode(input.ObjectId!, input.Point, NodeKind.Clip, clock, ReadOrder(input)) { Fragment = fragment };
        var atValue = input.Require("at");
        var at = Time(input, atValue, clock);
        var duration = fragment?.Duration ?? ReadDuration(input, clock);
        var block = input.Block(required: fragment is null);
        var period = duration;
        var count = 1;
        var seenRepeat = false;
        var children = new List<SceneNode>();
        foreach (var child in block)
        {
            if (child.Name != "repeat")
            {
                if (fragment is not null)
                    throw input.Error(child.Point, "A referenced clip only accepts a repeat child.", "UVSB060");
                children.Add(ReadScene(child, clock, duration, scene.Id, scope));
                continue;
            }
            var field = new NodeInput(child, scene.Id);
            if (seenRepeat) throw field.Error(child.Point, "Duplicate clip repeat declaration.");
            seenRepeat = true;
            field.Arity(0);
            count = Integer(field, field.Require("count"), 1, StoryboardLimits.MaxRepeatCount);
            var periodValue = field.Require("period");
            period = Time(field, periodValue, scene.Clock);
            if (period < duration) throw field.Error(periodValue.Point, "Repeat period must be at least clip duration.");
            field.Leaf();
        }
        if ((_repeatCount += count) > StoryboardLimits.MaxRepeatCount)
            throw input.Error(atValue.Point, "Total clip repetition limit exceeded.", "UVSB002");
        if (at + period * (count - 1) + duration > TimeLimit(scene.Clock))
            throw input.Error(atValue.Point, "Clip series end exceeds the timeline limit.", "UVSB002");
        scene.Repeat = new(at, duration, count, period);
        scene.Children = Sort(children);
        return scene;
    }

    private static ExactBarTime ReadDuration(NodeInput input, Clock clock)
    {
        var value = input.Require("duration");
        var duration = Time(input, value, clock);
        return !duration.IsZero ? duration : throw input.Error(value.Point, "Duration must be positive.");
    }

    private static int ReadOrder(NodeInput input) => input.Optional("order") is { } layer
        ? Integer(input, layer, int.MinValue, int.MaxValue) : 0;

    private static Active ReadActive(NodeInput input, Clock clock, ExactBarTime? clipDuration)
    {
        input.Arity(0);
        var from = Time(input, input.Require("from"), clock);
        var end = input.Require("until");
        var until = Time(input, end, clock);
        input.Leaf();
        if (until <= from) throw input.Error(end.Point, "Active requires from < until.");
        if (clipDuration is { } bound && until > bound)
            throw input.Error(end.Point, "Active interval extends beyond the enclosing clip.");
        return new(from, until);
    }

    private static void ReadBase(NodeInput input, SceneNode scene, HashSet<string> seen)
    {
        var arg = input.Argument(0);
        var name = Text(input, arg);
        if (!seen.Add(name)) throw input.Error(arg.Point, $"Duplicate base '{name}'.");
        input.Arity(name == "pivot" ? 3 : 2);
        input.Leaf();
        var value = input.Argument(1);
        switch (name)
        {
            case "pivot" when scene.Kind != NodeKind.Group:
                scene.Pivot = new(Unit(input, value), Unit(input, input.Argument(2))); break;
            case "sampling" when scene.Kind == NodeKind.Sprite:
                scene.Sampling = Text(input, value) switch
                {
                    "linear" => StoryboardSampling.Linear,
                    "nearest" => StoryboardSampling.Nearest,
                    _ => throw input.Error(value.Point, "Sampling must be 'linear' or 'nearest'.")
                }; break;
            default:
                var property = ReadProperty(input, arg, name, scene.Kind);
                scene.Base[(int)property] = PropertyValue(input, value, property);
                break;
        }
    }

    private void ReadTrack(NodeInput input, SceneNode scene)
    {
        input.Arity(1);
        var arg = input.Argument(0);
        var name = Text(input, arg);
        var property = ReadProperty(input, arg, name, scene.Kind);
        if (scene.Tracks[(int)property] is not null)
            throw input.Error(arg.Point, $"Duplicate track '{name}'.", "UVSB041");
        scene.Tracks[(int)property] = ReadKeys(input, scene.Clock, name,
            (key, value) => PropertyValue(key, value, property),
            property is Property.Visible or Property.FlipX or Property.FlipY or Property.Blend);
    }

    private Key[] ReadKeys(NodeInput input, Clock clock, string name,
        Func<NodeInput, KdlValue, Vector3> readValue, bool discrete = false, bool clip = false)
    {
        var block = input.NonEmptyBlock();
        if (block[0].Name == "segment") return ReadSegments(input, block, clock, name, readValue, discrete, clip);
        var keys = new Key[block.Count];
        for (var i = 0; i < keys.Length; i++)
        {
            var key = KeyInput(input, block[i]);
            var timeValue = key.Require("at");
            var time = Time(key, timeValue, clock);
            EnsureIncreasing(key, timeValue, time, i > 0 ? keys[i - 1].At : null, $"Track '{name}' key {i + 1}");
            var value = readValue(key, key.Require("value"));
            var easing = ReadEase(key, i + 1 == keys.Length, discrete);
            key.Leaf();
            keys[i] = new(time, value, easing, timeValue.Point);
        }
        return keys;
    }

    private Key[] ReadSegments(NodeInput input, IReadOnlyList<KdlNode> block, Clock clock, string name,
        Func<NodeInput, KdlValue, Vector3> readValue, bool discrete, bool clip)
    {
        var keys = new List<Key>(block.Count);
        var unit = !clip && name is "opacity" or "tint" or "progress";
        foreach (var node in block)
        {
            var part = new NodeInput(node, input.ObjectId);
            if (node.Name != "segment") throw part.Error(node.Point, "Track cannot mix keys and segments.", "UVSB041");
            part.Arity(0);
            var start = part.Require("from");
            var end = part.Require("until");
            var from = Time(part, start, clock);
            var until = Time(part, end, clock);
            if (from >= until) throw part.Error(end.Point, "Track segment requires from < until.", "UVSB041");
            if (keys.Count != 0 && from < keys[^1].At)
                throw part.Error(start.Point, $"Track '{name}' segments overlap or are out of order.", "UVSB041");
            var a = readValue(part, part.Require("start-value"));
            var b = readValue(part, part.Require("end-value"));
            var p = part.Optional("progress-from");
            var q = part.Optional("progress-until");
            var first = p is { } firstValue ? Number64(part, firstValue, 0, 1) : 0;
            var last = q is { } lastValue ? Number64(part, lastValue, 0, 1) : 1;
            if (first >= last) throw part.Error((q ?? p)!.Value.Point, "Track segment progress requires progress-from < progress-until.", "UVSB042");
            var easing = ReadEase(part, last: false, discrete);
            part.Leaf();
            var curve = new StoryboardTrackCurve(a, b, first, last);
            var key = new Key(from, curve.Sample(easing, 0, unit, clip), easing, start.Point, curve);
            // Both segments retain their own endpoints. At a shared time the start of
            // the newer segment wins, but the older curve keeps its original endpoint.
            if (keys.Count != 0 && from == keys[^1].At) keys[^1] = key;
            else keys.Add(key);
            keys.Add(new(until, curve.Sample(easing, 1, unit, clip), new(Ease.Step), end.Point));
        }
        return keys.ToArray();
    }

    private PathKey[] ReadPath(NodeInput input, Clock clock)
    {
        input.Arity(0);
        var block = input.NonEmptyBlock();
        var keys = new PathKey[block.Count];
        for (var i = 0; i < keys.Length; i++)
        {
            var key = KeyInput(input, block[i]);
            var timeValue = key.Require("at");
            var time = Time(key, timeValue, clock);
            EnsureIncreasing(key, timeValue, time, i > 0 ? keys[i - 1].At : null, $"Path key {i + 1}");
            var point = new Vector2(Measure(key, key.Require("x")), Measure(key, key.Require("y")));
            Vector2? c1 = null;
            Vector2 c2 = default;
            var cx = key.Optional("c1-x");
            var cy = key.Optional("c1-y");
            var dx = key.Optional("c2-x");
            var dy = key.Optional("c2-y");
            if ((cx ?? cy ?? dx ?? dy) is { } control)
            {
                if (i + 1 == keys.Length || !cx.HasValue || !cy.HasValue || !dx.HasValue || !dy.HasValue)
                    throw key.Error(control.Point, "An outgoing path segment needs all four controls and a following key.");
                c1 = new(Measure(key, cx.Value), Measure(key, cy.Value));
                c2 = new(Measure(key, dx.Value), Measure(key, dy.Value));
            }
            var ease = ReadEase(key, i + 1 == keys.Length, discrete: false);
            key.Leaf();
            keys[i] = new(time, point, c1, c2, ease, timeValue.Point);
        }
        return keys;
    }

    private static NodeInput KeyInput(NodeInput parent, KdlNode node)
    {
        var key = new NodeInput(node, parent.ObjectId);
        if (node.Name != "key") throw key.Error(node.Point, "Expected a key node.");
        key.Arity(0);
        return key;
    }

    private static void EnsureIncreasing(NodeInput input, KdlValue value, ExactBarTime time,
        ExactBarTime? previous, string subject)
    {
        if (previous.HasValue && time <= previous.Value)
            throw input.Error(value.Point, $"{subject} must be strictly after the previous key.", "UVSB041");
    }

    private static void CheckKeyRange(NodeInput input, ExactBarTime time, SourcePoint point, Active? active, ExactBarTime? clipDuration)
    {
        if (active is { } interval && (time < interval.From || time > interval.Until))
            throw input.Error(point, "Key is outside its object's active interval.", "UVSB041");
        if (clipDuration is { } limit && time > limit)
            throw input.Error(point, "Key is outside the enclosing clip.", "UVSB041");
    }

    private static void CheckTrackRanges(NodeInput input, Key[]?[] tracks, Active? active, ExactBarTime? clipDuration)
    {
        foreach (var track in tracks) CheckTrackRange(input, track, active, clipDuration);
    }

    private static void CheckTrackRange(NodeInput input, Key[]? track, Active? active, ExactBarTime? clipDuration)
    {
        if (track is not null)
            foreach (var key in track) CheckKeyRange(input, key.At, key.Point, active, clipDuration);
    }

    private StoryboardEasing ReadEase(NodeInput input, bool last, bool discrete)
    {
        var ease = input.Optional("ease");
        var expression = input.Optional("custom-expr");
        if (last && (ease ?? expression) is { } extra)
            throw input.Error(extra.Point, "A final key has no outgoing easing segment.", "UVSB042");
        if (ease is { } value)
        {
            var name = Text(input, value);
            if (discrete && name != "step")
                throw input.Error(value.Point, "Boolean tracks require step easing.", "UVSB042");
            if (name == "custom")
            {
                if (expression is not { Kind: KdlKind.String } formula || string.IsNullOrWhiteSpace(formula.Text))
                    throw input.Error(expression?.Point ?? value.Point, "Custom easing requires a nonempty quoted custom-expr.", "UVSB042");
                return _customEasings.Resolve(formula.Text, formula.Point, input.ObjectId);
            }
            if (expression is null && StoryboardEasing.TryReadNamed(name, out var named)) return new(named);
            if (expression is null) throw input.Error(value.Point, "Unknown easing name.", "UVSB042");
        }
        if (expression is { } unexpected)
            throw input.Error(unexpected.Point, "custom-expr is only valid with ease=\"custom\".", "UVSB042");
        return new(discrete ? Ease.Step : Ease.Linear);
    }

    private static Sequence ReadSequence(NodeInput input)
    {
        input.Arity(0);
        var mode = input.Require("mode");
        var loop = Text(input, mode) switch
        {
            "once-hold" => false,
            "loop" => true,
            _ => throw input.Error(mode.Point, "Sequence mode must be 'once-hold' or 'loop'.")
        };
        var phase = input.Optional("phase-ms") is { } offset ? SequenceMilliseconds(input, offset, positive: false) : ExactBarTime.Zero;
        var block = input.NonEmptyBlock();
        var frames = new Frame[block.Count];
        var total = ExactBarTime.Zero;
        for (var i = 0; i < frames.Length; i++)
        {
            var node = block[i];
            var member = new NodeInput(node, input.ObjectId);
            if (node.Name != "frame") throw member.Error(node.Point, "Expected a sequence frame.");
            member.Arity(1);
            var id = Id(member, member.Argument(0));
            var duration = SequenceMilliseconds(member, member.Require("duration-ms"), positive: true);
            member.Leaf();
            total += duration;
            if (StoryboardSequenceTiming.DurationError(total) is { } error)
                throw member.Error(node.Point, error, "UVSB002");
            frames[i] = new(id, total, node.Point);
        }
        return new(loop, phase, frames);
    }

    private static ExactBarTime SequenceMilliseconds(NodeInput input, KdlValue value, bool positive)
    {
        if (value.Kind == KdlKind.Integer)
            return new(Integer(input, value, positive ? 1 : 0, MaxMediaMilliseconds), 0, 1);
        if (StoryboardSequenceTiming.TryReadFraction(value, positive, out var time)) return time;
        throw input.Error(value.Point, StoryboardSequenceTiming.MillisecondsError(positive));
    }

    private static StoryboardGradient ReadGradient(NodeInput input)
    {
        input.Arity(0);
        var from = new Vector2(Unit(input, input.Require("from-x")), Unit(input, input.Require("from-y")));
        var to = new Vector2(Unit(input, input.Require("to-x")), Unit(input, input.Require("to-y")));
        if (Vector2.DistanceSquared(from, to) < 1e-12f)
            throw input.Error(input.Point, "Gradient endpoints must be at least 0.000001 units apart.");
        var block = input.NonEmptyBlock();
        var stops = new StoryboardGradientStop[block.Count];
        for (var i = 0; i < stops.Length; i++)
        {
            var node = block[i];
            var stop = new NodeInput(node, input.ObjectId);
            if (node.Name != "stop") throw stop.Error(node.Point, "Expected a gradient stop.");
            stop.Arity(0);
            var atValue = stop.Require("at");
            var at = Unit(stop, atValue);
            if (i > 0 && ((double)at - stops[i - 1].At) * (StoryboardLimits.GradientRampWidth - 1) < 1)
                throw stop.Error(atValue.Point, $"Gradient stops must be increasing and separated by at least 1/{StoryboardLimits.GradientRampWidth - 1} of the ramp.");
            stops[i] = new(at, Color(stop, stop.Require("color"), true));
            stop.Leaf();
        }
        if (stops.Length < 2 || stops[0].At != 0 || stops[^1].At != 1)
            throw input.Error(input.Point, "Gradient requires endpoints at 0 and 1.");
        return new(from, to, stops);
    }

    private ClipRect ReadLocalRect(NodeInput input, Clock clock)
    {
        input.Arity(0);
        var rect = new LocalRect(Measure(input, input.Require("x")), Measure(input, input.Require("y")),
            Number(input, input.Require("width"), 0, MaxMeasure), Number(input, input.Require("height"), 0, MaxMeasure));
        Key[]?[]? tracks = null;
        foreach (var child in input.Block(required: false))
        {
            var track = new NodeInput(child, input.ObjectId);
            if (child.Name != "track") throw track.Error(child.Point, "clip-rect children must be tracks.");
            track.Arity(1);
            var arg = track.Argument(0);
            var name = Text(track, arg);
            var property = name switch
            {
                "x" => ClipProperty.X, "y" => ClipProperty.Y,
                "width" => ClipProperty.Width, "height" => ClipProperty.Height,
                _ => throw track.Error(arg.Point, $"Unknown clip-rect property '{name}'.")
            };
            tracks ??= new Key[4][];
            if (tracks[(int)property] is not null) throw track.Error(arg.Point, $"Duplicate clip-rect track '{name}'.", "UVSB041");
            tracks[(int)property] = ReadKeys(track, clock, name, (key, value) =>
                new(Number(key, value, property is ClipProperty.X or ClipProperty.Y ? -MaxMeasure : 0, MaxMeasure), 0, 0), clip: true);
        }
        return new(rect, tracks);
    }

    private static Property ReadProperty(NodeInput input, KdlValue arg, string name, NodeKind kind) => name switch
    {
        "position.x" => Property.X, "position.y" => Property.Y,
        "scale.x" => Property.ScaleX, "scale.y" => Property.ScaleY,
        "rotation" => Property.Rotation, "visible" => Property.Visible,
        "opacity" when kind != NodeKind.Group => Property.Opacity,
        "tint" when kind != NodeKind.Group => Property.Tint,
        "flip-x" when kind != NodeKind.Group => Property.FlipX,
        "flip-y" when kind != NodeKind.Group => Property.FlipY,
        "blend" when kind != NodeKind.Group => Property.Blend,
        _ => throw input.Error(arg.Point, $"Unknown or unsupported property '{name}'.")
    };

    private static Vector3 PropertyValue(NodeInput input, KdlValue value, Property property)
    {
        if (property == Property.Tint)
        {
            var color = Color(input, value, false).ToLinearRgba();
            return new(color.X, color.Y, color.Z);
        }
        var scalar = property switch
        {
            Property.Opacity => Unit(input, value),
            Property.ScaleX or Property.ScaleY => Number(input, value, 0, MaxScale),
            Property.Rotation => Number(input, value, -360_000, 360_000),
            Property.Visible or Property.FlipX or Property.FlipY => value.Kind == KdlKind.Boolean
                ? value.Text == "#true" ? 1f : 0f
                : throw input.Error(value.Point, "Expected a #true or #false boolean."),
            Property.Blend => Text(input, value) switch
            {
                "normal" => (float)StoryboardBlend.Normal,
                "add" => (float)StoryboardBlend.Add,
                _ => throw input.Error(value.Point, "Blend must be 'normal' or 'add'.")
            },
            _ => Measure(input, value)
        };
        return new(scalar, 0, 0);
    }

    private void ValidateReferences(SceneNode scene)
    {
        if (scene.ImageId is { } image && !_images.ContainsKey(image))
            throw new StoryboardError("UVSB030", scene.Point, scene.Id, $"Unknown image '{image}'.");
        if (scene.Sequence is { } sequence)
            foreach (var frame in sequence.Frames)
                if (!_images.ContainsKey(frame.ImageId))
                    throw new StoryboardError("UVSB030", frame.Point, scene.Id, $"Unknown frame image '{frame.ImageId}'.");
        foreach (var child in scene.Children) ValidateReferences(child);
    }

    private static SceneNode[] Sort(List<SceneNode> scenes)
    {
        var result = scenes.ToArray();
        Array.Sort(result, (left, right) => left.Order != right.Order ? left.Order.CompareTo(right.Order)
            : StringComparer.Ordinal.Compare(left.Id, right.Id));
        return result;
    }

    private static Clock ReadClock(NodeInput input)
    {
        var value = input.Require("clock");
        return Text(input, value) switch
        {
            "media-ms" => Clock.Media, "bar" => Clock.Bar,
            _ => throw input.Error(value.Point, "Clock must be 'media-ms' or 'bar'.")
        };
    }

    private static ExactBarTime Time(NodeInput input, KdlValue value, Clock clock)
    {
        if (clock == Clock.Media) return new(Integer(input, value, 0, MaxMediaMilliseconds), 0, 1);
        if (value.Kind == KdlKind.String)
        {
            var text = value.Text.AsSpan();
            var plus = text.IndexOf('+');
            if (plus < 0 && CanonicalDigits(text, out var whole) && whole <= StoryboardLimits.MaxBar)
                return new(whole, 0, 1);
            if (plus > 0 && CanonicalDigits(text[..plus], out var bar) && bar < StoryboardLimits.MaxBar)
            {
                var fraction = text[(plus + 1)..];
                var slash = fraction.IndexOf('/');
                if (slash > 0 && CanonicalDigits(fraction[..slash], out var numerator) &&
                    CanonicalDigits(fraction[(slash + 1)..], out var denominator) &&
                    numerator > 0 && denominator > numerator && denominator <= ExactBarTime.MaxSafeInteger &&
                    BigInteger.GreatestCommonDivisor(numerator, denominator) == BigInteger.One)
                    return new(bar, numerator, denominator);
            }
        }
        throw input.Error(value.Point, "Expected a canonical, bounded BarTime string (for example '8' or '8+1/4').", "UVSB040");
    }

    private static bool CanonicalDigits(ReadOnlySpan<char> chars, out long value)
    {
        value = 0;
        if (chars.Length is < 1 or > 16 || chars.Length > 1 && chars[0] == '0') return false;
        foreach (var c in chars)
        {
            if (c is < '0' or > '9') return false;
            value = value * 10 + c - '0';
        }
        return true;
    }

    private static ExactBarTime TimeLimit(Clock clock) => new(clock == Clock.Bar ? StoryboardLimits.MaxBar : MaxMediaMilliseconds, 0, 1);

    private static NodeInput Identified(KdlNode node, string? parent)
    {
        var input = new NodeInput(node, parent);
        input.Arity(1);
        return new NodeInput(node, Id(input, input.Argument(0)));
    }

    private static string Id(NodeInput input, KdlValue value)
    {
        var id = Text(input, value);
        if (!IsValidId(id))
            throw input.Error(value.Point, "ID must be nonempty, bounded and free of control characters or surrounding whitespace.");
        return id;
    }

    internal static bool IsValidId(string id)
    {
        if (id is not { Length: >= 1 and <= 128 } || id != id.Trim()) return false;
        for (var index = 0; index < id.Length;)
        {
            if (!System.Text.Rune.TryGetRuneAt(id, index, out var rune) || System.Text.Rune.GetUnicodeCategory(rune) is
                UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return false;
            index += rune.Utf16SequenceLength;
        }
        return true;
    }

    private static string Text(NodeInput input, KdlValue value) => value.Kind == KdlKind.String ? value.Text
        : throw input.Error(value.Point, "Expected a double-quoted string.");

    private static int Integer(NodeInput input, KdlValue value, int min, int max) =>
        value.Kind == KdlKind.Integer && int.TryParse(value.Text, NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var integer) && integer >= min && integer <= max
            ? integer : throw input.Error(value.Point, $"Expected an integer in [{min}, {max}].");

    private static float Number(NodeInput input, KdlValue value, float min, float max) => (float)Number64(input, value, min, max);

    private static double Number64(NodeInput input, KdlValue value, double min, double max)
    {
        if (value.Kind is not (KdlKind.Integer or KdlKind.Decimal) ||
            !double.TryParse(value.Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || number < min || number > max)
            throw input.Error(value.Point, $"Expected a finite decimal in [{min}, {max}].");
        return number;
    }

    private static float Unit(NodeInput input, KdlValue value) => Number(input, value, 0, 1);
    private static float Measure(NodeInput input, KdlValue value) => Number(input, value, -MaxMeasure, MaxMeasure);
    private static float PositiveMeasure(NodeInput input, string name)
    {
        var value = input.Require(name);
        var number = Number(input, value, 0, MaxMeasure);
        return number > 0 ? number : throw input.Error(value.Point, $"{name} must be positive.");
    }

    private static StoryboardColor Color(NodeInput input, KdlValue value, bool allowAlpha)
    {
        var text = Text(input, value);
        if (text.Length != 7 && !(allowAlpha && text.Length == 9) || text[0] != '#')
            throw InvalidColor();
        uint rgba = 0;
        foreach (var c in text.AsSpan(1))
        {
            var nibble = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => throw InvalidColor()
            };
            rgba = rgba << 4 | (uint)nibble;
        }
        if (text.Length == 7) rgba = rgba << 8 | 255;
        return new((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);

        StoryboardError InvalidColor() =>
            input.Error(value.Point, allowAlpha ? "Expected #RRGGBB or #RRGGBBAA." : "Expected opaque #RRGGBB.");
    }

    private sealed class NodeInput(KdlNode node, string? objectId)
    {
        private readonly HashSet<string> _used = new(StringComparer.Ordinal);
        internal string? ObjectId => objectId;
        internal SourcePoint Point => node.Point;
        internal void Arity(int count)
        {
            if (node.Arguments.Count != count)
                throw Error(node.Arguments.Count > count ? node.Arguments[count].Point : Point,
                    $"'{node.Name}' requires exactly {count} positional argument(s).");
        }
        internal KdlValue Argument(int i) => i < node.Arguments.Count ? node.Arguments[i]
            : throw Error(Point, $"Missing positional argument for '{node.Name}'.");
        internal KdlValue Require(string name) => Optional(name)
            ?? throw Error(Point, $"Missing '{name}' parameter on '{node.Name}'.");
        internal KdlValue? Optional(string name)
        {
            if (!node.Parameters.TryGetValue(name, out var parameter)) return null;
            _used.Add(name);
            return parameter.Value;
        }
        internal void Leaf()
        {
            CheckParameters();
            if (node.Children is not null) throw Error(Point, $"'{node.Name}' cannot have children.");
        }
        internal List<KdlNode> Block(bool required = true)
        {
            CheckParameters();
            return node.Children ?? (required ? throw Error(Point, $"'{node.Name}' requires a child block.") : []);
        }
        internal List<KdlNode> NonEmptyBlock()
        {
            var children = Block();
            return children.Count > 0 ? children : throw Error(Point, $"'{node.Name}' cannot be empty.");
        }
        private void CheckParameters()
        {
            if (_used.Count == node.Parameters.Count) return;
            foreach (var (name, parameter) in node.Parameters)
                if (!_used.Contains(name)) throw Error(parameter.Point, $"Unknown or unsupported '{name}' parameter on '{node.Name}'.");
        }
        internal StoryboardError Error(SourcePoint point, string message, string code = "UVSB020") =>
            new(code, point, objectId, message);
    }
}
