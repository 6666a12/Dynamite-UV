namespace DynamiteUniverse.Game;

/// <summary>A fresh scene owns each run's eligibility, separate from the moving transport position.</summary>
internal sealed class GameplayScoreEligibility(bool auto, bool verification, bool development, bool recording)
{
    internal bool WasSeeked { get; private set; }
    internal bool CanSaveLocal => !auto && !verification && !recording && !WasSeeked;
    internal bool CanUpload(bool stageFailure) => CanSaveLocal && !stageFailure;

    // Both a nonzero debug start and an accepted F12 jump must go through this latch.
    // Rejected requests do not change an otherwise ordinary run.
    internal bool TryMarkDebugSeek()
    {
        if (!development || recording) return false;
        WasSeeked = true;
        return true;
    }
}
