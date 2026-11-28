using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Drives the Shell's actual timer/choice adapter without instantiating any window, stage, or author program.</summary>
internal static class WorkbenchRecoveryVerification
{
    internal static int Standalone()
    {
        var root = Path.Combine(Path.GetTempPath(), "du-recovery-host-" + Guid.NewGuid().ToString("N"));
        var failed = false;
        try
        {
            Run(root, (name, pass) => { Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}"); failed |= !pass; }).GetAwaiter().GetResult();
            return failed ? 1 : 0;
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    internal static async Task Run(string root, Action<string, bool> check)
    {
        Directory.CreateDirectory(root);
        var audio = Path.Combine(root, "original.wav");
        using (var w = new BinaryWriter(File.Create(audio)))
        {
            w.Write("RIFF"u8); w.Write(36 + 160); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(160); w.Write(new byte[160]);
        }
        var store = new EditorRecoveryStore(Path.Combine(root, "user"));
        var warnings = new List<string>(); var busy = false;
        WorkbenchRecoveryHost Host(EditorDocumentSession session) => new(session, store, () => busy, warnings.Add, WorkbenchLocalizer.Shared);
        async Task<Guid> Seed(string title)
        {
            var session = new EditorDocumentSession();
            session.CreateDraft(new("original.host-check", title, "Fixture", "easy", V2Difficulty.Casual, null, 2, false, "Original", 120, 0, 16, audio, null));
            var host = Host(session);
            busy = true; await host.TickAsync();
            check("Host skips a busy tick without synthesizing a recovery slot: " + title, session.RecoverySessionId is null);
            busy = false; await host.TickAsync();
            var id = session.RecoverySessionId!.Value;
            using (var active = store.TryClaim(id)) check("Startup cannot claim active timer host: " + title, active is null);
            session.EndRecovery(false); // Interrupted window (the core suite also kills real child processes).
            host.Close();
            return id;
        }
        var keep = await Seed("Kept draft"); var discard = await Seed("Discarded draft");
        var receiver = new EditorDocumentSession(); var startup = Host(receiver); var adopts = 0; var offered = new HashSet<Guid>();
        await startup.OfferAsync(c =>
        {
            offered.Add(c.SessionId);
            return Task.FromResult(c.SessionId == discard ? RecoveryChoice.Discard : RecoveryChoice.Later);
        }, () => adopts++);
        check("Startup Later and Discard apply only to the chosen draft and do not open a document", receiver.Document is null && adopts == 0 &&
            offered.SetEquals([keep, discard]) && store.Sessions().SequenceEqual([keep]));
        await startup.OfferAsync(c => Task.FromResult(RecoveryChoice.Restore), () => adopts++);
        check("Only explicit Restore enters the workspace callback with a dirty detached document", adopts == 1 &&
            receiver.Document is { IsDirty: true, IsUnpersisted: true, PackageDirectory: null, Title: "Kept draft" });
        check("Adopted recovery stays claimed while the restored document uses its media", store.TryClaim(keep) is null && File.Exists(receiver.ResolveDigestAudio()));
        startup.Fence(); startup.Close();
        check("Approved close leaves no reopenable slot or data warning", store.Sessions().Count == 0 && warnings.Count == 0 && File.Exists(audio));
    }
}
