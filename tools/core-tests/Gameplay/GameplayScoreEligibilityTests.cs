using DynamiteUniverse.Game;

namespace CoreTests;

internal static class GameplayScoreEligibilityTests
{
    internal static void Run(Action<bool, string> check)
    {
        var publicRun = new GameplayScoreEligibility(auto: false, verification: false, development: false, recording: false);
        check(!publicRun.TryMarkDebugSeek() && !publicRun.WasSeeked && publicRun.CanSaveLocal && publicRun.CanUpload(false),
            "Public blocks debug transport without invalidating ordinary local and online scores");
        check(publicRun.CanSaveLocal && !publicRun.CanUpload(true),
            "BLEED failures retain the existing local BEST policy but are never uploaded");

        var developmentRun = new GameplayScoreEligibility(auto: false, verification: false, development: true, recording: false);
        check(developmentRun.CanSaveLocal && developmentRun.CanUpload(false), "an unmodified development run can earn scores");
        check(developmentRun.TryMarkDebugSeek() && developmentRun.WasSeeked && !developmentRun.CanSaveLocal && !developmentRun.CanUpload(false),
            "an accepted debug jump permanently disables both score destinations in this run");
        check(developmentRun.TryMarkDebugSeek() && !developmentRun.CanSaveLocal && !developmentRun.CanUpload(false),
            "another debug jump cannot restore eligibility");
        check(new GameplayScoreEligibility(false, false, true, false).CanSaveLocal,
            "a fresh run does not inherit a prior run's seek latch");

        foreach (var suppressed in new[] { new GameplayScoreEligibility(true, false, true, false),
            new GameplayScoreEligibility(false, true, true, false), new GameplayScoreEligibility(false, false, true, true) })
            check(!suppressed.CanSaveLocal && !suppressed.CanUpload(false), "Auto, verification and recording leave scores untouched");
        var recording = new GameplayScoreEligibility(false, false, true, true);
        check(!recording.TryMarkDebugSeek() && !recording.WasSeeked, "recording disables debug transport even in a development channel");
    }
}
