using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Binds declared images to validated dimensions and builds seekable timing tables.</summary>
internal sealed class StoryboardCompiler
{
    private readonly Dictionary<string, BoundImage> _images;
    // All placements in this compiler use the same resolved image bindings. Never reuse
    // tables between compilers, even when they compile the same authored document.
    private Dictionary<Sequence, SamplerFrames>? _sequenceTables;
    private readonly List<StoryboardGradient> _gradients = [];
    private readonly HashSet<StoryboardGradient> _seenGradients = [];
    private readonly V2BpmTimeline? _timeline;
    private readonly StoryboardBarClock? _barClock;
    private int _momentCount;
    private int _textureUseCount;
    private int _drawCount;
    private int _clipCapacity;
    private StoryboardStage? _filterParent;
    private int _filterPasses;
    private int _worldCount, _stageParts, _modelCount;
    private long _worldPixels, _meshElements;
    private readonly List<ParticleBudgetEdge> _particleEdges = [];

    internal StoryboardCompiler(V2BpmTimeline? timeline) : this(timeline, new(StringComparer.Ordinal)) { }

    private StoryboardCompiler(V2BpmTimeline? timeline, Dictionary<string, BoundImage> images)
    {
        _timeline = timeline;
        _barClock = timeline is null ? null : new(timeline);
        _images = images;
    }

    internal StoryboardSampler Compile(StoryboardDocument document, IReadOnlyDictionary<string, StoryboardTextureSize> metadata)
    {
        var bound = new Dictionary<string, StoryboardTextureSize>(StringComparer.Ordinal);
        foreach (var (id, size) in metadata)
            if (document.Assets.ContainsKey(id)) bound.Add(id, size);
        var pathSizes = new Dictionary<string, StoryboardTextureSize>(StringComparer.Ordinal);
        foreach (var asset in document.AssetDeclarations)
        {
            if (!bound.TryGetValue(asset.Id, out var size))
                throw Error(asset.Point, asset.Id, $"Missing texture metadata for '{asset.Path}'.", "UVSB050");
            if (size.Width is <= 0 or > StoryboardLimits.MaxTextureDimension ||
                size.Height is <= 0 or > StoryboardLimits.MaxTextureDimension)
                throw Error(asset.Point, asset.Id, "Texture dimension limit exceeded.", "UVSB050");
            if (!pathSizes.TryAdd(asset.Path, size) && pathSizes[asset.Path] != size)
                throw Error(asset.Point, asset.Id, $"Conflicting dimensions for '{asset.Path}'.", "UVSB050");
            _images.Add(asset.Id, new(new(asset.Id, null), new(size.Width, size.Height)));
        }
        foreach (var region in document.RegionDeclarations)
        {
            var root = _images[region.AssetId];
            var crop = region.Crop;
            StoryboardScenePreflight.CheckRegion(region, (int)root.Size.X, (int)root.Size.Y);
            _images.Add(region.Id, new(new(region.AssetId, crop), new(crop.Width, crop.Height)));
        }

        if (document.Fragments.Length > 0)
        {
            var placed = StoryboardScenePreflight.CheckExpansion(document);
            ValidateUnplacedFragments(document, placed);
            if (placed.Count > 0) _sequenceTables = new(ReferenceEqualityComparer.Instance);
        }

        var roots = new SamplerRoot[document.Roots.Length];
        for (var i = 0; i < roots.Length; i++)
        {
            var root = document.Roots[i];
            if (root.Clock == Clock.Bar && _timeline is null)
            {
                var error = Error(root.Point, root.Id, "A bar clock requires a strict v2 BPM timeline.", "UVSB052");
                if (root.Fragment is { } fragment) error.AddFragmentContext(fragment.Id, root.Id);
                throw error;
            }
            var table = new MomentBuilder();
            var compiled = root.Emitter is null ? BuildNode(root, table, 0, new(1, 0), null) : BuildEmitter(root, document.Particles.Root(root));
            _textureUseCount = AddTextureWork(_textureUseCount + (long)compiled.TextureUseCost, root);
            roots[i] = new(compiled, BuildTimeTable(table, root.Clock, ExactBarTime.Zero));
        }
        return new(roots, document.Assets, _gradients.AsReadOnly(), _drawCount + CheckParticleBudget(_particleEdges), _clipCapacity,
            BuildHud(document.HudOverrides), _stageParts != 0);
    }

    internal static void CheckMediaParticleBudget(StoryboardDocument document)
    {
        List<ParticleBudgetEdge>? edges = null;
        foreach (var root in document.Roots)
            if (root is { Kind: NodeKind.Emitter, Clock: Clock.Media })
                SamplerEmitter.Compile(root, document.Particles.Root(root), static (time, _) => new((long)time.Bar / 1000d, (long)time.Bar, null), edges ??= []);
        if (edges is not null) CheckParticleBudget(edges);
    }

    private static int CheckParticleBudget(List<ParticleBudgetEdge> edges)
    {
        edges.Sort(static (a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Delta.CompareTo(b.Delta));
        var count = 0L;
        var peak = 0L;
        var integration = 0L;
        foreach (var edge in edges)
        {
            count += edge.Delta;
            integration += edge.Integration;
            if (count > StoryboardLimits.MaxParticleCandidates)
                throw Error(edge.Source.Point, edge.Source.Id,
                    $"Overlapping emitters exceed {StoryboardLimits.MaxParticleCandidates} particle candidates.", "UVSB002");
            if (integration > ParticleGraph.MaxFieldOperationsPerSample)
                throw Error(edge.Source.Point, edge.Source.Id, "Overlapping emitters exceed the custom field integration budget.", "UVSB002");
            peak = Math.Max(peak, count);
        }
        return (int)peak;
    }

    private SamplerHudWindow[]?[] BuildHud(HudDeclaration[] declarations)
    {
        if (declarations.Length == 0) return [];
        var result = new SamplerHudWindow[StoryboardHudTargetCodec.Count][];
        foreach (var group in declarations.GroupBy(source => source.Target))
        {
            var id = StoryboardHudTargetCodec.ToCanonicalName(group.Key);
            var windows = new List<(SamplerHudWindow Sample, HudDeclaration Source)>();
            foreach (var source in group)
            {
                if (source.Clock == Clock.Bar && _timeline is null)
                    throw Error(source.Point, id, "A bar clock requires a strict v2 BPM timeline.", "UVSB052");
                var moments = new MomentBuilder();
                var first = moments.Add(source.Active.From, source.Point, id);
                var last = moments.Add(source.Active.Until, source.Point, id);
                var opacity = BuildTrack(id, source.Clock, source.Opacity, moments);
                var tint = BuildTrack(id, source.Clock, source.Tint, moments);
                var table = BuildTimeTable(moments, source.Clock, ExactBarTime.Zero);
                windows.Add((new(new(table[first].Seconds, table[last].Seconds, table), source.Base, opacity, tint), source));
            }
            var sorted = windows.OrderBy(entry => entry.Sample.Window.From).ToArray();
            for (var i = 1; i < sorted.Length; i++)
            {
                var (previous, previousSource) = sorted[i - 1];
                var (current, currentSource) = sorted[i];
                var relation = previous.Window.Until.CompareTo(current.Window.From);
                if (relation == 0)
                {
                    // Rounded-equal doubles can hide either a real overlap or a gap. Only an
                    // exact common boundary is permitted, even between different clock domains.
                    var previousEnd = previousSource.Active.Until;
                    var currentStart = currentSource.Active.From;
                    relation = previousSource.Clock == currentSource.Clock ? previousEnd.CompareTo(currentStart)
                        : ExactHudEdge(previousSource, previousEnd, id).CompareTo(ExactHudEdge(currentSource, currentStart, id));
                    if (relation < 0)
                        throw Error(currentSource.Point, id, "Distinct HUD boundaries cannot be distinguished at runtime.", "UVSB052");
                }
                if (relation > 0)
                    throw Error(currentSource.Point, id, "HUD active intervals for the same target cannot overlap on the media timeline.", "UVSB080");
            }
            result[(int)group.Key] = Array.ConvertAll(sorted, entry => entry.Sample);
        }
        return result;
    }

    private ExactBarTime ExactHudEdge(HudDeclaration source, ExactBarTime edge, string id) => source.Clock == Clock.Bar
        ? _barClock!.SecondsAt(edge, source.Point, id) : edge / 1000;

    private void ValidateUnplacedFragments(StoryboardDocument document, HashSet<StoryboardFragment> used)
    {
        foreach (var fragment in document.Fragments)
        {
            if (used.Contains(fragment)) continue;
            try
            {
                // Validate unplaced geometry and image/sequence bindings without emitting
                // drawables, gradients, or requiring a timeline for an unused bar clock.
                var check = new StoryboardCompiler(null, _images);
                check.BuildChildren(fragment.Children, new MomentBuilder(), 0, new(1, 0), null);
            }
            catch (StoryboardError error)
            {
                error.AddFragmentContext(fragment.Id);
                throw;
            }
        }
    }

    private SamplerNode BuildClip(SceneNode source, Repeat repeat, int clipDepth, StoryboardGeometryBounds parent,
        AncestorBoundaries? ancestors)
    {
        int? repeatIndex = null;
        try
        {
            var inner = new MomentBuilder();
            // Include both clip edges so a rounded-equal child key cannot slip across a window edge.
            var first = inner.Add(ExactBarTime.Zero, source.Point, source.Id);
            var last = inner.Add(repeat.Duration, source.Point, source.Id);
            var children = BuildChildren(source.Fragment?.Children ?? source.Children, inner, clipDepth, parent, null);
            var childUses = children.Sum(child => (long)child.TextureUseCost);
            var textureUseCost = childUses == 0 ? 0 : AddTextureWork(1 + (1 + childUses) * repeat.Count, source);
            if (_momentCount + (long)repeat.Count * inner.Count > StoryboardLimits.MaxCompiledMoments)
                throw Error(source.Point, source.Id, "Expanded timing table limit exceeded.", "UVSB002");
            var windows = new SamplerWindow[repeat.Count];
            var start = repeat.At;
            for (var i = 0; i < windows.Length; i++)
            {
                repeatIndex = i;
                var table = BuildTimeTable(inner, source.Clock, start, ancestors);
                var startTime = table[first].Seconds;
                var endTime = table[last].Seconds;
                if (i > 0 && (windows[i - 1].Until > startTime ||
                    repeat.Period > repeat.Duration && windows[i - 1].Until == startTime))
                    throw Error(source.Point, source.Id, "Repeat boundaries cannot be distinguished at runtime.", "UVSB052");
                windows[i] = new(startTime, endTime, table);
                start += repeat.Period;
            }
            return new(source)
            {
                Windows = windows, Children = children, TextureUseCost = textureUseCost,
                TextureChildren = Array.FindAll(children, child => child.TextureUseCost > 0)
            };
        }
        catch (StoryboardError error) when (source.Fragment is not null)
        {
            error.AddFragmentContext(source.Fragment.Id, source.Id, repeatIndex);
            throw;
        }
    }

    private SamplerNode BuildEmitter(SceneNode source, ParticleType type)
    {
        var emitter = SamplerEmitter.Compile(source, type, (time, point) =>
            ResolveTime(source.Clock, time, point, source.Id, retainAnchor: true), _particleEdges, imageId => _images[imageId].Image);
        return new(source)
        {
            Emitter = emitter,
            TextureUseCost = AddTextureWork((long)emitter.ImageUses.Length * (1 + emitter.Bursts.Length), source)
        };
    }

    private SamplerNode BuildNode(SceneNode source, MomentBuilder moments, int clipDepth, StoryboardGeometryBounds parent,
        AncestorBoundaries? ancestors)
    {
        if (source.Repeat is { } repeat) return BuildClip(source, repeat, clipDepth, parent, ancestors);

        var world = parent.IncludeTransform(source);
        var tracks = source.Tracks;
        var node = new SamplerNode(source)
        {
            HasAnimatedPosition = source.Path is not null || tracks[(int)Property.X] is not null || tracks[(int)Property.Y] is not null,
            HasAnimatedBasis = tracks[(int)Property.ScaleX] is not null || tracks[(int)Property.ScaleY] is not null ||
                tracks[(int)Property.Rotation] is not null,
            BaseTransform = StoryboardSampler.CreateTransform(
                new(source.Base[(int)Property.X].X, source.Base[(int)Property.Y].X),
                source.Base[(int)Property.ScaleX].X, source.Base[(int)Property.ScaleY].X, source.Base[(int)Property.Rotation].X)
        };
        if (source.Active is { } active)
        {
            node.First = moments.Add(active.From, source.Point, source.Id);
            node.Last = moments.Add(active.Until, source.Point, source.Id);
        }
        BuildTracks(source, source.Tracks, node.Tracks, moments);
        if (source.Path is { } path)
        {
            node.Path = new SamplerPathKey[path.Length];
            for (var i = 0; i < path.Length; i++)
            {
                var key = path[i];
                var index = moments.Add(key.At, key.Point, source.Id);
                node.Path[i] = new(index, key.Position, key.C1, key.C2, key.Easing);
                if (source.Clock == Clock.Bar && i > 0 && path[i - 1].Easing.Kind != Ease.Step)
                    moments.AddSegment(node.Path[i - 1].Index, index);
            }
        }
        if (source.Kind == NodeKind.Group)
        {
            if (source.ClipRect is { } clip)
            {
                _clipCapacity += ++clipDepth;
                world.CheckClip(source, clip);
                SamplerKey[]?[]? clipTracks = null;
                if (clip.Tracks is { } tracksToCompile)
                {
                    clipTracks = new SamplerKey[tracksToCompile.Length][];
                    BuildTracks(source, tracksToCompile, clipTracks, moments);
                }
                node.ClipRect = new(clip.Base, clipTracks);
            }
            if (source.Clock == Clock.Bar && (source.Active is not null || tracks[(int)Property.Visible] is not null ||
                source.ClipRect?.Tracks is not null))
                ancestors = new(source, ancestors);
            BindStage();
            var outer = _filterParent;
            if (node.Stage != null) _filterParent = node.Stage.Stage;
            node.Children = BuildChildren(source.Children, moments, clipDepth, world, ancestors);
            _filterParent = outer;
            var uses = node.Children.Sum(child => (long)child.TextureUseCost);
            if (uses > 0)
            {
                node.TextureUseCost = AddTextureWork(uses + 1, source);
                node.TextureChildren = Array.FindAll(node.Children, child => child.TextureUseCost > 0);
            }
            return node;
        }
        _drawCount++;
        if (node.Gradient is { } gradient && _seenGradients.Add(gradient)) _gradients.Add(gradient);
        if (source.ImageId is { } id)
        {
            var img = _images[id];
            node.Image = img.Image;
            node.Size = img.Size;
            node.TextureUseCost = 1;
        }
        if (source.Sequence is { } sequence)
        {
            moments.MarkSequence(node.First, anchor: true);
            moments.MarkSequence(node.Last, anchor: false);
            var table = BindSequence(sequence, source.Id);
            node.Size = table.Size;
            node.Frames = table;
            node.TextureUseCost = table.DistinctImages.Length;
        }
        BindStage();
        world.Check(source, node.Size.X, node.Size.Y);
        // Images (including atlas/sequence frames) bind the final local size above.
        node.Origin = -(node.Size * source.Pivot);
        node.HasAnimatedFlip = tracks[(int)Property.FlipX] is not null || tracks[(int)Property.FlipY] is not null;
        node.BasePivotTransform = StoryboardSampler.CreatePivotTransform(node.Origin,
            source.Base[(int)Property.FlipX].X, source.Base[(int)Property.FlipY].X);
        return node;

        void BindStage()
        {
            if (source.Stage is { } stage)
            {
                // Each placement owns its render targets and materials. Repeat windows share that placement.
                var surface = stage.Stage;
                if (surface.IsFilter)
                {
                    if ((_filterPasses += surface.Parts.Count) > 8)
                        throw Error(source.Point, source.Id, "At most eight filter passes per storyboard.", "UVSB002");
                    node.Size = new(surface.Width, surface.Height);
                    _drawCount++;
                }
                if (surface.IsWorld && (++_worldCount > 32 ||
                    (_worldPixels += (long)surface.Width * (long)surface.Height) > StoryboardRenderPlan.MaxPixels))
                    throw Error(source.Point, source.Id, "3D render target budget exceeded.", "UVSB002");
                var meshes = new HashSet<IReadOnlyList<StoryboardVertex>>(ReferenceEqualityComparer.Instance);
                foreach (var part in surface.Parts)
                    if (++_stageParts > 4096 || (part.Model != null && ++_modelCount > 128) ||
                        (part.Kind == StoryboardPartKind.Mesh && meshes.Add(part.Vertices) &&
                         (_meshElements += part.Vertices.Count + part.Indices.Count) > 1_000_000))
                        throw Error(source.Point, source.Id, "Stage instance or geometry budget exceeded.", "UVSB002");
                // A surface track and all its inherited uses share one immutable curve in this time table.
                var boundKeys = new Dictionary<Key[], SamplerKey[]>();
                var curves = new StageCurve[stage.Channels.Length][];
                for (int i = 0; i < curves.Length; i++)
                {
                    var names = stage.Stage.Parts[i].Channels;
                    curves[i] = new StageCurve[names.Count];
                    for (int j = 0; j < names.Count; j++)
                    {
                        var ch = stage.Channels[i][j];
                        SamplerKey[]? keys = null;
                        if (ch.Keys != null && !boundKeys.TryGetValue(ch.Keys, out keys))
                        {
                            keys = BuildTrack(source.Id, source.Clock, ch.Keys, moments)!;
                            boundKeys.Add(ch.Keys, keys);
                        }
                        curves[i][j] = new(ch.Base, keys, names[j] == "progress");
                    }
                }
                node.Stage = new(surface with { Width = node.Size.X, Height = node.Size.Y, MaxScale = world.Scale, FilterParent = _filterParent }, curves);
            }
        }
    }

    private SamplerFrames BindSequence(Sequence sequence, string id)
    {
        if (_sequenceTables is { } tables && tables.TryGetValue(sequence, out var cached)) return cached;

        var frames = new SamplerFrame[sequence.Frames.Length];
        var size = _images[sequence.Frames[0].ImageId].Size;
        var legacy = sequence.PhaseMilliseconds.IsZero;
        for (var i = 0; i < frames.Length; i++)
        {
            var frame = sequence.Frames[i];
            var img = _images[frame.ImageId];
            StoryboardScenePreflight.CheckSequenceSize(img.Size == size, frame.Point, id);
            legacy &= frame.EndMilliseconds.Numerator.IsZero;
            frames[i] = new(img.Image, frame.EndMilliseconds / 1000, (int)frame.EndMilliseconds.Bar);
        }
        var distinct = frames.Select(frame => frame.Image).Distinct().ToArray();
        var table = new SamplerFrames(sequence.Loop, frames, distinct, size, sequence.PhaseMilliseconds / 1000, legacy);
        _sequenceTables?.Add(sequence, table);
        return table;
    }

    private static void BuildTracks(SceneNode source, Key[]?[] authored, SamplerKey[]?[] compiled, MomentBuilder moments)
    {
        for (var i = 0; i < authored.Length; i++)
            compiled[i] = BuildTrack(source.Id, source.Clock, authored[i], moments);
    }

    private static SamplerKey[]? BuildTrack(string id, Clock clock, Key[]? track, MomentBuilder moments)
    {
        if (track is null) return null;
        var keys = new SamplerKey[track.Length];
        for (var i = 0; i < track.Length; i++)
        {
            var key = track[i];
            var index = moments.Add(key.At, key.Point, id);
            keys[i] = new(index, key.Value, key.Easing, key.Curve);
            if (clock == Clock.Bar && i > 0 && track[i - 1].Easing.Kind != Ease.Step)
                moments.AddSegment(keys[i - 1].Index, index);
        }
        return keys;
    }

    private SamplerNode[] BuildChildren(SceneNode[] authored, MomentBuilder moments, int clipDepth, StoryboardGeometryBounds parent,
        AncestorBoundaries? ancestors)
    {
        var children = new SamplerNode[authored.Length];
        for (var i = 0; i < children.Length; i++) children[i] = BuildNode(authored[i], moments, clipDepth, parent, ancestors);
        return children;
    }

    private static int AddTextureWork(long cost, SceneNode source) => cost <= StoryboardLimits.MaxCompiledTextureUses
        ? (int)cost : throw Error(source.Point, source.Id, "Expanded texture usage table limit exceeded.", "UVSB002");

    private SamplerTimeTable BuildTimeTable(MomentBuilder builder, Clock clock, ExactBarTime start,
        AncestorBoundaries? ancestors = null)
    {
        if (builder.Count == 0) return SamplerTimeTable.Empty;
        var entries = builder.SortedEntries;
        CountMoments(entries.Length, entries[0]);
        var result = new SamplerMoment[entries.Length];
        var previousSeconds = double.NegativeInfinity;
        foreach (var entry in entries)
        {
            var absolute = start.IsZero ? entry.Time : start + entry.Time;
            var moment = ResolveTime(clock, absolute, entry.Point, entry.Id, entry.ForSequence, entry.SequenceAnchor);
            if (moment.Seconds <= previousSeconds)
                throw Error(entry.Point, entry.Id, "Distinct authored times cannot be distinguished at runtime.", "UVSB052");
            for (var ancestor = ancestors; ancestor is not null; ancestor = ancestor.Parent)
            {
                var boundaries = ancestor.Seconds ??= ResolveAncestorBoundaries(ancestor.Source);
                if (boundaries.TryGetValue(moment.Seconds, out var boundary) && absolute != boundary)
                    throw Error(entry.Point, entry.Id, "Clip time cannot be distinguished from an ancestor boundary.", "UVSB052");
            }
            previousSeconds = moment.Seconds;
            result[entry.Index] = moment;
        }

        Dictionary<SamplerSegment, SamplerProgressPoint[]>? interpolation = null;
        foreach (var segment in builder.Segments)
        {
            var first = builder[segment.Start];
            var last = builder[segment.End];
            var from = start.IsZero ? first.Time : start + first.Time;
            var until = start.IsZero ? last.Time : start + last.Time;
            var secondsFrom = result[segment.Start].Seconds;
            var secondsUntil = result[segment.End].Seconds;
            List<SamplerProgressPoint>? points = null;
            var span = ExactBarTime.Zero;
            foreach (var change in _timeline!.ChangesInside(from, until))
            {
                CountMoments(1, first);
                var at = ResolveTime(clock, change, first.Point, first.Id).Seconds;
                if (at <= secondsFrom || at >= secondsUntil || (points is not null && at <= points[^1].Seconds))
                    throw Error(first.Point, first.Id, "A BPM transition in an interpolated segment cannot be distinguished at runtime.", "UVSB052");
                if (points is null)
                {
                    span = last.Time - first.Time;
                    points = [];
                }
                var fraction = ((change - from) / span).ToDouble();
                points.Add(new(at, fraction));
            }
            if (points is not null) (interpolation ??= []).Add(segment, points.ToArray());
        }
        return new(result, interpolation);
    }

    private Dictionary<double, ExactBarTime> ResolveAncestorBoundaries(SceneNode source)
    {
        var result = new Dictionary<double, ExactBarTime>();
        if (source.Active is { } active)
        {
            Add(active.From, source.Point);
            Add(active.Until, source.Point);
        }
        if (source.Tracks[(int)Property.Visible] is { } track)
            foreach (var key in track) Add(key.At, key.Point);
        if (source.ClipRect?.Tracks is { } clipTracks)
            foreach (var clipTrack in clipTracks)
                if (clipTrack is not null)
                    foreach (var key in clipTrack) Add(key.At, key.Point);
        return result;

        void Add(ExactBarTime time, SourcePoint point)
        {
            var seconds = ResolveTime(Clock.Bar, time, point, source.Id).Seconds;
            if (!result.TryAdd(seconds, time) && result[seconds] != time)
                throw Error(point, source.Id, "Distinct ancestor times cannot be distinguished at runtime.", "UVSB052");
        }
    }

    private void CountMoments(int count, MomentEntry source)
    {
        if ((_momentCount += count) > StoryboardLimits.MaxCompiledMoments)
            throw Error(source.Point, source.Id, "Expanded timing table limit exceeded.", "UVSB002");
    }

    private SamplerMoment ResolveTime(Clock clock, ExactBarTime time, SourcePoint point, string id,
        bool forSequence = false, bool retainAnchor = false)
    {
        if (clock == Clock.Media)
        {
            var ms = (long)time.Bar;
            return new(ms / 1000d, ms, null);
        }
        var exactSeconds = _barClock!.SecondsAt(time, point, id);
        var seconds = exactSeconds.ToDouble();
        if (!double.IsFinite(seconds) || forSequence && Math.Abs(seconds) > (1L << 40))
            throw Error(point, id, "Resolved media time is outside the supported runtime range.", "UVSB052");
        var anchor = retainAnchor ? new SamplerExactAnchor(exactSeconds,
            (exactSeconds - ExactBarTime.FromDouble(seconds)).ToDouble()) : null;
        return new(seconds, -1, anchor);
    }

    private sealed class AncestorBoundaries(SceneNode source, AncestorBoundaries? parent)
    {
        internal SceneNode Source { get; } = source;
        internal AncestorBoundaries? Parent { get; } = parent;
        internal Dictionary<double, ExactBarTime>? Seconds { get; set; }
    }

    private static StoryboardError Error(SourcePoint point, string id, string message, string code) =>
        new(code, point, id, message);

    private readonly record struct BoundImage(StoryboardImage Image, Vector2 Size);

    private sealed class MomentBuilder
    {
        private readonly Dictionary<ExactBarTime, int> _indices = new();
        private readonly List<MomentEntry> _entries = [];
        private HashSet<SamplerSegment>? _segments;
        private MomentEntry[]? _sorted;
        public int Count => _entries.Count;
        public MomentEntry this[int index] => _entries[index];
        public IEnumerable<SamplerSegment> Segments => _segments ?? Enumerable.Empty<SamplerSegment>();
        public MomentEntry[] SortedEntries => _sorted ??= _entries.OrderBy(entry => entry.Time).ToArray();

        public int Add(ExactBarTime time, SourcePoint point, string id)
        {
            if (_indices.TryGetValue(time, out var existing)) return existing;
            var index = _entries.Count;
            _indices.Add(time, index);
            _entries.Add(new(time, index, point, id, false, false));
            return index;
        }

        public void AddSegment(int start, int end) => (_segments ??= []).Add(new(start, end));

        public void MarkSequence(int index, bool anchor) => _entries[index] = _entries[index] with
        {
            ForSequence = true, SequenceAnchor = anchor || _entries[index].SequenceAnchor
        };
    }

    private readonly record struct MomentEntry(ExactBarTime Time, int Index, SourcePoint Point, string Id,
        bool ForSequence, bool SequenceAnchor);
}

internal readonly record struct SamplerRoot(SamplerNode Node, SamplerTimeTable Moments);
internal readonly record struct SamplerWindow(double From, double Until, SamplerTimeTable Moments);
internal readonly record struct SamplerMoment(double Seconds, long Milliseconds, SamplerExactAnchor? Anchor)
{
    internal double AfterMilliseconds(long relativeMilliseconds)
    {
        if (relativeMilliseconds == 0) return Seconds;
        if (Milliseconds >= 0) return (Milliseconds + relativeMilliseconds) / 1000d;
        var anchor = Anchor!;
        var offset = relativeMilliseconds / 1000d;
        var sum = Seconds + offset;
        var z = sum - Seconds;
        var sumError = (Seconds - (sum - z)) + (offset - z);
        var offsetError = Math.FusedMultiplyAdd(-offset, 1000d, relativeMilliseconds) / 1000d;
        var correction = sumError + anchor.Residual + offsetError;
        // TwoSum is exact here; the remaining roundoffs are small relative to the input
        // corrections (plus subnormal rounding). If that uncertainty crosses a rounding
        // midpoint, resolve from the exact anchor so tiny decisive bits are not lost.
        var uncertainty = Math.ScaleB(Math.Abs(sumError) + Math.Abs(anchor.Residual) + Math.Abs(offsetError), -48) +
            8 * double.Epsilon;
        return sum + (correction - uncertainty) == sum + (correction + uncertainty)
            ? sum + correction
            : (anchor.ExactSeconds + ExactBarTime.FromFraction(relativeMilliseconds, 1000)).ToDouble();
    }
}
internal sealed record SamplerExactAnchor(ExactBarTime ExactSeconds, double Residual);
internal readonly record struct SamplerSegment(int Start, int End);
internal readonly record struct SamplerProgressPoint(double Seconds, double Progress);
internal sealed class SamplerTimeTable(SamplerMoment[] moments, Dictionary<SamplerSegment, SamplerProgressPoint[]>? interpolation)
{
    internal static SamplerTimeTable Empty { get; } = new([], null);
    internal ref readonly SamplerMoment this[int index] => ref moments[index];
    internal SamplerProgressPoint[]? ProgressPoints(int from, int until) =>
        interpolation?.GetValueOrDefault(new(from, until));
}
internal readonly record struct SamplerKey(int Index, Vector3 Value, StoryboardEasing Easing, StoryboardTrackCurve? Curve);
internal readonly record struct SamplerPathKey(int Index, Vector2 Position, Vector2? C1, Vector2 C2, StoryboardEasing Easing);
internal readonly record struct SamplerClipRect(LocalRect Base, SamplerKey[]?[]? Tracks);
internal readonly record struct SamplerFrame(StoryboardImage Image, ExactBarTime EndSeconds, int LegacyEndMilliseconds);
// Takes ownership of both arrays; readers only see read-only spans over the shared tables.
internal sealed class SamplerFrames(bool loop, SamplerFrame[] frames, StoryboardImage[] distinctImages,
    Vector2 size, ExactBarTime phaseSeconds, bool legacyIntegerTiming)
{
    internal bool Loop { get; } = loop;
    internal ReadOnlySpan<SamplerFrame> Frames => frames;
    internal ReadOnlySpan<StoryboardImage> DistinctImages => distinctImages;
    internal Vector2 Size { get; } = size;
    internal ExactBarTime PhaseSeconds { get; } = phaseSeconds;
    internal bool LegacyIntegerTiming { get; } = legacyIntegerTiming;
    internal ExactBarTime DurationSeconds => frames[^1].EndSeconds;
}

internal sealed class SamplerNode(SceneNode authored)
{
    internal string Id { get; } = authored.Id;
    internal NodeKind Kind { get; } = authored.Kind;
    internal bool PlacesFragment { get; } = authored.Fragment is not null;
    internal Vector3[] Base { get; } = authored.Base;
    internal Matrix3x2 BaseTransform { get; init; }
    internal bool HasAnimatedBasis { get; init; }
    internal bool HasAnimatedPosition { get; init; }
    internal Matrix3x2 BasePivotTransform { get; set; }
    internal Vector2 Origin { get; set; }
    internal bool HasAnimatedFlip { get; set; }
    internal StoryboardDrawKind DrawKind { get; } = authored.Kind switch
    {
        NodeKind.Rect => StoryboardDrawKind.Rect,
        NodeKind.Ellipse => StoryboardDrawKind.Ellipse,
        NodeKind.Emitter when authored.ImageId is null => StoryboardDrawKind.SoftParticle,
        _ => StoryboardDrawKind.Sprite
    };
    internal StoryboardSampling Sampling { get; } = authored.Sampling;
    internal StageBinding? Stage { get; set; }
    internal SamplerClipRect? ClipRect { get; set; }
    internal StoryboardGradient? Gradient { get; } = authored.Gradient;
    internal SamplerEmitter? Emitter { get; set; }
    internal Vector2 Size { get; set; } = authored.Size;
    internal int First { get; set; } = -1;
    internal int Last { get; set; } = -1;
    internal SamplerKey[]?[] Tracks { get; } = new SamplerKey[(int)Property.Blend + 1][];
    internal SamplerPathKey[]? Path { get; set; }
    internal StoryboardImage? Image { get; set; }
    internal SamplerFrames? Frames { get; set; }
    internal SamplerNode[] Children { get; set; } = [];
    internal SamplerNode[] TextureChildren { get; set; } = [];
    internal int TextureUseCost { get; set; }
    internal SamplerWindow[]? Windows { get; init; }
}
