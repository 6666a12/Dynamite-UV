using System.Collections.Concurrent;
using System.Text.Json;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal static class StageCommandOutboxVerification
{
    internal static void Run(Action<string,bool> check)
    {
        using var blocked = new ManualResetEventSlim(); using var resume = new ManualResetEventSlim(); using var drained = new ManualResetEventSlim();
        var received = new ConcurrentQueue<string>(); var encoded = new ConcurrentQueue<int>();
        var errors = new ConcurrentQueue<Exception>(); var owner = Environment.CurrentManagedThreadId; var worker = owner;
        var outbox = new StageCommandOutbox(line =>
        {
            worker = Environment.CurrentManagedThreadId; received.Enqueue(line);
            if (line == "load-A") { blocked.Set(); if (!resume.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException(); }
            if (line == "end") drained.Set();
        }, errors.Enqueue);
        try
        {
            var a = new StageDocumentTarget(Guid.NewGuid(), Guid.NewGuid(), "hard", "A", 1);
            var b = a with { ChartKey = "B", Load = 7 };
            outbox.Post(() => "load-A", graph:true);
            if (!blocked.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Stage writer did not enter the fake pipe");
            void Update(StageDocumentTarget target, int revision) => outbox.Post(() => { encoded.Enqueue(revision); return "update-"+revision; },target, true);
            Update(a,2); Update(a,3); outbox.Post(() => "seek"); Update(a,4); outbox.Post(() => "modal"); Update(a,5);
            outbox.Post(() => "load-B",graph:true); Update(b,8); Update(b,9); outbox.Post(() => "end");
            check("A stalled stage pipe does not serialize or write unconsumed updates on the UI thread",encoded.IsEmpty && worker != owner);
            resume.Set(); if (!drained.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Outbox did not drain");
            check("Only adjacent updates of one loaded target coalesce; seek, modal and load order survive",errors.IsEmpty &&
                received.SequenceEqual(["load-A","update-3","seek","update-4","modal","update-5","load-B","update-9","end"]) && encoded.SequenceEqual([3,4,5,9]));
        }
        finally { resume.Set(); outbox.Stop(false); }
        check("Old connection cannot accept new chart work after shutdown",!outbox.Post(() => "old"));
        VerifyTimelineSeeks(check);
    }

    private static void VerifyTimelineSeeks(Action<string, bool> check)
    {
        using var blocked = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        using var drained = new ManualResetEventSlim();
        var timeline = new WorkbenchTimeline(new TimelineView());
        var first = timeline.ResolveSeek(.29, 3, null);
        var final = timeline.ResolveSeek(.64, 3, null);
        string Wire(TimelineSeekTarget target, long id) => GodotStageService.EncodeSeek(target.Bar, id);
        var firstLine = Wire(first, 1);
        var received = new ConcurrentQueue<string>();
        var errors = new ConcurrentQueue<Exception>();
        var outbox = new StageCommandOutbox(line =>
        {
            received.Enqueue(line);
            if (line == firstLine)
            {
                blocked.Set();
                if (!resume.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            }
            if (line == "end") drained.Set();
        }, errors.Enqueue);
        StageSeekResult Pointer(double bar, long id, int? grid = 3, long gesture = 1, bool initial = false)
        {
            var target = timeline.ResolveSeek(bar, grid, null);
            return outbox.PostTimelineSeek(new(bar, gesture, initial), target, () => Wire(target, id));
        }

        try
        {
            Pointer(.29, 1, initial: true);
            if (!blocked.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Pointer-down did not reach the fake pipe");
            using var wire = JsonDocument.Parse(firstLine);
            check("Seek: old wire carries only command, projected bar and the clock request",
                wire.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet().SetEquals(["command", "bar", "clockRequest"]) &&
                wire.RootElement.GetProperty("command").GetString() == "seek" && wire.RootElement.GetProperty("bar").GetDouble() == 1d / 3 &&
                wire.RootElement.GetProperty("clockRequest").GetInt64() == 1);
            check("Seek: distinct pointer samples on the same exact third do not resubmit an in-flight seek",
                first.Anchor == ExactBarTime.FromFraction(1, 3) && Pointer(.37, 2) == StageSeekResult.Duplicate);
            // Even beyond the outbox capacity, each adjacent, unconsumed drag sample only replaces the last one.
            for (var id = 2; id <= 302; id++) Pointer(id % 2 == 0 ? .64 : .99, id);
            check("Seek: equivalent targets also deduplicate before the latest sample has been written",
                Pointer(.62, 303) == StageSeekResult.Duplicate);

            var expected = new List<string> { firstLine, Wire(final, 302) };
            long next = 303;
            bool survived = true;
            foreach (var barrier in new[] { "play", "pause", "load-B", "authoring", "setSelection", "timelineWheel", "ordinary-seek" })
            {
                outbox.Post(() => barrier, graph: barrier == "load-B");
                survived &= Pointer(.62, next) == StageSeekResult.Queued;
                expected.Add(barrier);
                expected.Add(Wire(final, next++));
            }
            check("Seek: a fresh sample on the same target cannot deduplicate across other commands", survived);
            check("Seek: a free target at the same double is not identical to an exact anchor",
                Pointer(final.Bar, next, grid: null) == StageSeekResult.Queued);
            expected[^1] = Wire(final, next++);
            Pointer(.62, next, gesture: 2, initial: true); expected.Add(Wire(final, next++));
            Pointer(.99, next, gesture: 2); expected.Add(Wire(timeline.ResolveSeek(.99, 3, null), next++));
            Pointer(.62, next, gesture: 3, initial: true); expected.Add(Wire(final, next++));
            Pointer(.62, next, gesture: 4, initial: true); expected.Add(Wire(final, next));
            outbox.Post(() => "end"); expected.Add("end");
            resume.Set();
            if (!drained.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Seek outbox did not drain");
            check("Seek: only the newest pending drag sample reaches the pipe per barrier; separate clicks survive",
                errors.IsEmpty && received.SequenceEqual(expected));
        }
        finally { resume.Set(); outbox.Stop(false); }
    }
}
