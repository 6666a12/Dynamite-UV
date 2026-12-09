using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using Godot;

namespace DynamiteUniverse.Editor;

internal static class V3NativeAuthoringVerification
{
    internal static void Run(Node host)
    {
        var path = new V2PathNote { Id = "fold", Type = V2NoteType.Hold, Time = Bar(4), Center = 2, Width = .5,
            Nodes = [new() { Id = "end", Time = Bar(7), Center = 2, Width = .5, Judge = true, JudgeWasExplicit = true }] };
        var chart = new V2Chart { FormatVersion = V2Format.MotionVersion, ChartId = "motion", AudioOffsetSec = 0,
            Bpms = [new(Bar(0), 240)], NotesLeft = [], NotesRight = [], NotesCenter = [path],
            ScrollSpeeds = [new() { Time = Bar(0), Value = -1, CurveToNext = V2ScrollCurve.Hold },
                new() { Time = Bar(5), Value = 1 }] };
        var adapted = V2RuntimeAdapter.Adapt(chart);
        var stage = new EditorStagePreview { Size = new Vector2(1920, 1080) };
        host.AddChild(stage);
        try
        {
            var hits = new List<StagePathAddRequest>();
            stage.PathAddRequested += hits.Add;
            stage.SetChart(adapted);
            stage.CurrentBar = 4;
            stage.SetAuthoring("PATH", V2NoteType.Hold, EditorTrack.Center, .5, 16);
            var inside = Point(2, .25); var outside = Point(2, -.25);
            DoubleClick(inside); DoubleClick(outside);
            Require(hits.SequenceEqual([new("fold", ExactBarTime.FromFraction(19, 4))]),
                "static Hold ribbon is pickable only on its displayed side and remaining source span");
            hits.Clear();
            stage.SetPlaying(true);
            DoubleClick(inside); DoubleClick(outside);
            Require(hits.SequenceEqual([new("fold", ExactBarTime.FromFraction(19, 4))]),
                "Auto Hold face provides the same clipped PATH pick and remaining source span");
            stage.SetPlaying(false);
            hits.Clear();
            stage.SetChart(V2RuntimeAdapter.Adapt(chart with { NotesCenter = [path with
                { HeadPositionKeys = [new() { Offset = ExactBarTime.Zero, Value = .1 }] }] }));
            stage.CurrentBar = 4;
            DoubleClick(inside);
            Require(hits.Count == 0, "native PATH does not send an insertion that would reshape the node animation");
            stage.SetChart(adapted);
            var anchor = ExactBarTime.FromFraction(13, 3);
            stage.SetPlacementAnchor(anchor);
            stage.CurrentBar = anchor.ToDouble();
            stage.SetAuthoring("PLACE", V2NoteType.Tap, EditorTrack.Center, .75, 16);
            var placed = new List<StagePlacementIntent>();
            stage.PlaceRequested += placed.Add;
            Press(Point(2, -.1)); Release(Point(2, -.1));
            Require(placed.Count == 0 && stage.PlacementPreview is { AmbiguousTime: true },
                "v3 invalid off-rail placement never starts a draft or publishes a command");
            Press(Point(2, 0)); Release(Point(2, 0));
            Require(placed.Count == 1 && placed[0].Time == anchor,
                "v3 rail click commits the chosen exact timeline anchor instead of resnapping");

            var multi = V2RuntimeAdapter.Adapt(chart with { Bpms = [new(Bar(0), 60)], ScrollSpeeds =
                [new() { Time = Bar(0), Value = 1, CurveToNext = V2ScrollCurve.Hold },
                    new() { Time = Bar(5), Value = -1, CurveToNext = V2ScrollCurve.Hold }, new() { Time = Bar(7), Value = 1 }] });
            stage.SetPlacementAnchor(null);
            stage.SetChart(multi);
            stage.CurrentBar = 4;
            placed.Clear();
            var branchPoint = Point(2, .5);
            var current = multi.Metadata.BpmTimeline.RuntimeSecondsAt(4);
            var expected = V3EditorStageProjection.ResolvePlacements(multi.Metadata, Track.Center,
                GameplayStageGeometry.BaseFallSpeedPx * .5, current, 1, 16, true).Candidates;
            Move(branchPoint);
            Require(expected.Count == 3 && stage.PlacementPreview is { AmbiguousTime: false, CandidateCount: 3, CandidateIndex: 0 } first &&
                first.Time == expected[0], "v3 hover defaults to the nearest of three real beat candidates");
            Require(stage.CyclePlacementCandidate(1) && stage.PlacementPreview is { CandidateIndex: 1 } second &&
                second.Time == expected[1], "Tab candidate advances the exact previewed beat");
            Require(stage.CyclePlacementCandidate(-1) && stage.PlacementPreview is { CandidateIndex: 0 } back &&
                back.Time == expected[0], "Shift+Tab candidate returns to the previous exact beat");
            Require(stage.CyclePlacementCandidate(-1) && stage.PlacementPreview is { CandidateIndex: 2 } wrapped &&
                wrapped.Time == expected[2], "candidate cycling wraps to the last real branch");
            Require(stage.CyclePlacementCandidate(1) && stage.CyclePlacementCandidate(1) &&
                stage.PlacementPreview is { CandidateIndex: 1 }, "candidate cycling wraps in both directions");
            Press(branchPoint); Release(branchPoint);
            Require(placed.Count == 1 && placed[0].Time == expected[1],
                "v3 commit uses the displayed candidate rather than resolving another branch on release");

            stage.SetChart(multi);
            stage.CurrentBar = 4;
            stage.SetAuthoring("PLACE", V2NoteType.Hold, EditorTrack.Center, .75, 16);
            placed.Clear();
            Move(branchPoint);
            Require(stage.CyclePlacementCandidate(1), "Hold head accepts the same explicit branch selection");
            Press(branchPoint); Release(branchPoint);
            Require(placed.Count == 0 && stage.PlacementPreview is { TailStage: true } headDraft &&
                headDraft.Time == expected[1], "Hold head draft stays fixed while the tail is unresolved");
            Require(stage.CyclePlacementCandidate(1) && stage.PlacementPreview is { TailStage: true, TailValid: false } sameBeat &&
                sameBeat.Time == expected[1] && sameBeat.TailTime == expected[1],
                "tail branch equal to the fixed head remains visibly invalid");
            Require(stage.CyclePlacementCandidate(1) && stage.PlacementPreview is { TailStage: true, TailValid: true } tailDraft &&
                tailDraft.Time == expected[1] && tailDraft.TailTime == expected[2],
                "tail candidate cycles independently without changing the fixed head");
            Press(branchPoint);
            Require(placed.Count == 1 && placed[0].Time == expected[1] && placed[0].TailTime == expected[2],
                "Hold commit uses the exact head and tail branches shown by the retained draft");

            var plateau = V2RuntimeAdapter.Adapt(chart with { Bpms = [new(Bar(0), 60)], ScrollSpeeds =
                [new() { Time = Bar(0), Value = 1, CurveToNext = V2ScrollCurve.Hold },
                    new() { Time = Bar(5), Value = 0, CurveToNext = V2ScrollCurve.Hold }, new() { Time = Bar(7), Value = 1 }] });
            stage.SetChart(plateau);
            stage.CurrentBar = 4;
            var expectedStopped = V3EditorStageProjection.ResolvePlacements(plateau.Metadata, Track.Center,
                GameplayStageGeometry.BaseFallSpeedPx * 4, plateau.Metadata.BpmTimeline.RuntimeSecondsAt(4), 1, 16, true).Candidates;
            Move(Point(2, 4));
            Require(expectedStopped.Count == 2 && stage.PlacementPreview is
                { AmbiguousTime: false, HasTimePlateau: true, CandidateCount: 2 } stopped &&
                stopped.Time == expectedStopped[0], "zero-speed placement shows real boundary candidates and the continuous-interval warning");

            var messages = new List<string>();
            var controller = new EditorPreviewController(new EditorStageIpc { InProcessOutput = messages.Add })
                { Size = new Vector2(1920, 1080) };
            host.AddChild(controller);
            try
            {
                var controlled = controller.GetNode<EditorStagePreview>("StagePreview");
                controlled.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
                controlled.Size = controller.Size;
                var json = System.Text.Encoding.UTF8.GetString(V2JsonEncoder.EncodeChart(multi.Metadata.SourceChart));
                controller.HandleCommand("load", System.Text.Json.JsonSerializer.SerializeToElement(
                    new { revision = 1, chart = json, title = "multi", bar = 4 }));
                controller.HandleCommand("authoring", System.Text.Json.JsonSerializer.SerializeToElement(
                    new { tool = "PLACE", type = "Tap", track = "Center", width = .75, grid = 16 }));
                using (var move = new InputEventMouseMotion { Position = branchPoint }) controlled.HandlePointerInput(move);
                var keyMessages = messages.Count(line => line.Contains("\"event\":\"key\"", StringComparison.Ordinal));
                using (var tab = new InputEventKey { Keycode = Key.Tab, Pressed = true }) controller._Input(tab);
                Require(controlled.PlacementPreview is { CandidateIndex: 1 } &&
                    messages.Count(line => line.Contains("\"event\":\"key\"", StringComparison.Ordinal)) == keyMessages,
                    "native Tab switches the candidate without leaking a shortcut to the Shell");
                using (var tab = new InputEventKey { Keycode = Key.Tab, Pressed = true, ShiftPressed = true }) controller._Input(tab);
                Require(controlled.PlacementPreview is { CandidateIndex: 0 },
                    "native Shift+Tab returns to the preceding candidate");
            }
            finally { controller.Free(); }
        }
        finally { stage.Free(); }
        GD.Print("PASS v3 native editor signed static/Auto PATH and exact rail placement");

        void Move(Vector2 point) { using var e = new InputEventMouseMotion { Position = point }; stage.HandlePointerInput(e); }
        void Press(Vector2 point) { using var e = new InputEventMouseButton { Position = point, ButtonIndex = MouseButton.Left, Pressed = true }; stage.HandlePointerInput(e); }
        void Release(Vector2 point) { using var e = new InputEventMouseButton { Position = point, ButtonIndex = MouseButton.Left }; stage.HandlePointerInput(e); }
        void DoubleClick(Vector2 point) { using var e = new InputEventMouseButton { Position = point, ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true }; stage.HandlePointerInput(e); }
        static Vector2 Point(double center, double distance)
        {
            var p = GameplayStageGeometry.PositionAt(Track.Center, center, (float)(distance * GameplayStageGeometry.BaseFallSpeedPx));
            return new(p.X, p.Y + 40);
        }
    }

    private static ExactBarTime Bar(int bar) => ExactBarTime.FromFraction(bar, 1);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
