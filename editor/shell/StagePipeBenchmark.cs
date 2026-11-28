using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Opt-in transport benchmark. Both arms use the CURRENT wire contract and a real OS
/// pipe; only the thread that encodes/writes changes. No Avalonia dispatcher, child, audio or GPU.</summary>
internal static class StagePipeBenchmark
{
    private const string ChartId = "x2-original", NoteId = "p000160";
    private static readonly StageDocumentTarget Target = new(Guid.Empty, Guid.Empty, ChartId, "x2-fixed", 1);
    private static readonly StageMediaSource Media = new(null, null);
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private static long Tick() => Stopwatch.GetTimestamp();
    private static double Ms(long a, long b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds;
    private static string Wire(V2Chart snapshot, string[] selection) => GodotStageService.EncodeDocument(true,
        Target, Media, snapshot, "X2", "Community", 10, 2, selection, "Hard", 10);
    private static void Edit(EditorDocument doc) => doc.Execute(new MovePathNoteCommand(NoteId,
        ExactBarTime.FromFraction(10, 1), .5 + (160 % 11) * .4 + .125, 1));

    internal static int Run()
    {
        try
        {
            Console.WriteLine($"Stage pipe benchmark: {RuntimeInformation.OSDescription}; {RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture}; no GUI or child.");
            Console.WriteLine("Fixed graphics workload (1920x1080, bar/second 10); change one Hold head. Requested pipe buffer 4096 B, BOM-less UTF-8 WriteLine+Flush; receiver sleeps only AFTER Write starts. New path posts ONE update (no coalescing benefit).");
            Console.WriteLine("Column medians in ms of 3 alternating pairs after warmup. Foreground = document command + detached snapshot + sync dispatch/queued Post. Drain = final newline read, NOT stage parse/draw. Both received byte sequences checked against a reference, including newline.");
            Console.WriteLine("heads,wire_bytes,hold_ms,mode,edit_ms,snapshot_ms,dispatch_ms,foreground_ms,queue_to_encode_ms,encode_ms,write_flush_ms,write_to_first_read_ms,write_to_drain_ms,edit_to_drain_ms");
            foreach (int heads in new[] { 1000, 10000, 50000 })
            {
                var doc = Document(heads);
                Edit(doc);
                var expected = Utf8.GetBytes(Wire(doc.BuildStageSnapshot(ChartId), [NoteId]) + Environment.NewLine);
                doc.Undo();
                var received = new byte[expected.Length];
                foreach (bool queued in new[] { false, true }) Sample(doc, expected, received, queued, 0);
                foreach (int hold in new[] { 0, 30 })
                {
                    var sync = new List<double[]>(); var posted = new List<double[]>();
                    for (int i = 0; i < 3; i++)
                        foreach (bool queued in new[] { i % 2 != 0, i % 2 == 0 })
                            (queued ? posted : sync).Add(Sample(doc, expected, received, queued, hold));
                    Print("sync", sync); Print("outbox", posted);
                    void Print(string mode, List<double[]> rows) => Console.WriteLine($"{heads},{expected.Length},{hold},{mode}," +
                        string.Join(',', Enumerable.Range(0, rows[0].Length).Select(col => rows.Select(r => r[col])
                            .Order().ElementAt(1).ToString("F3", CultureInfo.InvariantCulture))));
                }
            }
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine("STAGE PIPE BENCHMARK FAILED: " + e); return 1; }
    }

    private static double[] Sample(EditorDocument doc, byte[] expected, byte[] received, bool queued, int hold)
    {
        using var pipe = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None, 4096);
        // Share the SAME SafeHandle object in this process. DisposeLocalCopyOfClientHandle is for
        // a handle duplicated/inherited by ANOTHER process; it would close our real reader here.
        using var input = new AnonymousPipeClientStream(PipeDirection.In, pipe.ClientSafePipeHandle);
        using var writer = new StreamWriter(pipe, Utf8, 4096, leaveOpen: true) { AutoFlush = true };
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var flushed = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = Task.Factory.StartNew(() =>
        {
            try
            {
                writing.Task.WaitAsync(Timeout).GetAwaiter().GetResult();
                if (hold != 0) Thread.Sleep(hold);
                long first = Tick(); int used = 0;
                // Read exactly one newline-framed JSON message, not until EOF. A malformed or
                // longer message cannot wait forever for a reader that stopped consuming it.
                while (used < received.Length)
                {
                    int n = input.Read(received, used, Math.Min(received.Length - used, 64 * 1024));
                    if (n == 0) throw new EndOfStreamException("Truncated stage message");
                    var part = received.AsSpan(used, n); used += n;
                    if (part.Contains((byte)'\n')) break;
                }
                long end = Tick();
                if (used != expected.Length || !received.AsSpan().SequenceEqual(expected))
                    throw new InvalidDataException("Received stage bytes differ (including framing)");
                return (first, end);
            }
            // Only a failing reader must break a blocked write. On success, keep its handle
            // open until the explicit writer.Flush() has also returned, just like a living peer.
            catch { input.Dispose(); throw; }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        long encodedAt = 0, encodedEnd = 0, writeAt = 0;
        int producer = Environment.CurrentManagedThreadId, encoder = -1, pipeWriter = -1;
        void Write(string line)
        {
            pipeWriter = Environment.CurrentManagedThreadId;
            writeAt = Tick(); writing.TrySetResult();
            writer.WriteLine(line); writer.Flush();
            flushed.TrySetResult(Tick());
        }
        var outbox = queued ? new StageCommandOutbox(Write, ex =>
            { writing.TrySetException(ex); flushed.TrySetException(ex); }) : null;
        bool edited = false;
        try
        {
            long start = Tick(); Edit(doc); edited = true; long editEnd = Tick();
            var snapshot = doc.BuildStageSnapshot(ChartId);
            string[] selection = [NoteId]; // Frozen before posting, as in SendDocument.
            long dispatch = Tick();
            string Encode() { encodedAt = Tick(); encoder = Environment.CurrentManagedThreadId;
                string line = Wire(snapshot, selection); encodedEnd = Tick(); return line; }
            if (outbox is null) Write(Encode());
            else if (!outbox.Post(Encode, Target, graph: true)) throw new IOException("Stage writer unexpectedly stopped");
            long foregroundEnd = Tick();
            long writeEnd = flushed.Task.WaitAsync(Timeout).GetAwaiter().GetResult();
            var (first, end) = drain.WaitAsync(Timeout).GetAwaiter().GetResult();
            if (encoder != pipeWriter || (encoder != producer) != queued) throw new InvalidOperationException("Wrong dispatch thread");
            return [Ms(start, editEnd), Ms(editEnd, dispatch), Ms(dispatch, foregroundEnd), Ms(start, foregroundEnd),
                queued ? Ms(dispatch, encodedAt) : 0, Ms(encodedAt, encodedEnd), Ms(writeAt, writeEnd),
                Ms(writeAt, first), Ms(writeAt, end), Ms(start, end)];
        }
        finally { outbox?.Stop(false); writing.TrySetCanceled(); if (edited) doc.Undo(); }
    }

    // Same original mixed-track fixture as the static-view benchmark: 16 heads/bar, 240 BPM,
    // long Hold/Mixer crossing bar 10, three note rates, no files, copyrighted data or audio.
    private static EditorDocument Document(int count)
    {
        var tracks = new List<V2Note>[] { [], [], [] };
        for (int i = 0; i < count; i++)
        {
            string id = $"p{i:D6}"; var time = ExactBarTime.FromFraction(i, 16); double center = .5 + (i % 11) * .4;
            double rate = (i % 3) switch { 0 => .5, 1 => 1.75, _ => 1 };
            bool hold = i % 16 == 0;
            tracks[i % 3].Add(i % 16 <= 1 ? new V2PathNote { Id = id, Time = time, Center = center, Width = 1,
                Type = hold ? V2NoteType.Hold : V2NoteType.Mixer, ScrollSpeedMultiplier = rate,
                Nodes = [new() { Id = id + "t", Time = time + ExactBarTime.FromFraction(i < 2 ? 32 : 1, 1),
                    Center = 2.75, Width = .75, Judge = hold ? true : null, JudgeWasExplicit = hold }] }
                : new V2BasicNote { Id = id, Time = time, Center = center, Width = 1, ScrollSpeedMultiplier = rate,
                    Type = (i % 16) switch { 2 => V2NoteType.BarLine, 3 => V2NoteType.ExTap, 4 => V2NoteType.Drag,
                        5 => V2NoteType.Mine, _ => V2NoteType.Tap } });
        }
        var chart = new V2Chart { ChartId = ChartId, AudioOffsetSec = 0, Bpms = [new(ExactBarTime.Zero, 240)],
            ScrollSpeeds = [new() { Time = ExactBarTime.Zero, Value = 1 }, new() { Time = ExactBarTime.FromFraction(12, 1), Value = .55 },
                new() { Time = ExactBarTime.FromFraction(20, 1), Value = 1.25 }], NotesLeft = tracks[0], NotesCenter = tracks[1], NotesRight = tracks[2] };
        var pack = new V2Pack { Id = "x2.pipe", Revision = 1, Artist = "Community", Title = "X2", Audio = "unused.wav",
            Charts = [new() { Id = ChartId, Difficulty = V2Difficulty.Hard, Level = 10, Charters = ["Community"], File = "charts/x2.json" }] };
        return EditorDocument.FromPackage(null, pack, new Dictionary<string, V2Chart> { [ChartId] = chart });
    }
}
