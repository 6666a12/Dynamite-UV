using static EditorTestSupport;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && args[0] == "--writer-crash-child") return WriterRecoveryTests.Child(args[1], args[2]);
            if (args.SequenceEqual(["--writer-recovery"])) { WriterRecoveryTests.Run(); return 0; }
            if (args.SequenceEqual(["--editable-save"])) { EditorConflictTests.Run(); return 0; }
            if (args.SequenceEqual(["--preview-audio"])) { EditorPreviewAudioTests.Run(); return 0; }
            if (args.SequenceEqual(["--stage-static-tests"])) { EditorStaticStageTests.Run(); return 0; }
            if (args.SequenceEqual(["--v3-authoring"])) { V3EditorAuthoringTests.Run(); return 0; }
            if (args.SequenceEqual(["--stage-static-benchmark"])) { EditorStaticStageBenchmark.Run(); return 0; }
            if (args.Length == 3 && args[0] == "--verify-persistence-child")
            {
                PackageLifecycleTests.VerifyChild(args[1], args[2]);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--persistence-output")
            {
                PackageLifecycleTests.Run(args[1]);
                return 0;
            }
            if (args.SequenceEqual(["--curve-cache-benchmark"])) { CustomCurveCacheBenchmark.Run(); return 0; }
            if (args.SequenceEqual(["--curve-cache-tests"])) { CustomCurveCacheTests.Run(); return 0; }
            if (args.SequenceEqual(["--timing-import"])) { TimingFileImportTests.Run(); return 0; }
            if (args.SequenceEqual(["--video-export-snapshot"])) { EditorExportSnapshotTests.Run(); return 0; }
            if (args.SequenceEqual(["--author-intent"])) { EditorAuthorIntentTests.Run(); return 0; }
            if (args.Length == 0) EditorAuthorIntentTests.Run();
            if (args.SequenceEqual(["--author-recovery"])) { EditorRecoveryTests.Run(); return 0; }
            if (args.Length == 3 && args[0] == "--author-recovery-child") return EditorRecoveryTests.Child(args[1], args[2]);
            if (args.Length == 0) EditorRecoveryTests.Run();
            EditorDifficultyWorkflowTests.Run();
            EditorMediaHistoryTests.Run();
            if (args.SequenceEqual(["--difficulty-workflow"])) return 0;
            TimingFileImportTests.Run();
            StepPathTests.Run();
            CustomCurveDocumentTests.Run();
            CustomCurveCacheTests.Run();
            PackageLifecycleTests.Run();
            EditorExportSnapshotTests.Run();
            EditorBatchEditTests.Run();
            EditorNoteClipboardTests.Run();
            EditorGeometryTests.TestExactSnap();
            EditorGeometryTests.TestSideTrackStagePlacement();
            EditorGeometryTests.TestAuthoringAxisAndSnap();
            EditorGeometryTests.TestPlacementGuide();
            EditorGeometryTests.TestExactBarTimeText();
            EditorDocumentTests.TestPropertyCatalog();
            EditorDocumentTests.TestDraftCreationAndValidation();
            EditorDocumentTests.TestDraftPersistenceState();
            EditorDocumentTests.TestCommandsAndSnapshots();
            EditorPathTests.TestAllSevenNoteTypes();
            EditorPathTests.TestPathEditingCommands();
            EditorPathTests.TestPathProjection();
            EditorPathTests.TestPathNodeInsertion();
            StagePathAddRequestTests.Run();
            EditorCommandTests.TestScrollEditingCommands();
            ChartOffsetNudgeTests.Run();
            EditorDocumentTests.TestUndoFollowsOwningChart();
            EditorDocumentTests.TestChartLifecycleCommands();
            EditorCommandTests.TestBpmCollisionIsRejected();
            EditorCommandTests.TestDirectEditingCommands();
            EditorCommandTests.TestCanvasAuthoringController();
            EditorCommandTests.TestEditorPropertySteps();
            EditorCommandTests.TestMenuStepCommands();
            EditorCommandTests.TestSpatialEditPreservesExactTime();
            EditorGeometryTests.TestEditorTimeConversion();
            EditorConflictTests.Run();
            WriterRecoveryTests.Run();
            EditorPreviewAudioTests.Run();
            EditorStaticStageTests.Run();
            PackagePersistenceTests.TestGoldenRoundTrip();
            PackagePersistenceTests.TestStrictPackageOpen();
            PackagePersistenceTests.TestPackageWriter();
            PackageTransactionTests.TestSameDirectoryResourceReplacement();
            PackageTransactionTests.TestSameDirectoryPublicationRollback();
            PackageTransactionTests.TestIncompleteRollbackContinues();
            PackageTransactionTests.TestSameDirectoryCleanupFailure();
            PackagePersistenceTests.TestFirstPackageCreation();
            PackagePersistenceTests.TestEditorSaveSequence();
            AudioProbeTests.Run();
            EditorSessionTests.Run();
            EditorAutoTimelineTests.Run();
            StagePlacementDraftTests.Run();
            EditorCreateRequestTests.Run();
            V3EditorAuthoringTests.Run();
            Console.WriteLine("EDITOR TESTS PASS");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("EDITOR TESTS FAIL: " + exception);
            return 1;
        }
    }
}
