using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace DynamiteUniverse.Game;

/// <summary>Fixed Windows FFmpeg software-decode process protocol for local, preflighted CFR MP4.</summary>
internal sealed class StoryboardFfmpeg
{
    internal const string EnvironmentVariable = "DUV_STORYBOARD_FFMPEG";
    private readonly string _exe, _path, _codec;
    private readonly int _width, _height, _rateNumerator, _rateDenominator;

    internal static bool TryGetTool(out string? path, out string? error)
    {
        path = null;
        if (!OperatingSystem.IsWindows())
        {
            error = "Storyboard MP4 video decoding is available only on Windows.";
            return false;
        }
        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configured) || !IsDrivePath(configured) ||
            !string.Equals(Path.GetFileName(configured), "ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(configured))
        {
            error = $"Set {EnvironmentVariable} to an existing absolute local ffmpeg.exe (with H.264, HEVC and libdav1d AV1 decoders).";
            return false;
        }
        path = Path.GetFullPath(configured);
        error = null;
        return true;
    }

    internal StoryboardFfmpeg(string path, string? codec, int width, int height, int rateNumerator, int rateDenominator)
    {
        if (!TryGetTool(out var tool, out var error)) throw new InvalidOperationException(error);
        if (!IsDrivePath(path) || !string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected an absolute local MP4 path.", nameof(path));
        _exe = tool!;
        _path = Path.GetFullPath(path);
        _codec = codec?.ToLowerInvariant() switch
        {
            "h264" or "avc1" => "h264",
            "h265" or "hevc" or "hvc1" => "hevc",
            "av1" or "av01" => "libdav1d",
            _ => throw new ArgumentException("Expected a preflighted H.264, HEVC, or AV1 codec.", nameof(codec)),
        };
        (_width, _height, _rateNumerator, _rateDenominator) = (width, height, rateNumerator, rateDenominator);
    }

    private static bool IsDrivePath(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
        path[2] is '\\' or '/' && !path.AsSpan(2).Contains(':');

    internal Session Open(int keyframe, int first, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo
        {
            FileName = _exe, WorkingDirectory = Path.GetDirectoryName(_exe)!,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8,
        };
        info.Environment.Remove("FFREPORT");
        info.Environment.Remove("AV_LOG_FORCE_COLOR");
        info.Environment["AV_LOG_FORCE_NOCOLOR"] = "1";
        void Add(params string[] arguments)
        {
            foreach (var argument in arguments) info.ArgumentList.Add(argument);
        }
        // The command is fixed; a package supplies only a constrained local input path. -y applies
        // to the unique kernel pipe below, never a real output file. MOV external references stay off.
        Add("-y", "-hide_banner", "-nostdin", "-nostats", "-loglevel", "repeat+info", "-xerror",
            "-max_alloc", "67108864", "-filter_threads", "1", "-copyts", "-start_at_zero",
            "-protocol_whitelist", "file", "-f", "mov", "-enable_drefs", "0", "-max_pixels", "3686400",
            "-err_detect", "explode", "-threads", "2", "-hwaccel", "none", "-noautorotate", "-c:v", _codec);
        if (_codec == "libdav1d") Add("-max_frame_delay", "2");
        if (keyframe > 0) Add("-ss", FormatTime(Math.Ceiling(Microseconds(keyframe))), "-noaccurate_seek");
        // Drop seek preroll before pixel conversion and pipe traffic. The rounded filter time gates
        // inclusion only; exact stream PTS are independently checked before returning every frame.
        var firstTime = FormatTime(Math.Max(0, Math.Floor(Microseconds(first)) - 1));
        var filter = $"select=gte(t\\,{firstTime}),format=rgba,showinfo=checksum=0";
        var pipeName = $"duv-storyboard-{Guid.NewGuid():N}";
        Add("-i", _path, "-map", "0:V:0", "-an", "-sn", "-dn", "-vf", filter,
            "-fps_mode", "passthrough", "-pix_fmt", "rgba", "-c:v", "rawvideo", "-threads", "1",
            "-avioflags", "direct", "-f", "rawvideo", $@"\\.\pipe\{pipeName}");
        return new Session(info, pipeName, _path, first, _width, _height, _rateNumerator, _rateDenominator, token);
    }

    private decimal Microseconds(int index) => (decimal)index * _rateDenominator * 1_000_000 / _rateNumerator;
    private static string FormatTime(decimal micros) => (micros / 1_000_000).ToString("0.000000", CultureInfo.InvariantCulture);

    internal sealed class Session : IAsyncDisposable
    {
        private const int MaxLine = 2048;
        private static readonly TimeSpan IoDeadline = TimeSpan.FromSeconds(10);
        private static readonly Regex TimeBase = new(@"\bconfig in time_base: (\d+)/(\d+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex Stamp = new(@"\bn:\s*(\d+)\s+pts:\s*(-?\d+)\s+pts_time:\S*.*?\bfmt:(\S+).*?\bs:(\d+)x(\d+)\s+i:(\S+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private readonly Process _process;
        private readonly FileStream _source;
        private readonly NamedPipeServerStream _output;
        private readonly Task _connected;
        private readonly CancellationToken _owner;
        private readonly CancellationTokenSource _io;
        private readonly CancellationTokenRegistration _abort;
        private readonly Task _pump;
        private readonly Channel<FrameStamp> _stamps = Channel.CreateBounded<FrameStamp>(new BoundedChannelOptions(8)
        {
            SingleReader = true, SingleWriter = true, AllowSynchronousContinuations = false,
            FullMode = BoundedChannelFullMode.Wait,
        });
        private readonly int _first, _width, _height, _numerator, _denominator;
        private string? _diagnostic;

        internal Session(ProcessStartInfo info, string pipeName, string path, int first, int width, int height,
            int numerator, int denominator, CancellationToken owner)
        {
            (_first, _width, _height, _numerator, _denominator) = (first, width, height, numerator, denominator);
            _owner = owner;
            _io = CancellationTokenSource.CreateLinkedTokenSource(owner);
            _process = new Process { StartInfo = info };
            // Hold a read share while FFmpeg reopens the file, denying write/replace during decode.
            try
            {
                if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                    throw new InvalidDataException("Storyboard video is no longer a regular local file.");
                _source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (_source.Length is <= 0 or > 512L * 1024 * 1024)
                    throw new InvalidDataException("Storyboard video exceeds local MP4 file bounds.");
                // A larger overlapped pipe avoids moving 1080p60 RGBA (~500 MB/s) through 4 KiB stdio writes.
                _output = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous, 1024 * 1024, 0);
                owner.ThrowIfCancellationRequested();
                if (!_process.Start()) throw new IOException("Could not start configured ffmpeg.exe.");
                AppDomain.CurrentDomain.ProcessExit += AbortOnExit;
                _abort = _io.Token.UnsafeRegister(static process => Kill((Process)process!), _process);
                _connected = _output.WaitForConnectionAsync(_io.Token);
                _pump = PumpAsync(_process.StandardError);
            }
            catch
            {
                AppDomain.CurrentDomain.ProcessExit -= AbortOnExit;
                _abort.Dispose();
                Kill(_process);
                try { _process.WaitForExit(); }
                catch (InvalidOperationException) { } // It never started.
                _process.Dispose();
                _output?.Dispose();
                _source?.Dispose();
                _io.Dispose();
                throw;
            }
        }

        internal async Task ReadAsync(int expected, byte[] pixels)
        {
            _io.CancelAfter(IoDeadline);
            try
            {
                if (!await _stamps.Reader.WaitToReadAsync(_io.Token).ConfigureAwait(false) ||
                    !_stamps.Reader.TryRead(out var frame))
                {
                    await CheckExitAsync().ConfigureAwait(false);
                    throw new InvalidDataException($"FFmpeg ended before preflighted presentation frame {expected}.");
                }
                var numerator = (Int128)frame.Pts * frame.TimeBaseNumerator * _numerator;
                var denominator = (Int128)frame.TimeBaseDenominator * _denominator;
                if (expected == _first && numerator > expected * denominator)
                    throw new StoryboardVideoSeekOvershoot($"FFmpeg seek skipped target presentation frame {expected}.");
                if (frame.Ordinal != expected - _first || numerator != expected * denominator ||
                    frame.Width != _width || frame.Height != _height)
                    throw new InvalidDataException($"FFmpeg frame {expected} disagrees with preflighted MP4 PTS or dimensions.");
                await _connected.ConfigureAwait(false);
                try { await _output.ReadExactlyAsync(pixels, _io.Token).ConfigureAwait(false); }
                catch (EndOfStreamException)
                {
                    await CheckExitAsync().ConfigureAwait(false);
                    throw new InvalidDataException($"FFmpeg emitted incomplete RGBA data for presentation frame {expected}.");
                }
                _owner.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (!_owner.IsCancellationRequested)
            {
                throw new TimeoutException("FFmpeg did not produce a complete frame within ten seconds.");
            }
            finally { _io.CancelAfter(Timeout.Infinite); }
        }

        internal async Task VerifyEofAsync()
        {
            _io.CancelAfter(IoDeadline);
            try
            {
                if (await _output.ReadAsync(new byte[1], _io.Token).ConfigureAwait(false) != 0 ||
                    await _stamps.Reader.WaitToReadAsync(_io.Token).ConfigureAwait(false))
                    throw new InvalidDataException("FFmpeg emitted frames beyond the preflighted MP4 duration.");
                await CheckExitAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!_owner.IsCancellationRequested)
            {
                throw new TimeoutException("FFmpeg did not finish decoding within the I/O deadline.");
            }
            finally { _io.CancelAfter(Timeout.Infinite); }
        }

        private async Task CheckExitAsync()
        {
            await _process.WaitForExitAsync(_io.Token).ConfigureAwait(false);
            await _pump.ConfigureAwait(false);
            if (_process.ExitCode != 0)
                throw new InvalidDataException($"{_process.StartInfo.FileName} exited with code {_process.ExitCode}" +
                    (_diagnostic is { } message ? $": {message}" : "."));
        }

        private async Task PumpAsync(StreamReader error)
        {
            // showinfo also logs source side data, potentially on very long lines. Retain only a
            // short line prefix and one concise diagnostic; the channel can never grow with media length.
            var chunk = new char[MaxLine];
            var line = new char[MaxLine];
            var length = 0;
            var timeNumerator = 0;
            var timeDenominator = 0;
            try
            {
                int count;
                while ((count = await error.ReadAsync(chunk.AsMemory(), _io.Token).ConfigureAwait(false)) > 0)
                    for (var i = 0; i < count; i++)
                    {
                        if (chunk[i] != '\n')
                        {
                            if (length < MaxLine) line[length++] = chunk[i];
                            continue;
                        }
                        if (length != 0 && ParseLine(new string(line, 0, length).TrimEnd('\r'),
                                ref timeNumerator, ref timeDenominator) is { } stamp)
                            await _stamps.Writer.WriteAsync(stamp, _io.Token).ConfigureAwait(false);
                        length = 0;
                    }
                if (length != 0 && ParseLine(new string(line, 0, length), ref timeNumerator, ref timeDenominator) is { } final)
                    await _stamps.Writer.WriteAsync(final, _io.Token).ConfigureAwait(false);
                _stamps.Writer.TryComplete();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException)
            {
                _stamps.Writer.TryComplete(ex);
            }
        }

        private FrameStamp? ParseLine(string line, ref int timeNumerator, ref int timeDenominator)
        {
            if (!line.StartsWith("[Parsed_showinfo_", StringComparison.Ordinal))
            {
                if (line.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("unrecognized", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("failed", StringComparison.OrdinalIgnoreCase))
                    _diagnostic ??= line[..Math.Min(line.Length, 350)];
                return null;
            }
            var config = TimeBase.Match(line);
            if (config.Success)
            {
                if (!ParseInt(config.Groups[1], out timeNumerator) || !ParseInt(config.Groups[2], out timeDenominator) ||
                    timeNumerator <= 0 || timeDenominator <= 0)
                    throw new InvalidDataException("FFmpeg did not report a valid source PTS time base.");
                return null;
            }
            if (!line.Contains("] n:", StringComparison.Ordinal)) return null;
            var stamp = Stamp.Match(line);
            if (!stamp.Success || timeNumerator <= 0 || timeDenominator <= 0 ||
                !ParseInt(stamp.Groups[1], out var ordinal) ||
                !long.TryParse(stamp.Groups[2].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pts) ||
                stamp.Groups[3].Value != "rgba" || !ParseInt(stamp.Groups[4], out var width) ||
                !ParseInt(stamp.Groups[5], out var height) || stamp.Groups[6].Value != "P")
                throw new InvalidDataException("FFmpeg did not report a supported progressive RGBA8 frame with source PTS.");
            return new FrameStamp(ordinal, pts, timeNumerator, timeDenominator, width, height);
        }

        private static bool ParseInt(Group group, out int number) =>
            int.TryParse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out number);

        public async ValueTask DisposeAsync()
        {
            // A canceled Stream read is not sufficient on Windows pipes. Kill the native child,
            // unblock both pipes/channel, and hold the worker reservation until the process is gone.
            Kill(_process);
            await _io.CancelAsync().ConfigureAwait(false);
            try
            {
                await _process.WaitForExitAsync().ConfigureAwait(false);
                await _pump.ConfigureAwait(false);
                try { await _connected.ConfigureAwait(false); }
                catch (Exception error) when (error is OperationCanceledException or IOException) { }
            }
            finally
            {
                AppDomain.CurrentDomain.ProcessExit -= AbortOnExit;
                await _abort.DisposeAsync().ConfigureAwait(false);
                _process.Dispose();
                _output.Dispose();
                _source.Dispose();
                _io.Dispose();
            }
        }

        private void AbortOnExit(object? sender, EventArgs args) => Kill(_process);

        private static void Kill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { } // Wait still owns the child lifetime.
        }

        private readonly record struct FrameStamp(int Ordinal, long Pts, int TimeBaseNumerator,
            int TimeBaseDenominator, int Width, int Height);
    }
}

internal sealed class StoryboardVideoSeekOvershoot(string message) : IOException(message);
