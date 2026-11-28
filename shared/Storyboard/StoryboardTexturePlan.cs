namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Peak active texture estimates only; not prefetch/retirement overhead or measured VRAM.</summary>
public sealed record StoryboardWorkingSet(int PeakSlots, double PeakSlotsAtSeconds, long PeakBytes, double PeakBytesAtSeconds);

internal sealed record StoryboardPngSource(string Path, int Length, StoryboardTextureSize Size);
internal readonly record struct StoryboardTextureKey(StoryboardPngSource Source, StoryboardCrop? Crop)
{
    internal int Width => Crop?.Width ?? Source.Size.Width;
    internal int Height => Crop?.Height ?? Source.Size.Height;
    // Match the runtime reservation: aligned RGBA8 rows, per-crop physical textures, no mipmaps.
    internal long TextureBytes => ((Width * 4L + 255) & ~255L) * Height;
    internal long ScratchBytes => 2L * Source.Length + 8L * Source.Size.Width * Source.Size.Height +
        (Crop is null ? 0 : 4L * Width * Height);
}

internal sealed record StoryboardTextureRequest(StoryboardTextureKey Key, StoryboardTextureInterval[] Intervals);

internal sealed record StoryboardTexturePlan(StoryboardTextureRequest[] Requests, IReadOnlyDictionary<StoryboardImage, int> Lookup)
{
    internal const int MaxSlots = 128;
    internal const long MiB = 1024 * 1024;
    internal const long RealtimeUploadBytes = 16 * MiB;
    internal const int LowTierMiB = 128, StandardTierMiB = 256;

    internal static StoryboardTexturePlan Build(StoryboardSampler sampler, IReadOnlyDictionary<string, StoryboardPngSource> sources,
        double audioDuration)
    {
        var lookup = new Dictionary<StoryboardImage, int>();
        var canonical = new Dictionary<StoryboardTextureKey, int>();
        var keys = new List<StoryboardTextureKey>();
        var intervals = new List<List<StoryboardTextureInterval>>();
        foreach (var usage in sampler.BuildImageUsage(audioDuration))
        {
            var key = new StoryboardTextureKey(sources[usage.Image.AssetId], usage.Image.Crop);
            if (!canonical.TryGetValue(key, out var slot))
            {
                slot = keys.Count;
                canonical.Add(key, slot);
                keys.Add(key);
                intervals.Add(new());
            }
            lookup.Add(usage.Image, slot);
            intervals[slot].AddRange(usage.Intervals);
        }
        var requests = new StoryboardTextureRequest[keys.Count];
        for (var i = 0; i < requests.Length; i++) requests[i] = new(keys[i], Merge(intervals[i]));
        return new(requests, lookup);
    }

    internal static long GradientBytes(int rows) => (long)StoryboardLimits.GradientRampWidth * rows * 4;

    internal StoryboardWorkingSet Measure(int gradientRows = 0)
    {
        var edges = new List<(double Time, int Count, long Bytes)>();
        foreach (var request in Requests)
            foreach (var interval in request.Intervals)
            {
                edges.Add((interval.From, 1, request.Key.TextureBytes));
                edges.Add((interval.Until, -1, -request.Key.TextureBytes));
            }
        // On equal timestamps retire the ending half-open interval before adding the new one.
        edges.Sort(static (a, b) => { var time = a.Time.CompareTo(b.Time); return time != 0 ? time : a.Count.CompareTo(b.Count); });
        long bytes = GradientBytes(gradientRows), peakBytes = bytes;
        int count = gradientRows == 0 ? 0 : 1, peakCount = count;
        double bytesTime = 0, slotsTime = 0;
        foreach (var edge in edges)
        {
            count += edge.Count;
            bytes += edge.Bytes;
            if (count > peakCount) { peakCount = count; slotsTime = edge.Time; }
            if (bytes > peakBytes) { peakBytes = bytes; bytesTime = edge.Time; }
        }
        return new(peakCount, slotsTime, peakBytes, bytesTime);
    }

    private static StoryboardTextureInterval[] Merge(List<StoryboardTextureInterval> intervals)
    {
        intervals.Sort(static (a, b) => a.From.CompareTo(b.From));
        var count = 0;
        for (var i = 0; i < intervals.Count; i++)
        {
            var range = intervals[i];
            if (count == 0 || range.From > intervals[count - 1].Until) intervals[count++] = range;
            else if (range.Until > intervals[count - 1].Until)
                intervals[count - 1] = intervals[count - 1] with { Until = range.Until };
        }
        return intervals.GetRange(0, count).ToArray();
    }
}
