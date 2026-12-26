using System.Numerics;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Samples validated storyboard data at an explicit, uncalibrated media second.
/// Reuse a sampler and output list from one thread; no playhead or playback state is retained.</summary>
public sealed class StoryboardSampler
{
    private readonly SamplerRoot[] _roots;
    internal ReadOnlySpan<SamplerRoot> InspectionRoots => _roots;
    internal ReadOnlySpan<SamplerHudWindow[]?> InspectionHud => _hud;
    private readonly SamplerHudWindow[]?[] _hud;
    private readonly IReadOnlyDictionary<string, string> _assetPaths;
    private readonly List<StoryboardClipRect> _clips;
    private readonly StoryboardClipRect[] _clipStack = new StoryboardClipRect[StoryboardLimits.MaxDepth];
    private readonly int[] _clipStarts = new int[StoryboardLimits.MaxDepth + 1];

    /// <summary>Ancestor snapshots (outermost first) referenced by the current sample's draw items.
    /// Clip coordinates are local, and the transform maps them into storyboard space.
    /// Data is valid until the next sample.</summary>
    public IReadOnlyList<StoryboardClipRect> Clips { get; }
    public int MaxDrawItems { get; }
    /// <summary>First pose per placement for offscreen preparation, independent of the playback cursor.</summary>
    public IReadOnlyList<StoryboardStageSample> InitialStages { get; }
    private static IEnumerable<StoryboardStageSample> Visit(SamplerNode node, SamplerTimeTable moments)
    {
        if (node.Stage is { } stage)
        {
            var start = moments[node.First].Seconds;
            yield return new(stage, moments, start, start);
        }
        if (node.Windows is { Length: > 0 } windows) moments = windows[0].Moments;
        foreach (var child in node.Children)
            foreach (var layer in Visit(child, moments)) yield return layer;
    }

    /// <summary>Whether the storyboard declares any HUD override windows.</summary>
    public bool HasHudOverrides => _hud.Length > 0;

    /// <summary>Authored gradient drawables in stable draw order, with repeat instances sharing the same gradient.</summary>
    public IReadOnlyList<StoryboardGradient> Gradients { get; }

    internal StoryboardSampler(SamplerRoot[] roots, IReadOnlyDictionary<string, string> assetPaths,
        IReadOnlyList<StoryboardGradient> gradients, int drawCount, int clipCapacity, SamplerHudWindow[]?[] hud, bool hasStages)
    {
        _roots = roots;
        InitialStages = hasStages
            ? Array.AsReadOnly(roots.SelectMany(root => Visit(root.Node, root.Moments)).ToArray())
            : Array.Empty<StoryboardStageSample>();
        _hud = hud;
        _assetPaths = assetPaths;
        Gradients = gradients;
        MaxDrawItems = drawCount;
        _clips = new(clipCapacity);
        Clips = _clips.AsReadOnly();
    }

    /// <summary>Binds previously validated image dimensions without decoding or budgeting resident pixels.
    /// The preview budget argument is retained for caller compatibility and has no effect.</summary>
    public static StoryboardResult<StoryboardSampler> Compile(StoryboardDocument document,
        IReadOnlyDictionary<string, StoryboardTextureSize> textures, V2BpmTimeline? timeline = null,
        bool useLocalPreviewTextureBudget = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(textures);
        try
        {
            return new StoryboardResult<StoryboardSampler>(
                new StoryboardCompiler(document.UsesBarClock ? timeline : null).Compile(document, textures));
        }
        catch (StoryboardError error)
        {
            return new(error.Diagnostic(document.SourceName));
        }
    }

    /// <summary>Last authored drawable or HUD boundary in media seconds, independent of asset readiness.
    /// Parent windows clip their children. Particle ancestry has a deterministic lifetime bound.
    /// An unbounded drawable uses the recording duration; declarations and empty unfiltered groups add no time.</summary>
    internal double PlaybackEndSeconds(double recordingSeconds)
    {
        var end = 0d;
        foreach (var root in _roots) Visit(root.Node, root.Moments, 0, double.PositiveInfinity);
        foreach (var windows in _hud)
            if (windows is not null) end = Math.Max(end, windows[^1].Window.Until);
        return end;

        void Visit(SamplerNode node, SamplerTimeTable moments, double from, double until)
        {
            if (node.Windows is { } repeats)
            {
                foreach (var window in repeats)
                {
                    var start = Math.Max(from, window.From);
                    var stop = Math.Min(until, window.Until);
                    if (start >= stop) continue;
                    foreach (var child in node.Children) Visit(child, window.Moments, start, stop);
                }
                return;
            }
            if (node.Emitter is { } emitter)
            {
                end = Math.Max(end, emitter.PlaybackEndSeconds);
                return;
            }
            if (node.First >= 0)
            {
                from = Math.Max(from, moments[node.First].Seconds);
                until = Math.Min(until, moments[node.Last].Seconds);
            }
            if (from >= until) return;
            if (node.Kind == NodeKind.Group)
            {
                // A pass can generate pixels from transparent input after all of its children end.
                if (node.Stage != null) end = Math.Max(end, until);
                foreach (var child in node.Children) Visit(child, moments, from, until);
            }
            else
            {
                var stop = double.IsPositiveInfinity(until) ? recordingSeconds : until;
                if (stop > from) end = Math.Max(end, stop);
            }
        }
    }

    /// <summary>Returns conservative usage by declared texture path. Aliases and atlas regions of the same
    /// path are merged; a host that allocates cropped copies should use <see cref="BuildImageUsage"/>.</summary>
    public IReadOnlyList<StoryboardTextureUsage> BuildTextureUsage(double mediaDurationSeconds) =>
        StoryboardUsageBuilder.GroupByPath(BuildImageUsage(mediaDurationSeconds), _assetPaths);

    /// <summary>Returns usage by logical image (asset ID and optional crop) within [0, media duration).
    /// Does not evaluate opacity, visibility, transforms, or spatial clips. Non-positive or non-finite durations
    /// return an empty table. Very dense sequences conservatively include all their images for the affected window.</summary>
    public IReadOnlyList<StoryboardImageUsage> BuildImageUsage(double mediaDurationSeconds) =>
        StoryboardUsageBuilder.Build(_roots, mediaDurationSeconds);

    /// <summary>Clears and fills the caller-owned list in draw order. Invalid/negative seconds produce an empty list.
    /// Valid recording length and backdrop/visibility policy are controlled by the host.</summary>
    public void Sample(double mediaSeconds, List<StoryboardDrawItem> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Clear();
        _clips.Clear();
        if (!double.IsFinite(mediaSeconds) || mediaSeconds < 0) return;
        foreach (var root in _roots)
            SampleNode(root.Node, root.Moments, mediaSeconds, Matrix3x2.Identity, 0, destination, null);
    }

    /// <summary>Samples the visual override for one target at an uncalibrated media second.
    /// Outside its half-open active windows (and for invalid input) returns stock opacity and tint.</summary>
    public StoryboardHudStyle SampleHud(StoryboardHudTarget target, double mediaSeconds)
    {
        if ((uint)target >= (uint)_hud.Length || _hud[(int)target] is not { } windows ||
            !double.IsFinite(mediaSeconds) || mediaSeconds < 0)
            return StoryboardHudStyle.Stock;

        var lo = 0;
        var hi = windows.Length;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (mediaSeconds >= windows[mid].Window.From) lo = mid + 1;
            else hi = mid;
        }
        if (lo == 0 || mediaSeconds >= windows[lo - 1].Window.Until) return StoryboardHudStyle.Stock;
        ref readonly var cue = ref windows[lo - 1];
        var moments = cue.Window.Moments;
        var opacity = cue.Opacity is { } alphaKeys
            ? TrackAt(alphaKeys, new(cue.Base.Opacity, 0, 0), moments, mediaSeconds, unit: true).X
            : cue.Base.Opacity;
        var tint = cue.Base.Tint;
        if (cue.Tint is { } rgbKeys && mediaSeconds >= moments[rgbKeys[0].Index].Seconds)
            tint = TrackAt(rgbKeys, default, moments, mediaSeconds, unit: true);
        return new(opacity, tint);
    }

    private void SampleNode(SamplerNode node, SamplerTimeTable moments, double seconds, Matrix3x2 parent,
        int clipCount, List<StoryboardDrawItem> destination, StoryboardInstance? instance)
    {
        if (node.Windows is { } windows)
        {
            var lo = 0;
            var hi = windows.Length;
            while (lo < hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (seconds >= windows[mid].From) lo = mid + 1;
                else hi = mid;
            }
            if (lo == 0 || seconds >= windows[lo - 1].Until) return;
            var repeatIndex = lo - 1;
            if (node.PlacesFragment) instance = new(node.Id, repeatIndex);
            SampleChildren(node, windows[repeatIndex].Moments, seconds, parent, clipCount, destination, instance);
            return;
        }
        if (node.First >= 0 && (seconds < moments[node.First].Seconds || seconds >= moments[node.Last].Seconds))
            return;
        if (node.Emitter is { } emitter)
        {
            emitter.Sample(node, seconds, destination);
            return;
        }
        if (PropertyAt(node, Property.Visible, moments, seconds).X == 0) return;

        var transform = node.BaseTransform;
        if (node.HasAnimatedPosition) transform.Translation = PositionAt(node, moments, seconds);
        if (node.HasAnimatedBasis)
            transform = CreateTransform(transform.Translation, PropertyAt(node, Property.ScaleX, moments, seconds).X,
                PropertyAt(node, Property.ScaleY, moments, seconds).X, PropertyAt(node, Property.Rotation, moments, seconds).X);
        var world = transform * parent;
        if (node.Kind == NodeKind.Group)
        {
            if (node.ClipRect is { } clip)
            {
                var rect = ClipAt(clip, moments, seconds);
                if (rect.Width == 0 || rect.Height == 0) return;
                _clipStack[clipCount++] = new(rect.X, rect.Y, rect.Width, rect.Height, world);
                _clipStarts[clipCount] = -1;
            }
            var first = destination.Count;
            if (node.Stage != null) destination.Add(default);
            SampleChildren(node, moments, seconds, world, clipCount, destination, instance);
            if (node.Stage is { } filter)
                destination[first] = new(node.Id, StoryboardDrawKind.Rect, node.Size.X, node.Size.Y,
                    Matrix3x2.Identity, null, null, 1, Vector3.One, StoryboardBlend.Normal,
                    StoryboardSampling.Linear, ClipSlice(clipCount), clipCount)
                {
                    Instance = instance, FilterChildCount = destination.Count - first - 1,
                    StageSample = new(filter, moments, seconds, moments[node.First].Seconds)
                };
            return;
        }
        var local = node.HasAnimatedFlip ? CreatePivotTransform(node.Origin,
            PropertyAt(node, Property.FlipX, moments, seconds).X, PropertyAt(node, Property.FlipY, moments, seconds).X)
            : node.BasePivotTransform;
        var image = node.Frames is { } frames ? StoryboardSequenceTiming.ImageAt(frames, moments[node.First], seconds) : node.Image;
        destination.Add(new(node.Id, node.DrawKind, node.Size.X, node.Size.Y, local * world, image, node.Gradient,
            PropertyAt(node, Property.Opacity, moments, seconds).X, PropertyAt(node, Property.Tint, moments, seconds),
            (StoryboardBlend)(int)PropertyAt(node, Property.Blend, moments, seconds).X,
            node.Sampling, ClipSlice(clipCount), clipCount)
        {
            Instance = instance,
            StageSample = node.Stage is { } stage ? new(stage, moments, seconds, moments[node.First].Seconds) : null
        });
    }

    // Compile-time constants and sampled properties must use the same arithmetic; in
    // particular keep pivot/flip separate from the parent composition to preserve rounding.
    internal static Matrix3x2 CreateTransform(Vector2 position, float scaleX, float scaleY, float degrees)
    {
        var (sine, cosine) = degrees == 0 ? (0d, 1d) : Math.SinCos(Math.IEEERemainder(degrees, 360) * (Math.PI / 180));
        return new((float)(scaleX * cosine), (float)(scaleX * sine),
            (float)(-scaleY * sine), (float)(scaleY * cosine), position.X, position.Y);
    }

    internal static Matrix3x2 CreatePivotTransform(Vector2 origin, float flipXValue, float flipYValue)
    {
        var flipX = flipXValue == 0 ? 1f : -1f;
        var flipY = flipYValue == 0 ? 1f : -1f;
        return new(flipX, 0, 0, flipY, origin.X * flipX, origin.Y * flipY);
    }

    private int ClipSlice(int count)
    {
        if (count == 0) return 0;
        if (_clipStarts[count] >= 0) return _clipStarts[count];
        var start = _clips.Count;
        for (var i = 0; i < count; i++) _clips.Add(_clipStack[i]);
        return _clipStarts[count] = start;
    }

    private void SampleChildren(SamplerNode node, SamplerTimeTable moments, double seconds, Matrix3x2 parent,
        int clipCount, List<StoryboardDrawItem> destination, StoryboardInstance? instance)
    {
        foreach (var child in node.Children)
            SampleNode(child, moments, seconds, parent, clipCount, destination, instance);
    }

    private static LocalRect ClipAt(SamplerClipRect clip, SamplerTimeTable moments, double seconds)
    {
        var rect = clip.Base;
        if (clip.Tracks is not { } tracks) return rect;
        return new(Axis(ClipProperty.X, rect.X), Axis(ClipProperty.Y, rect.Y),
            Axis(ClipProperty.Width, rect.Width), Axis(ClipProperty.Height, rect.Height));

        float Axis(ClipProperty property, float value) => tracks[(int)property] is { } keys
            ? TrackAt(keys, new(value, 0, 0), moments, seconds, clip: true).X : value;
    }

    private static Vector3 PropertyAt(SamplerNode node, Property property, SamplerTimeTable moments, double seconds) =>
        node.Tracks[(int)property] is { } keys
            ? TrackAt(keys, node.Base[(int)property], moments, seconds, property is Property.Opacity or Property.Tint)
            : node.Base[(int)property];

    internal static Vector3 TrackAt(SamplerKey[] keys, Vector3 baseValue, SamplerTimeTable moments, double seconds,
        bool unit = false, bool clip = false)
    {
        var lo = 0;
        var hi = keys.Length;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (seconds >= moments[keys[mid].Index].Seconds) lo = mid + 1;
            else hi = mid;
        }
        if (lo == 0) return baseValue;
        ref readonly var key = ref keys[lo - 1];
        if (lo == keys.Length || key.Easing.Kind == Ease.Step) return key.Value;
        ref readonly var start = ref moments[key.Index];
        if (seconds == start.Seconds) return key.Value;
        ref readonly var end = ref keys[lo];
        var localProgress = SegmentProgress(moments, key.Index, end.Index, seconds);
        if (key.Curve is { } curve) return curve.Sample(key.Easing, localProgress, unit, clip);
        var progress = key.Easing.Evaluate(localProgress);
        return clip ? new(StoryboardEasing.InterpolateClip(key.Value.X, end.Value.X, progress), 0, 0)
            : StoryboardEasing.Interpolate(key.Value, end.Value, progress, unit);
    }

    private static Vector2 PositionAt(SamplerNode node, SamplerTimeTable moments, double seconds)
    {
        if (node.Path is not { } keys)
            return new(PropertyAt(node, Property.X, moments, seconds).X, PropertyAt(node, Property.Y, moments, seconds).X);
        var lo = 0;
        var hi = keys.Length;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (seconds >= moments[keys[mid].Index].Seconds) lo = mid + 1;
            else hi = mid;
        }
        if (lo == 0) return new(node.Base[(int)Property.X].X, node.Base[(int)Property.Y].X);
        ref readonly var key = ref keys[lo - 1];
        if (lo == keys.Length || key.Easing.Kind == Ease.Step || seconds == moments[key.Index].Seconds) return key.Position;
        ref readonly var next = ref keys[lo];
        var progress = key.Easing.Evaluate(SegmentProgress(moments, key.Index, next.Index, seconds));
        return StoryboardEasing.Position(key.Position, key.C1, key.C2, next.Position, progress);
    }

    private static double SegmentProgress(SamplerTimeTable moments, int start, int end, double seconds)
    {
        var from = new SamplerProgressPoint(moments[start].Seconds, 0);
        var until = new SamplerProgressPoint(moments[end].Seconds, 1);
        // Relative progress is linear in seconds within a single BPM segment. At tempo changes
        // use the exact Bar fraction computed at load time, before rounding to absolute positions.
        if (moments.ProgressPoints(start, end) is { } points)
        {
            var lo = 0;
            var hi = points.Length;
            while (lo < hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (seconds >= points[mid].Seconds) lo = mid + 1;
                else hi = mid;
            }
            if (lo > 0) from = points[lo - 1];
            if (lo < points.Length) until = points[lo];
        }
        var span = until.Seconds - from.Seconds;
        var local = double.IsFinite(span) ? (seconds - from.Seconds) / span
            : (seconds / 2 - from.Seconds / 2) / (until.Seconds / 2 - from.Seconds / 2);
        return Math.Clamp(from.Progress + (until.Progress - from.Progress) * local, 0, 1);
    }

}
