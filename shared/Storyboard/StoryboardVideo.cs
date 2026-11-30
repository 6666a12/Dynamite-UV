using System.Numerics;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Budgets for the separate local video track. None are PNG budgets.</summary>
public static class StoryboardVideoLimits
{
    public const int MaxAssetCount = 64;
    public const int MaxClipCount = 512;
    public const int MaxFileBytes = 512 * 1024 * 1024;
    public const int MaxWidth = 2560;
    public const int MaxHeight = 1440;
    public const int MaxFramesPerSecond = 60;
    public const int MaxFrameCount = 250_000;
}

public enum StoryboardVideoCodec { H264, H265, Av1 }

/// <summary>An MP4 path relative to the file containing its declaration.</summary>
public sealed record StoryboardVideoAsset(string Id, string Path);

/// <summary>A silent, half-open media-time interval played at its source rate, with no looping.</summary>
public sealed record StoryboardVideoClip(string Id, string AssetId, int AtMilliseconds, int UntilMilliseconds,
    int SourceInMilliseconds)
{
    public double StartSeconds => AtMilliseconds / 1000d;
    public double EndSeconds => UntilMilliseconds / 1000d;

    /// <summary>Approximate source seconds for display. Use the prepared clip's frame selector for playback.</summary>
    public double SourceSecondsAt(double mediaSeconds) => Math.Max(0, mediaSeconds - StartSeconds) + SourceInMilliseconds / 1000d;
}

/// <summary>Container metadata for a zero-based, constant-rate presentation timeline. The probe does not decode samples.</summary>
public sealed class StoryboardVideoMetadata
{
    internal StoryboardVideoMetadata(StoryboardVideoCodec codec, int width, int height, int frameRateNumerator,
        int frameRateDenominator, int frameCount, int[]? keys)
    {
        Codec = codec;
        Width = width;
        Height = height;
        FrameRateNumerator = frameRateNumerator;
        FrameRateDenominator = frameRateDenominator;
        FrameCount = frameCount;
        KeyframeIndices = keys is null ? new AllFrames(frameCount) : Array.AsReadOnly(keys);
    }

    public StoryboardVideoCodec Codec { get; }
    public int Width { get; }
    public int Height { get; }
    public int FrameRateNumerator { get; }
    public int FrameRateDenominator { get; }
    public int FrameCount { get; }
    public double FramesPerSecond => (double)FrameRateNumerator / FrameRateDenominator;
    public double DurationSeconds => (double)FrameCount * FrameRateDenominator / FrameRateNumerator;
    /// <summary>Sorted, zero-based presentation indices declared as sync samples by the MP4.</summary>
    public IReadOnlyList<int> KeyframeIndices { get; }

    /// <summary>Latest due frame on the CFR grid, or −1 outside the source's half-open range.</summary>
    public int FrameIndexAt(double sourceSeconds) => FrameIndexAt(sourceSeconds, 0);

    internal int FrameIndexAt(double seconds, long sourceZeroMilliseconds)
    {
        var denominator = 1000L * FrameRateNumerator;
        var zero = (Int128)sourceZeroMilliseconds * FrameRateNumerator;
        var step = 1000L * FrameRateDenominator;
        double Time(int index) => RoundBoundarySeconds(zero + index * step, denominator);

        if (!double.IsFinite(seconds) || seconds < Time(0) || seconds >= Time(FrameCount)) return -1;
        var lo = 0;
        var hi = FrameCount;
        while (hi - lo > 1)
        {
            var mid = lo + (hi - lo) / 2;
            if (seconds < Time(mid)) hi = mid;
            else lo = mid;
        }
        return lo;
    }

    internal int FrameIndexAtExact(Int128 sourceMillisecondsNumerator, long mediaTimeDenominator)
    {
        if (sourceMillisecondsNumerator < 0) return -1;
        var index = sourceMillisecondsNumerator * FrameRateNumerator /
            ((Int128)mediaTimeDenominator * 1000 * FrameRateDenominator);
        return index < FrameCount ? (int)index : -1;
    }

    // Round the rational boundary once, in the caller's clock. Subtracting a rounded cue
    // start from a rounded playback second can shift a boundary in either direction.
    private static double RoundBoundarySeconds(Int128 numerator, long denominator)
    {
        const long maxExactInteger = 1L << 53;
        if (numerator >= -maxExactInteger && numerator <= maxExactInteger)
            return (double)(long)numerator / denominator;

        // The frame and cue limits bound the numerator to 64 magnitude bits, the denominator
        // to 41 bits, and boundary seconds below 2^49 in magnitude. Scale to 53 bits before
        // rounding (nearest, ties to even).
        var magnitude = (ulong)Int128.Abs(numerator);
        var divisor = (ulong)denominator;
        var exponent = BitOperations.Log2(magnitude) - BitOperations.Log2(divisor);
        if ((UInt128)magnitude < (UInt128)divisor << exponent) exponent--;
        var shift = 52 - exponent;
        var (significand, remainder) = UInt128.DivRem((UInt128)magnitude << shift, divisor);
        if (2 * remainder > divisor || (2 * remainder == divisor && (significand & 1) != 0)) significand++;
        var seconds = Math.ScaleB((double)(ulong)significand, -shift);
        return numerator < 0 ? -seconds : seconds;
    }

    internal bool ContainsEndMilliseconds(long milliseconds) =>
        milliseconds * FrameRateNumerator <= (long)FrameCount * FrameRateDenominator * 1000;

    private sealed class AllFrames(int count) : IReadOnlyList<int>
    {
        public int Count => count;
        public int this[int index] => index >= 0 && index < count ? index : throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<int> GetEnumerator() => Enumerable.Range(0, count).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

public sealed record StoryboardPreparedVideoAsset(StoryboardVideoAsset Asset, string AbsolutePath,
    StoryboardVideoMetadata Metadata);

public sealed record StoryboardPreparedVideoClip(StoryboardVideoClip Clip, StoryboardPreparedVideoAsset Asset)
{
    private long SourceZeroMilliseconds => (long)Clip.AtMilliseconds - Clip.SourceInMilliseconds;

    /// <summary>Latest due presentation index on the media clock, or −1 outside the half-open cue.
    /// Each exact frame boundary is rounded once to the nearest media-clock double.</summary>
    public int FrameIndexAt(double mediaSeconds) => mediaSeconds >= Clip.StartSeconds && mediaSeconds < Clip.EndSeconds
        ? Asset.Metadata.FrameIndexAt(mediaSeconds, SourceZeroMilliseconds) : -1;

    /// <summary>Latest due presentation index at an exact rational media second, or −1 outside the half-open cue.</summary>
    /// <param name="mediaTimeNumerator">Signed numerator of media seconds.</param>
    /// <param name="mediaTimeDenominator">Positive denominator of media seconds.</param>
    public int FrameIndexAt(long mediaTimeNumerator, long mediaTimeDenominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mediaTimeDenominator);
        var milliseconds = (Int128)mediaTimeNumerator * 1000;
        if (milliseconds < (Int128)Clip.AtMilliseconds * mediaTimeDenominator ||
            milliseconds >= (Int128)Clip.UntilMilliseconds * mediaTimeDenominator) return -1;
        return Asset.Metadata.FrameIndexAtExact(milliseconds - (Int128)SourceZeroMilliseconds * mediaTimeDenominator,
            mediaTimeDenominator);
    }
}

internal readonly record struct VideoAssetDeclaration(StoryboardVideoAsset Asset, SourcePoint Point);
internal readonly record struct VideoClipDeclaration(StoryboardVideoClip Clip, SourcePoint Point);

/// <summary>Resolves local video assets and validates source and chart bounds without invoking a decoder.</summary>
internal static class StoryboardVideoPreflight
{
    internal static (IReadOnlyList<StoryboardPreparedVideoClip> Clips, IReadOnlyList<StoryboardDiagnostic> Diagnostics)
        PreparePlayback(StoryboardDocument document, string scriptDirectory, double audioDuration, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (document.VideoClips.Count == 0)
            return (Array.Empty<StoryboardPreparedVideoClip>(), Array.Empty<StoryboardDiagnostic>());

        var diagnostics = new List<StoryboardDiagnostic>();
        var clips = Prepare(document, scriptDirectory, diagnostics.Add, cancellationToken);
        return (CheckChartBounds(document, clips, audioDuration, diagnostics.Add, cancellationToken), diagnostics.AsReadOnly());
    }

    internal static IReadOnlyList<StoryboardPreparedVideoClip> Prepare(StoryboardDocument document, string scriptDirectory,
        Action<StoryboardDiagnostic>? reportPlaybackError = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (document.VideoAssetDeclarations.Length == 0) return Array.Empty<StoryboardPreparedVideoClip>();
        var paths = new Dictionary<string, StoryboardVideoMetadata>(StringComparer.Ordinal);
        var assets = new Dictionary<string, StoryboardPreparedVideoAsset>(StringComparer.Ordinal);
        var needed = reportPlaybackError is null ? null : document.VideoClips.Select(c => c.AssetId).ToHashSet(StringComparer.Ordinal);
        foreach (var (asset, point) in document.VideoAssetDeclarations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (needed is not null && !needed.Contains(asset.Id)) continue;
            try
            {
                // Deferred playback need not run in the source-read turn. Preserve the same
                // link-free directory requirement when it later resolves the media path.
                StoryboardLocalFiles.CheckDirectoryChain(scriptDirectory);
                var path = StoryboardLocalFiles.SafePath(scriptDirectory, asset.Path, ".mp4");
                if (!paths.TryGetValue(path, out var metadata))
                {
                    using var stream = StoryboardLocalFiles.Open(path, StoryboardVideoLimits.MaxFileBytes, out _);
                    metadata = StoryboardMp4Probe.Probe(stream, cancellationToken);
                    paths.Add(path, metadata);
                }
                assets.Add(asset.Id, new(asset, path, metadata));
            }
            catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var diagnostic = new StoryboardDiagnostic("UVSB105", document.SourceName, point.Line, point.Column,
                    asset.Id, $"Video asset '{asset.Path}': {error.Message}");
                if (reportPlaybackError is null) throw new StoryboardAttachmentException(diagnostic);
                reportPlaybackError(diagnostic);
            }
        }

        var prepared = new List<StoryboardPreparedVideoClip>(document.VideoClipDeclarations.Length);
        foreach (var (clip, point) in document.VideoClipDeclarations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!assets.TryGetValue(clip.AssetId, out var asset)) continue;
            try { CheckSourceBounds(document, clip, point, asset.Asset.Path, asset.Metadata); }
            catch (StoryboardAttachmentException error) when (reportPlaybackError is not null)
            {
                reportPlaybackError(error.Diagnostic);
                continue;
            }
            prepared.Add(new(clip, asset));
        }
        return prepared.AsReadOnly();
    }

    internal static IReadOnlyList<StoryboardPreparedVideoClip> CheckChartBounds(StoryboardDocument document,
        IReadOnlyList<StoryboardPreparedVideoClip> prepared, double audioDuration, Action<StoryboardDiagnostic>? reportPlaybackError,
        CancellationToken cancellationToken = default)
    {
        HashSet<string>? rejected = null;
        foreach (var (clip, point) in document.VideoClipDeclarations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!double.IsFinite(audioDuration) || clip.UntilMilliseconds / 1000d > audioDuration)
            {
                var error = BoundsError(document, clip, point, "Video interval extends past the chart audio duration.");
                if (reportPlaybackError is null) throw error;
                reportPlaybackError(error.Diagnostic);
                (rejected ??= new(StringComparer.Ordinal)).Add(clip.Id);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return rejected is null ? prepared : Array.AsReadOnly(prepared.Where(c => !rejected.Contains(c.Clip.Id)).ToArray());
    }

    internal static void CheckSourceBounds(StoryboardDocument document, StoryboardVideoClip clip, SourcePoint point,
        string path, StoryboardVideoMetadata metadata)
    {
        if (!metadata.ContainsEndMilliseconds((long)clip.SourceInMilliseconds + clip.UntilMilliseconds - clip.AtMilliseconds))
            throw BoundsError(document, clip, point, $"Video interval extends past source '{path}'.");
    }

    private static StoryboardAttachmentException BoundsError(StoryboardDocument document, StoryboardVideoClip clip,
        SourcePoint point, string message) => new(new("UVSB106", document.SourceName, point.Line, point.Column, clip.Id, message));
}
