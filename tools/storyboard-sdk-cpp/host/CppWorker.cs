using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk.CppHost;

internal static class CppWorker
{
    internal static string Run(string executable, string project, ulong seed, int timeoutMs, BuildContext context,
        CancellationToken abort)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(abort);
        deadline.CancelAfter(timeoutMs);
        var source = Receive(executable, project, new Commands(context, seed), deadline.Token, timeoutMs, abort);
        context.ThrowIfCancelled();
        return source;
    }

    private static string Receive(string executable, string project, Commands commands, CancellationToken clock,
        int timeoutMs, CancellationToken abort)
    {
        var options = new ProcessStartInfo(executable)
        {
            WorkingDirectory = project, UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, CreateNoWindow = true, StandardInputEncoding = new UTF8Encoding(false),
        };
        using var process = new Process { StartInfo = options };
        var launched = false;
        try
        {
            clock.ThrowIfCancellationRequested();
            launched = process.Start();
            if (!launched) throw new InvalidDataException("Could not start the C++ worker.");
            var wire = new WorkerWire(process.StandardOutput.BaseStream, process.StandardInput.BaseStream, clock);
            var first = wire.Read();
            if (first is not { Opcode: "hello", Args: ["3"] })
                throw new InvalidDataException("C++ worker must begin with an exact protocol v3 handshake.");
            wire.Reply("ok", commands.Greeting());
            string? scene = null;
            for (var count = 1; count < 250_000; count++)
            {
                clock.ThrowIfCancellationRequested();
                var request = wire.Read() ?? throw new InvalidDataException("C++ worker exited before submitting a complete scene.");
                switch (request)
                {
                    case ("fail", [var message]):
                        throw new InvalidDataException($"C++ generator failed: {WorkerWire.Abbreviate(message)}");
                    case ("scene", []) when scene is null:
                        scene = wire.ReadScene();
                        wire.Reply("ok", []);
                        break;
                    case ("done", []) when scene is not null:
                        wire.Reply("ok", []);
                        if (wire.Read() is not null) throw new InvalidDataException("Unexpected protocol output after done.");
                        process.WaitForExitAsync(clock).GetAwaiter().GetResult();
                        if (process.ExitCode != 0) throw new InvalidDataException($"C++ worker exited with code {process.ExitCode} after done.");
                        return scene;
                    default:
                        if (scene is not null) throw new InvalidDataException("Only done or fail may follow a scene submission.");
                        try { wire.Reply("ok", commands.Evaluate(request.Opcode, request.Args)); }
                        catch (Exception error) when (error is StoryboardAuthoringException or InvalidDataException or ArgumentException or FormatException)
                        {
                            try { wire.Reply("err", [WorkerWire.Abbreviate(error.Message)]); }
                            catch (Exception writeError) when (writeError is IOException or OperationCanceledException) { }
                            throw;
                        }
                        break;
                }
            }
            throw new InvalidDataException("C++ worker request budget exceeded.");
        }
        catch (OperationCanceledException) when (abort.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) when (clock.IsCancellationRequested)
        { throw AuthorErrors.Create(BuildPhase.Generate, $"C++ worker timed out after {timeoutMs} ms."); }
        catch (DecoderFallbackException)
        { throw AuthorErrors.Create(BuildPhase.Generate, "Worker protocol contains invalid UTF-8."); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            Win32Exception or ArgumentException or FormatException or OverflowException)
        { throw AuthorErrors.Create(BuildPhase.Generate, error.Message); }
        finally
        {
            if (launched && !process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); process.WaitForExit(2000); }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or AggregateException) { }
            }
        }
    }

    private sealed class Commands(BuildContext context, ulong seed)
    {
        private const int MaxRandomStreams = 32_768;
        private readonly List<RandomStream> _random = [];
        private int _randomKeyBytes;
        internal string[] Greeting() => [context.Chart?.Id ?? "", Number(seed)];

        internal IEnumerable<string> Evaluate(string op, string[] args)
        {
            context.ThrowIfCancelled();
            return (op, args) switch
            {
                ("image", [var id, var path]) => Image(id, path),
                ("stagefile", [var path]) => [context.Assets.RegisterStageFile(path)],
                ("video", [var id, var path]) => Video(id, path),
                ("bpm", [var at]) => [Number(Chart().BpmAt(Time(at)))],
                ("media", [var at, var mode]) => [Number(Chart().ToMediaMs(Time(at), RoundingMode(mode)).Value)],
                ("beats", [var from, var until, var subdivisions]) =>
                    Chart().BeatGrid(Time(from), Time(until), Int(subdivisions)).Select(at => at.ToString()),
                ("notes", [var from, var until]) => Chart().NotesIn(Time(from), Time(until)).SelectMany(note =>
                    new[] { note.Id, note.Type.ToString(), note.Track.ToString(), note.Time.ToString(), note.EndTime.ToString() }),
                ("rng", [var key]) => [OpenRandom(key)],
                ("next", [var handle]) => [NextRandom(Int(handle))],
                _ => throw new InvalidDataException("Unknown or out-of-order C++ worker request, or incorrect argument count."),
            };
        }

        private string[] Image(string id, string path)
        {
            var info = context.Assets.Info(context.Assets.Register(id, path));
            return [Number(info.Width), Number(info.Height)];
        }

        private string[] Video(string id, string path)
        {
            var video = context.Assets.RegisterVideo(id, path);
            var info = context.Assets.Info(video);
            var codec = info.Codec switch
            {
                StoryboardVideoCodec.H264 => "h264", StoryboardVideoCodec.H265 => "h265", StoryboardVideoCodec.Av1 => "av1",
                _ => throw new InvalidDataException("Unknown video codec."),
            };
            return [Number(info.Width), Number(info.Height), codec, Number(info.FrameRateNumerator),
                Number(info.FrameRateDenominator), Number(info.FrameCount)];
        }

        private string OpenRandom(string key)
        {
            var size = Encoding.UTF8.GetByteCount(key);
            if (_random.Count >= MaxRandomStreams || size > 8192 || size > 4 * 1024 * 1024 - _randomKeyBytes)
                throw new InvalidDataException("C++ worker random stream budget exceeded.");
            var id = _random.Count;
            _random.Add(context.Random.ForKey(key));
            _randomKeyBytes += size;
            return Number(id);
        }

        private string NextRandom(int handle) => (uint)handle < (uint)_random.Count
            ? Number(_random[handle].NextUnit()) : throw new InvalidDataException("Unknown random stream handle.");

        private ChartView Chart() => context.Chart ?? throw new InvalidDataException("C++ worker requested a chart query without a bound chart.");
        private static Rounding RoundingMode(string name) => name switch
        {
            "floor" => Rounding.Floor, "ceiling" => Rounding.Ceiling, "nearest-even" => Rounding.NearestEven,
            _ => throw new InvalidDataException("Unknown media-time rounding mode."),
        };
        private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
        private static int Int(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        private static long Long(string text) => long.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        private static BarTime Time(string text)
        {
            var plus = text.IndexOf('+');
            if (plus < 0) return BarTime.At(Long(text));
            var slash = text.IndexOf('/', plus + 1);
            if (slash < 0) throw new InvalidDataException("Expected an exact bar time.");
            return BarTime.At(Long(text[..plus]), Long(text[(plus + 1)..slash]), Long(text[(slash + 1)..]));
        }
    }
}
