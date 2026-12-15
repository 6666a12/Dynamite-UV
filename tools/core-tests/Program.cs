using static CoreTests.CoreTestSupport;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Shared.Score;

namespace CoreTests;

/// <summary>
/// 断言式核心逻辑测试（无测试框架，失败时非零退出）。
/// 跑法：dotnet run --project tools/core-tests/CoreTests.csproj --configuration Release
/// 可选本地开发谱：追加 -- --dev-testdata &lt;packs-dir&gt;
/// </summary>
public static class Program
{

    public static int Main(string[] args)
    {
        Failures = 0;

        string? devTestdataDirectory;
        try
        {
            devTestdataDirectory = args is ["--storyboard-only" or "--storyboard-benchmark"] or
                ["--storyboard-author-samples", _, _] or ["--storyboard-typography" or "--storyboard-typography-materials", _] ? null : ParseArguments(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"Argument error: {ex.Message}");
            Console.Error.WriteLine(
                "Usage: dotnet run --project tools/core-tests/CoreTests.csproj -- " +
                "[--dev-testdata <packs-dir> | --storyboard-only | --storyboard-benchmark | " +
                "--storyboard-author-samples <type-pack> <sweep-pack> | --storyboard-typography <gallery-pack> | " +
                "--storyboard-typography-materials <materials-pack>]");
            return 2;
        }

        try
        {
            if (args is ["--storyboard-benchmark"])
                return StoryboardBenchmark.Run();
            if (args is ["--storyboard-author-samples", var typePack, var sweepPack])
            {
                StoryboardAuthorSampleTests.Run(typePack, sweepPack, Check);
                return Report();
            }
            if (args is ["--storyboard-typography", var gallery])
            {
                StoryboardTypographyTests.Gallery(gallery, Check);
                return Report();
            }
            if (args is ["--storyboard-typography-materials", var materials])
            {
                StoryboardTypographyTests.Materials(materials, Check);
                return Report();
            }
            StoryboardTypographyTests.Model(Check);
            StoryboardTests.Run(Check);
            StoryboardAnimationTests.Run(Check);
            StoryboardStageTests.Run(Check);
            StoryboardTrackSegmentTests.Run(Check);
            StoryboardSequencePhaseTests.Run(Check);
            StoryboardFragmentTests.Run(Check);
            StoryboardValidationTests.Run(Check);
            StoryboardVideoContractTests.Run(Check);
            StoryboardHudTests.Run(Check);
            StoryboardSdkTests.Run(Check);
            if (args is ["--storyboard-only"])
                return Report();

            var chartPath = FindFixturePath();
            Console.WriteLine($"fixture: {chartPath}");

            LegacyChartTests.TestLoad(chartPath, out var chart);
            LegacyChartTests.TestBarTimeConversion(chart!);
            GameplayGeometryTests.TestDropSpeedVisualModel(chart!);
            GameplayGeometryTests.TestConstantBpmVisualSpeed(chart!);
            GameplayGeometryTests.TestGameplayStageGeometry();
            GameplayGeometryTests.TestGameplayMirrorMapping();
            LegacyChartTests.TestAutoFullCombo(chart!);
            if (devTestdataDirectory is not null)
                LegacyChartTests.TestHeadlineCountsAcrossDevPacks(devTestdataDirectory);
            InputJudgementTests.TestWindowOffsets();
            InputJudgementTests.TestMine();
            InputJudgementTests.TestNormalizedScore();
            InputJudgementTests.TestV2InputTimeLock();
            InputJudgementTests.TestExTapBinaryJudgement();
            InputJudgementTests.TestInputJudgeRules();
            SustainJudgementTests.TestDerivedSustainJudgements();
            SustainJudgementTests.TestHoldFailureSettlement();
            SustainJudgementTests.TestReleasedHoldSettlement();
            SustainJudgementTests.TestSustainInterpolation();
            InputJudgementTests.TestResolutionAndScaledVitals();
            V2ChartTests.TestV2ExactBarTimeAndLegacyConversion();
            V2ChartTests.TestV2GeometryJudgementAndSync();
            V2ChartTests.TestV2CurvesMixerAndDigest();
            LocalRecordingSnapshotTests.Run(Check);
            ExactRoundingTests.Run();
            CustomCurvePrecisionTests.Run();
            CustomCurveRuntimeTests.Run();
            CustomCurveFormatTests.Run();
            V3ChartFormatTests.Run();
            SustainJudgementTests.TestD4CFrozenGrace();
            SustainJudgementTests.TestHoldReleaseFreezesGrace();
            ScoreIdentityTests.TestScoreStoreMigrationAndIdentity();
            ResultRevealTests.Run(Check);
            ResultOutcomeTests.Run(Check);
            ResultPreludeTimelineTests.Run(Check);
            TrackHandoffStateTests.Run(Check);
            GameSettingsCodecTests.Run(Check);
            CalibrationStatsTests.Run(Check);
            CalibrationSamplingTests.Run(Check);
            NotePaletteDraftTests.Run(Check);
            SettingsFilePersistenceTests.Run(Check);
            ScoreFilePersistenceTests.Run(Check);
            PathResourceCacheTests.Run(Check);
            PointerInputBufferTests.Run(Check);
            LatestRequestLoaderTests.Run(Check);
            SongBrowseStateTests.Run(Check);
            SongListScrollStateTests.Run(Check);
            CatalogueStretchTests.Run(Check);
            SongCardMotionTests.Run(Check);
            SongDetailRequestTests.Run(Check);
            BehaviorEquivalenceTests.Run(Check);
            ShortHoldTests.Run(Check);
            GradeTests.Run(Check);
            MixerTests.Run(Check);
            BleedHealthTests.Run(Check);
            GameplayEndConditionTests.Run(Check);
            GameplayScoreEligibilityTests.Run(Check);
            GameplayHudStateTests.Run(Check);
            NoteScrollTests.Run();
            V3MotionTests.Run();
            FlacDecoderTests.Run(Check);
            FlacProbeCompatibilityTests.Run(Check);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Core test error: {ex.Message}");
            return 1;
        }

        return Report();
    }

    private static int Report()
    {
        Console.WriteLine();
        if (Failures > 0)
        {
            Console.WriteLine($"FAILED: {Failures} assertion(s) failed.");
            return 1;
        }
        Console.WriteLine("ALL TESTS PASSED");
        return 0;
    }

    private static string? ParseArguments(string[] args)
    {
        if (args.Length == 0)
            return null;
        if (args.Length != 2 || !string.Equals(
                args[0], "--dev-testdata", StringComparison.Ordinal))
            throw new ArgumentException(
                "Expected no arguments or exactly --dev-testdata <packs-dir>.");
        if (string.IsNullOrWhiteSpace(args[1]))
            throw new ArgumentException("--dev-testdata requires a non-empty <packs-dir>.");

        string directory;
        try
        {
            directory = Path.GetFullPath(args[1]);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException(
                $"Invalid --dev-testdata directory '{args[1]}': {ex.Message}");
        }
        if (!Directory.Exists(directory))
            throw new ArgumentException(
                $"--dev-testdata directory does not exist: {directory}");
        return directory;
    }

    private static string FindFixturePath()
    {
        var candidate = Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "synthetic_chart.json");
        if (File.Exists(candidate))
            return candidate;
        throw new FileNotFoundException(
            "Missing copied clean-room fixture. Expected: " + candidate, candidate);
    }
}
