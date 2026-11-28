using System.Collections.Concurrent;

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
    }
}
