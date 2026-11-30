using System.Text.Json;
using DynamiteUniverse.Shared.Score;

namespace CoreTests;

internal static class ScoreFilePersistenceTests
{
    public static void Run(Action<bool, string> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "du-score-recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "scores.json");
        try
        {
            var store = new ScoreStoreCore();
            var persistence = new ScoreFilePersistence(path, store);
            persistence.Load();
            store.TryUpdateLegacy("pack", "hard", new ScoreRecord { Score = 100, Acc = 80 });
            persistence.Save();
            persistence.Load();
            check(store.GetLegacy("pack", "hard")?.Score == 100, "score file round-trip preserves records");

            var broken = new byte[] { 123, 34, 255, 0 };
            File.WriteAllBytes(path, broken);
            try { persistence.Load(); check(false, "broken score file must report failure"); }
            catch (JsonException) { }
            check(store.GetLegacy("pack", "hard")?.Score == 100, "failed load preserves in-memory scores");
            persistence.Save();
            var backups = Directory.GetFiles(directory, "scores.json.recovery-*");
            check(backups.Length == 1 && File.ReadAllBytes(backups[0]).SequenceEqual(broken),
                "save after failed load preserves the original bytes in a recovery file");
            persistence.Save();
            check(Directory.GetFiles(directory, "scores.json.recovery-*").Length == 1,
                "subsequent saves do not create redundant recovery files");
            persistence.Load();
            check(store.GetLegacy("pack", "hard")?.Score == 100, "recovered score file can be loaded");

            File.WriteAllText(path, "{");
            try { persistence.Load(); } catch (JsonException) { }
            File.Delete(path);
            try { persistence.Save(); check(false, "failed backup must prevent publication"); }
            catch (FileNotFoundException) { }
            check(!File.Exists(path), "failed preservation does not publish a replacement score file");

            TestDeferredCorruptRecovery(directory, check);
            TestDeferredRetryAfterLowerScore(directory, check);
            TestDeferredSchedulingFailure(check);
        }
        finally { Directory.Delete(directory, recursive: true); }
        Console.WriteLine("  Score file recovery and deferred retry checks complete.");
    }

    private static void TestDeferredCorruptRecovery(string directory, Action<bool, string> check)
    {
        var path = Path.Combine(directory, "corrupt-mode.json");
        var parked = path + ".parked";
        var broken = new byte[] { 123, 34, 255, 0 };
        File.WriteAllBytes(path, broken);
        var store = new ModeScoreStore();
        var file = new ModeScoreFile(path, store);
        try { file.Load(); check(false, "corrupt mode score must report a failed load"); }
        catch (JsonException) { }
        File.Move(path, parked); // Simulate a backup failure without changing filesystem permissions.

        var deferred = new Queue<(double Seconds, Action Flush)>();
        var failures = new List<bool>();
        var pending = new DeferredScoreSave(file.Save, (seconds, flush) => deferred.Enqueue((seconds, flush)),
            (_, retry) => failures.Add(retry));
        var identity = new ScoreIdentity("pack", "hard", "rules", "digest");
        pending.AfterScoreAttempt(store.For("standard").TryUpdate(identity, new ScoreRecord { Score = 200, Acc = 80 }));
        check(pending.IsDirty && deferred.Count == 1 && deferred.Peek().Seconds == 0,
            "an accepted BEST schedules a deferred write and remains dirty before commit");
        deferred.Dequeue().Flush();
        check(pending.IsDirty && !File.Exists(path) && failures.SequenceEqual(new[] { true }) &&
            deferred.Count == 1 && deferred.Peek().Seconds > 0,
            "failed preservation leaves the BEST dirty and delays retry without publishing");

        pending.AfterScoreAttempt(store.For("hardcore").TryUpdate(identity, new ScoreRecord { Score = 300, Acc = 90 }));
        pending.Request(); // The gameplay caller's explicit save request must also coalesce.
        check(deferred.Count == 1, "another mode's new BEST and explicit save share the pending retry");
        File.Move(parked, path);
        deferred.Dequeue().Flush();

        var backups = Directory.GetFiles(directory, "corrupt-mode.json.recovery-*");
        check(!pending.IsDirty && deferred.Count == 0 && backups.Length == 1 &&
            File.ReadAllBytes(backups[0]).SequenceEqual(broken),
            "successful retry clears dirty only after preserving the exact corrupt bytes and publishing");
        var loaded = new ModeScoreStore();
        new ModeScoreFile(path, loaded).Load();
        check(loaded.For("standard").Get(identity)?.Score == 200 && loaded.For("hardcore").Get(identity)?.Score == 300,
            "automatic retry persists the latest BEST for each mode after a transient backup failure");
    }

    private static void TestDeferredRetryAfterLowerScore(string directory, Action<bool, string> check)
    {
        var path = Path.Combine(directory, "blocked-mode.json");
        Directory.CreateDirectory(path); // Prevent atomic file publication until the blocker clears.
        var store = new ModeScoreStore();
        var file = new ModeScoreFile(path, store);
        var deferred = new Queue<(double Seconds, Action Flush)>();
        var failures = new List<bool>();
        var pending = new DeferredScoreSave(file.Save, (seconds, flush) => deferred.Enqueue((seconds, flush)),
            (_, retry) => failures.Add(retry));
        var scores = store.For("hardcore");
        pending.AfterScoreAttempt(scores.TryUpdateLegacy("pack", "hard", new ScoreRecord { Score = 400, Acc = 90 }));
        foreach (var expected in new double[] { 0, 1, 3, 10 })
        {
            check(pending.IsDirty && deferred.Count == 1 && deferred.Peek().Seconds == expected,
                $"publication failure keeps one dirty write scheduled at {expected}s");
            deferred.Dequeue().Flush();
        }
        check(pending.IsDirty && deferred.Count == 0 && failures.SequenceEqual(new[] { true, true, true, false }),
            "persistent failure exhausts the finite retry burst but keeps the BEST dirty");

        Directory.Delete(path);
        var newBest = pending.AfterScoreAttempt(scores.TryUpdateLegacy("pack", "hard", new ScoreRecord { Score = 399, Acc = 90 }));
        check(!newBest && pending.IsDirty && deferred.Count == 1 && deferred.Peek().Seconds == 0,
            "a later lower result rearms a deferred write without accepting a new BEST");
        deferred.Dequeue().Flush();
        var loaded = new ModeScoreStore();
        new ModeScoreFile(path, loaded).Load();
        check(!pending.IsDirty && deferred.Count == 0 && loaded.For("hardcore").GetLegacy("pack", "hard")?.Score == 400 &&
            loaded.For("standard").GetLegacy("pack", "hard") is null,
            "retry persists the earlier legacy-direct BEST in the original mode");

        pending.AfterScoreAttempt(false);
        check(deferred.Count == 0, "later non-BESTs do not queue writes once durable");
    }

    private static void TestDeferredSchedulingFailure(Action<bool, string> check)
    {
        Action? scheduled = null;
        var wrote = false;
        var warnings = 0;
        var pending = new DeferredScoreSave(() => wrote = true, (_, flush) =>
        {
            if (warnings == 0) throw new InvalidOperationException("synthetic scheduling failure");
            scheduled = flush;
        }, (_, _) => warnings++);
        check(pending.AfterScoreAttempt(true) && pending.IsDirty && warnings == 1 && !wrote,
            "scheduler failure does not throw into a new BEST or falsely mark it durable");
        pending.AfterScoreAttempt(false);
        scheduled?.Invoke();
        check(wrote && !pending.IsDirty, "the next result retries a failed scheduling request");
    }
}
