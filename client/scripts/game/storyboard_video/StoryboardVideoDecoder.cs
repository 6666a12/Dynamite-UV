namespace DynamiteUniverse.Game;

/// <summary>One background worker and latest-generation RGBA8 queue. The caller owns the clock and GPU.</summary>
internal sealed class StoryboardVideoDecoder : IDisposable
{
    private readonly object _gate = new();
    private readonly StoryboardFfmpeg _decoder;
    private readonly int _rateNumerator, _rateDenominator, _frameCount, _frameBytes, _capacity;
    private readonly IReadOnlyList<int> _keyframes;
    private readonly Queue<PendingFrame> _ready = new();
    private readonly Stack<byte[]> _free = new();
    private readonly Action<byte[]> _returnLease;
    private TaskCompletionSource? _changed;
    private Request? _pending;
    private CancellationTokenSource? _active;
    private Task? _cancelling;
    private long _generation;
    private bool _disposed, _leased;
    private string? _error;

    internal static bool TryGetConfigurationError(out string? error) =>
        !StoryboardFfmpeg.TryGetTool(out _, out error);

    /// <param name="maxBufferedBytes">Managed RGBA8 for queued and in-flight frames; caller budgets one extra lease.</param>
    internal StoryboardVideoDecoder(string absolutePath, int width, int height,
        int frameRateNumerator, int frameRateDenominator, int frameCount,
        int maxBufferedFrames, long maxBufferedBytes, IReadOnlyList<int>? keyframeIndices = null, string? codec = null)
    {
        if (width is < 2 or > 2560 || height is < 2 or > 1440)
            throw new ArgumentOutOfRangeException(nameof(width), "Storyboard video requires dimensions within 2560×1440.");
        if (frameRateNumerator <= 0 || frameRateDenominator <= 0 || frameRateNumerator > 60L * frameRateDenominator)
            throw new ArgumentOutOfRangeException(nameof(frameRateNumerator), "Expected a positive CFR of at most 60 FPS.");
        if (frameCount <= 0) throw new ArgumentOutOfRangeException(nameof(frameCount));
        _rateNumerator = frameRateNumerator;
        _rateDenominator = frameRateDenominator;
        _frameCount = frameCount;
        _frameBytes = checked(width * height * 4);
        if (maxBufferedFrames is < 1 or > 16 || maxBufferedBytes < _frameBytes)
            throw new ArgumentOutOfRangeException(nameof(maxBufferedBytes), "The queue must fit at least one frame and at most sixteen.");
        _capacity = (int)Math.Min(maxBufferedFrames, maxBufferedBytes / _frameBytes);
        // The shared preflight owns an immutable, sorted keyframe list (virtual when all frames are intra).
        _keyframes = keyframeIndices ?? [0];
        if (_keyframes.Count == 0 || _keyframes[0] != 0 || _keyframes[^1] >= frameCount)
            throw new ArgumentException("Expected a preflighted keyframe table beginning at presentation frame zero.", nameof(keyframeIndices));
        _decoder = new StoryboardFfmpeg(absolutePath, codec, width, height, frameRateNumerator, frameRateDenominator);
        _returnLease = ReleaseLease;
        Completion = Task.Run(WorkAsync);
    }

    internal string? Error { get { lock (_gate) return _error; } }
    internal bool IsIdle { get { lock (_gate) return _pending is null && _active is null; } }
    internal int BufferedFrameCount { get { lock (_gate) return _ready.Count; } }
    // Completes after Dispose, the native child has exited, and the caller's RGBA lease (if any) is released.
    internal Task Completion { get; }

    internal long Seek(int frameIndex)
    {
        if (frameIndex < 0 || frameIndex >= _frameCount) throw new ArgumentOutOfRangeException(nameof(frameIndex));
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ResetLocked();
            _pending = new Request(_generation, frameIndex);
            return _generation;
        }
    }

    /// <summary>Returns the newest available due frame, never a future frame; the caller may reject stale-by-time frames.</summary>
    internal bool TryTakeFrame(int dueIndex, out StoryboardVideoFrame frame)
    {
        frame = null!;
        if (dueIndex < 0) return false;
        lock (_gate)
        {
            if (_disposed || _leased || _error is not null) return false;
            PendingFrame? latest = null;
            while (_ready.TryPeek(out var next) && next.Index <= dueIndex)
            {
                _ready.Dequeue();
                if (latest is { } older) _free.Push(older.Buffer);
                latest = next;
            }
            if (latest is not { } due) return false;
            _leased = true;
            frame = new StoryboardVideoFrame(_generation, due.Index, Seconds(due.Index), due.Buffer, _returnLease);
            SignalLocked();
            return true;
        }
    }

    /// <summary>Invalidates queued and in-flight output; a later Seek can request a fresh generation.</summary>
    internal void Cancel()
    {
        lock (_gate)
            if (!_disposed) ResetLocked();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            ResetLocked();
            _free.Clear();
        }
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            Task? wait = null;
            Request request = default;
            CancellationTokenSource? token = null;
            lock (_gate)
            {
                if (_disposed && !_leased) return;
                if (_pending is { } pending)
                {
                    request = pending;
                    _pending = null;
                    _active = token = new CancellationTokenSource();
                }
                else wait = WaitLocked();
            }
            if (wait is not null)
            {
                await wait.ConfigureAwait(false);
                continue;
            }
            try { await DecodeAsync(request, token!.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (token!.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                UnauthorizedAccessException or TimeoutException or System.ComponentModel.Win32Exception or ArgumentException)
            {
                lock (_gate)
                {
                    if (request.Generation == _generation)
                    {
                        ClearLocked();
                        _error = $"Storyboard FFmpeg decode failed: {ex.Message}";
                    }
                }
            }
            finally
            {
                Task? cancelling;
                lock (_gate)
                {
                    _active = null;
                    cancelling = _cancelling;
                    _cancelling = null;
                }
                if (cancelling is not null) await cancelling.ConfigureAwait(false);
                token!.Dispose();
            }
        }
    }

    private async Task DecodeAsync(Request request, CancellationToken token)
    {
        var low = 0;
        var high = _keyframes.Count;
        while (high - low > 1)
        {
            var mid = low + (high - low) / 2;
            if (_keyframes[mid] <= request.First) low = mid;
            else high = mid;
        }
        // FFmpeg's MP4 seek can be indexed in decode time, not presentation time. An
        // overshoot retries one GOP earlier, then from the beginning as a last resort.
        for (var key = low; ; key = key == low ? key - 1 : 0)
        {
            try
            {
                await DecodeFromAsync(request, _keyframes[key], token).ConfigureAwait(false);
                return;
            }
            catch (StoryboardVideoSeekOvershoot) when (key > 0) { }
        }
    }

    private async Task DecodeFromAsync(Request request, int keyframe, CancellationToken token)
    {
        await using var session = _decoder.Open(keyframe, request.First, token);
        for (var index = request.First; index < _frameCount; index++)
        {
            var buffer = await RentAsync(token).ConfigureAwait(false);
            var queued = false;
            try
            {
                await session.ReadAsync(index, buffer).ConfigureAwait(false);
                lock (_gate)
                {
                    if (request.Generation != _generation) return;
                    _ready.Enqueue(new PendingFrame(index, buffer));
                    queued = true;
                }
            }
            finally
            {
                if (!queued) lock (_gate) { if (!_disposed) _free.Push(buffer); }
            }
        }
        await session.VerifyEofAsync().ConfigureAwait(false);
    }

    private async ValueTask<byte[]> RentAsync(CancellationToken token)
    {
        while (true)
        {
            Task wait;
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                if (_ready.Count < _capacity)
                {
                    if (_free.TryPop(out var buffer)) return buffer;
                    break;
                }
                wait = WaitLocked();
            }
            await wait.ConfigureAwait(false);
        }
        // No large allocation while holding the gameplay-thread lock. This is the only writer/in-flight frame.
        return GC.AllocateUninitializedArray<byte>(_frameBytes);
    }

    private void ReleaseLease(byte[] buffer)
    {
        lock (_gate)
        {
            if (!_disposed) _free.Push(buffer);
            _leased = false;
            SignalLocked();
        }
    }

    private double Seconds(int index) => index * (double)_rateDenominator / _rateNumerator;

    private void ResetLocked()
    {
        _generation++;
        _pending = null;
        _error = null;
        ClearLocked();
        if (_active is not null) _cancelling ??= _active.CancelAsync();
        SignalLocked();
    }

    private void ClearLocked()
    {
        while (_ready.TryDequeue(out var frame)) _free.Push(frame.Buffer);
    }

    private Task WaitLocked() => (_changed ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    private void SignalLocked()
    {
        _changed?.TrySetResult();
        _changed = null;
    }

    private readonly record struct Request(long Generation, int First);
    private readonly record struct PendingFrame(int Index, byte[] Buffer);
}

/// <summary>Only one frame can be checked out. Dispose after copying; its buffer is reused.</summary>
internal sealed class StoryboardVideoFrame(long generation, int index, double seconds, byte[] buffer,
    Action<byte[]> release) : IDisposable
{
    private Action<byte[]>? _release = release;
    internal long Generation { get; } = generation;
    internal int Index { get; } = index;
    internal double PresentationSeconds { get; } = seconds;
    internal byte[] Rgba => _release is not null ? buffer : throw new ObjectDisposedException(nameof(StoryboardVideoFrame));
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke(buffer);
}
