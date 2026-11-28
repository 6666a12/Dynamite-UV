using System.Diagnostics;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Game;

/// <summary>Owns the video surface and its budget; asks a background worker for song-clock frames.</summary>
internal sealed class StoryboardVideoPlayback : IDisposable
{
    private const int QueueSize = 3, UploadLimit = 4;
    private const double PrewarmSeconds = .35, JumpSeconds = .35;
    private CancellationTokenSource? _preflightCancellation;
    private Task<(IReadOnlyList<StoryboardPreparedVideoClip> Clips, IReadOnlyList<StoryboardDiagnostic> Diagnostics)>? _preflight;
    private IReadOnlyList<StoryboardPreparedVideoClip> _clips = [];
    private readonly long _budget;
    private readonly string _identity;
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private StoryboardPreparedVideoClip? _clip;
    private StoryboardVideoDecoder? _decoder;
    private StoryboardVideoFrame? _pendingFrame;
    private StoryboardResidencyLedger.VideoStaging? _staging;
    private ImageTexture? _texture;
    private long _textureBytes, _decoderBytes, _generation;
    private int _uploaded = -1, _shown = -1, _uploadsInFlight;
    private double _lastMedia = double.NaN;
    private readonly StoryboardVideoCatchUp _catchUp = new();
    private long _pressuredAt;
    private bool _paused, _disposed;

    private StoryboardVideoPlayback(int tierMiB, string identity)
    {
        (_budget, _identity) = (tierMiB * StoryboardTexturePlan.MiB, identity);
        View = new TextureRect
        {
            Name = "StoryboardVideo", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Size = new(GameplayStageGeometry.DesignWidth, GameplayStageGeometry.DesignHeight),
        };
    }

    internal TextureRect View { get; }
    internal long FrameUpdates { get; private set; }
    internal int ShownFrame => _shown;
    internal bool IsPresenting => _shown >= 0;
    internal (long Bytes, int Slots) Reservation => _staging is { } staging
        ? (_decoderBytes + _textureBytes + staging.Charge, 1) : default;
    internal bool Covers(double from, double until) => _clips.Any(item =>
        item.Clip.StartSeconds <= from && item.Clip.EndSeconds >= until);

    internal static StoryboardVideoPlayback? Create(LoadedStoryboard loaded, int tierMiB, string identity)
    {
        if (loaded.Document.VideoClips.Count == 0) return null;
        if (StoryboardVideoDecoder.TryGetConfigurationError(out var configurationError))
        {
            GD.PushWarning($"Storyboard video for {identity} disabled: {configurationError}");
            return null;
        }
        return new(tierMiB, identity);
    }

    internal void BeginPreflight(LoadedStoryboard loaded, double audioLength)
    {
        var cancellation = _preflightCancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        _preflight = Task.Run(() => loaded.PreparePlaybackVideos(audioLength, token), token);
    }

    private bool CollectPreflight()
    {
        if (_preflight is not { } task) return true;
        if (!task.IsCompleted) return false;
        _preflight = null;
        try
        {
            var (clips, diagnostics) = task.GetAwaiter().GetResult();
            _clips = clips;
            foreach (var diagnostic in diagnostics)
                GD.PushWarning($"Storyboard video skipped for {_identity}: {diagnostic}");
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { GD.PushWarning($"Storyboard video unavailable for {_identity}: {error.Message}"); }
        return true;
    }

    internal void SetPaused(bool paused)
    {
        _paused = paused;
        _catchUp.ResetLag();
    }

    internal void TransportJump()
    {
        ClearPendingFrame();
        _decoder?.Cancel();
        _lastMedia = double.NaN;
        _catchUp.ResetLag();
        _uploaded = -1;
        Hide();
    }

    internal void MemoryPressure()
    {
        _pressuredAt = Stopwatch.GetTimestamp();
        StopActive();
    }
    internal void LeavePlaybackRange() => StopActive();

    internal void Tick(double seconds, bool imagesReady, StoryboardTextureStore textures)
    {
        if (_disposed || _pressuredAt != 0 && Stopwatch.GetElapsedTime(_pressuredAt).TotalSeconds < 1) return;
        if (_paused || !CollectPreflight()) return; // Never block, or replace the exact paused frame.
        if (textures.VideoShouldYield) { StopActive(); return; }
        var (selected, active) = Select(seconds);
        if (!ReferenceEquals(_clip, selected))
        {
            // A new slice of the same file keeps the lease and surface; hide and start a
            // fresh generation so neither the old frame nor a pending update can leak.
            if (_clip is { } current && selected is not null && ReferenceEquals(current.Asset, selected.Asset))
            {
                _clip = selected;
                TransportJump();
            }
            else StopActive();
        }
        if (selected is null || _failed.Contains(selected.Asset.AbsolutePath)) return;
        if (!imagesReady) { Hide(); return; }
        if (_decoder is null && !Open(selected, textures)) return;
        var decoder = _decoder!;
        var metadata = selected.Asset.Metadata;
        if (decoder.Error is { } error) { Fail(selected, error); return; }
        if (decoder.Completion.IsCompleted) { Fail(selected, "decoder worker terminated unexpectedly"); return; }
        var media = Math.Max(seconds, selected.Clip.StartSeconds);
        var due = selected.FrameIndexAt(media);
        if (due < 0) { Hide(); return; }
        var now = Stopwatch.GetTimestamp();
        if (double.IsNaN(_lastMedia) || media < _lastMedia || media - _lastMedia > JumpSeconds)
            StartRequest(decoder, due, now, recovery: false);
        _lastMedia = media;
        if (_pendingFrame is { } pending && due - pending.Index > 1) ClearPendingFrame();
        if (_pendingFrame is null && decoder.TryTakeFrame(due, out var frame))
        {
            if (frame.Generation == _generation) _catchUp.Observe(frame.Index);
            if (frame.Generation == _generation && due - frame.Index is >= 0 and <= 1 && frame.Index != _uploaded)
                _pendingFrame = frame;
            else frame.Dispose();
        }
        if (active && _catchUp.RecoveryLead(media, due, metadata.FramesPerSecond, now) is > 0 and var lead &&
            media + lead < selected.Clip.EndSeconds && selected.FrameIndexAt(media + lead) is var restart && restart > due)
            StartRequest(decoder, restart, now, recovery: true);
        if (_pendingFrame is { } candidate)
        {
            if (Upload(candidate, metadata.Width, metadata.Height)) ClearPendingFrame();
            else if (_failed.Contains(selected.Asset.AbsolutePath)) return;
            // A fence/budget miss keeps at most one checked-out frame until it is stale.
        }
        if (active && _uploaded >= 0 && due - _uploaded is >= 0 and <= 1)
        {
            View.Show();
            _shown = _uploaded;
        }
        else Hide();
    }

    private void StartRequest(StoryboardVideoDecoder decoder, int index, long now, bool recovery)
    {
        ClearPendingFrame();
        _generation = decoder.Seek(index);
        _catchUp.Start(index, now, recovery);
        _uploaded = -1;
        Hide();
    }

    private (StoryboardPreparedVideoClip? Clip, bool Active) Select(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) return (null, false);
        var lo = 0;
        var hi = _clips.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (_clips[mid].Clip.EndSeconds <= seconds) lo = mid + 1;
            else hi = mid;
        }
        if (lo == _clips.Count) return (null, false);
        var clip = _clips[lo];
        var start = clip.Clip.StartSeconds;
        return seconds >= start ? (clip, true) :
            seconds + PrewarmSeconds >= start ? (clip, false) : (null, false);
    }

    private bool Open(StoryboardPreparedVideoClip selected, StoryboardTextureStore textures)
    {
        var metadata = selected.Asset.Metadata;
        var rgbaBytes = metadata.Width * 4L * metadata.Height;
        var textureBytes = ((metadata.Width * 4L + 255) & ~255L) * metadata.Height;
        // Bounded queue + worker/caller payloads + allowance for software decoder reference buffers.
        // The latter is a logical reservation, not a claim to measure an external process's RSS.
        var decoderBytes = (QueueSize + 3L) * rgbaBytes + 8L * metadata.Width * metadata.Height;
        var staging = 2 * textureBytes;
        _staging = StoryboardResidencyLedger.ReserveVideo(_budget, textureBytes, decoderBytes, staging);
        if (_staging is null)
        {
            textures.RetireIdleForVideo(textureBytes + decoderBytes + staging);
            return false;
        }
        _clip = selected;
        (_textureBytes, _decoderBytes) = (textureBytes, decoderBytes);
        try
        {
            _decoder = new StoryboardVideoDecoder(selected.Asset.AbsolutePath, metadata.Width, metadata.Height,
                metadata.FrameRateNumerator, metadata.FrameRateDenominator, metadata.FrameCount, QueueSize,
                (QueueSize + 1L) * rgbaBytes, metadata.KeyframeIndices, metadata.Codec.ToString());
            return true;
        }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Fail(selected, error.Message);
            return false;
        }
    }

    private bool Upload(StoryboardVideoFrame frame, int width, int height)
    {
        var staging = _staging!;
        if (_uploadsInFlight >= UploadLimit) return false;
        var fromReservation = staging.TryAcquire();
        if (!fromReservation && !staging.TryAcquireAdditional(_budget)) return false;
        ++_uploadsInFlight;
        var submitted = false;
        try
        {
            using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, frame.Rgba);
            if (image.IsEmpty()) throw new InvalidDataException("Decoded RGBA frame had invalid dimensions.");
            // If the engine call throws after scheduling work, keep the staging charged until its fence.
            submitted = true;
            if (_texture is null)
            {
                _texture = ImageTexture.CreateFromImage(image);
                View.Texture = _texture;
            }
            else _texture.Update(image);
            if (_texture is null || _texture.GetWidth() != width || _texture.GetHeight() != height)
                throw new InvalidDataException("Storyboard video texture could not be created.");
            _uploaded = frame.Index;
            ++FrameUpdates;
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            if (_clip is { } selected) Fail(selected, error.Message);
            return false;
        }
        finally
        {
            if (fromReservation) staging.Finish(submitted, () => --_uploadsInFlight);
            else staging.FinishAdditional(submitted, () => --_uploadsInFlight);
        }
    }

    private void Fail(StoryboardPreparedVideoClip selected, string error)
    {
        if (_failed.Add(selected.Asset.AbsolutePath))
            GD.PushWarning($"Storyboard video for {_identity}, '{selected.Clip.AssetId}' at {selected.Clip.AtMilliseconds} ms, disabled: {error}");
        StopActive();
    }

    private void Hide()
    {
        _shown = -1;
        if (GodotObject.IsInstanceValid(View)) View.Hide();
    }

    private void ClearPendingFrame()
    {
        _pendingFrame?.Dispose();
        _pendingFrame = null;
    }

    private void StopActive()
    {
        Hide();
        ClearPendingFrame();
        _lastMedia = double.NaN;
        _catchUp.ResetLag();
        _uploaded = -1;
        if (_clip is null) return;
        _clip = null;
        _staging?.Dispose();
        _staging = null;
        if (GodotObject.IsInstanceValid(View)) View.Texture = null;
        if (_texture is { } texture)
        {
            texture.Dispose();
            _texture = null;
            StoryboardResidencyLedger.Retire(_textureBytes, 1);
        }
        else StoryboardResidencyLedger.ReleaseUnusedTexture(_textureBytes);
        var decoderBytes = _decoderBytes;
        if (_decoder is { } decoder)
        {
            _decoder = null;
            decoder.Dispose();
            _ = decoder.Completion.ContinueWith(completed =>
            {
                _ = completed.Exception;
                StoryboardResidencyLedger.ReleaseVideoDecoder(decoderBytes);
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        else StoryboardResidencyLedger.ReleaseVideoDecoder(decoderBytes);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_preflightCancellation is { } cancellation)
        {
            _preflightCancellation = null;
            cancellation.Cancel();
            if (_preflight is { } task)
            {
                _preflight = null;
                _ = task.ContinueWith(completed =>
                {
                    _ = completed.Exception;
                    cancellation.Dispose();
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            else cancellation.Dispose();
        }
        StopActive();
    }
}
