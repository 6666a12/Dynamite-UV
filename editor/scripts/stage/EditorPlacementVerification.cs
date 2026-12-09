using System.Text;
using System.Text.Json;
using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor;

internal static class EditorPlacementVerification
{
    internal static void Run(Node host, V2RuntimeAdapterResult empty)
    {
        VerifyMixedSnap(empty.Metadata);
        foreach (var track in Enum.GetValues<EditorTrack>())
        {
            VerifyPlacedHits(host, empty.Metadata.SourceChart, track);
            VerifyGhostLine(empty.Metadata, track);
        }
        foreach (var track in Enum.GetValues<EditorTrack>())
        foreach (var bars in new[] { 8, 16 })
        {
            VerifyOffscreenEnds(empty.Metadata, track, bars);
            VerifyPlacement(host, empty, track, bars, V2NoteType.Hold);
            VerifyPlacement(host, empty, track, bars, V2NoteType.Mixer);
        }
        GD.Print("PASS cross-screen placement on three tracks, retained ribbons, wheel routing, exact intent, pending and rejection");
    }

    private static void VerifyPlacedHits(Node host, V2Chart source, EditorTrack track)
    {
        var tap = new V2BasicNote { Id = "place-wheel-tap", Type = V2NoteType.Tap,
            Time = ExactBarTime.FromFraction(1, 8), Center = 2.5, Width = 1 };
        var sourceChart = source with
        {
            NotesLeft = track == EditorTrack.Left ? [tap] : [],
            NotesCenter = track == EditorTrack.Center ? [tap] : [],
            NotesRight = track == EditorTrack.Right ? [tap] : [],
        };
        var chart = V2RuntimeAdapter.Adapt(sourceChart);
        var json = Encoding.UTF8.GetString(V2JsonEncoder.EncodeChart(sourceChart));
        var messages = new List<string>();
        var controller = new EditorPreviewController(new EditorStageIpc { InProcessOutput = messages.Add })
            { Size = new Vector2(1920, 1080) };
        host.AddChild(controller);
        try
        {
            var stage = controller.GetNode<EditorStagePreview>("StagePreview");
            stage.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
            stage.Size = controller.Size;
            void Command(string command, object fields) => controller.HandleCommand(command, JsonSerializer.SerializeToElement(fields));
            Command("load", new { revision = 1, chart = json, title = source.ChartId, bar = 0 });
            Command("authoring", new { tool = "PLACE", type = "Tap", track = track.ToString(), width = 1, grid = 16 });
            var root = stage.GetNode<Node2D>("GameplayStage/AutoPlayback");
            var note = chart.RuntimeChart.AllNotes.Single();
            bool HasResidual() => root.GetChildren().OfType<NoteView>().Any(view => view.Visible && view.IsResidual && view.Model.Id == note.Id);
            void Wheel(MouseButton button)
            {
                using var input = new InputEventMouseButton { ButtonIndex = button, Pressed = true,
                    Position = new Vector2(960, 450), Factor = .3f * GameplayStageGeometry.BaseFallSpeedPx / 100 };
                stage.HandlePointerInput(input);
            }
            Wheel(MouseButton.WheelDown);
            Require(root.Visible && HasResidual() && stage.SelectionBounds(note) is null, "PLACE wheel judges the currently plotted tap");
            var atRail = EditorPlacementGhost.Point(EditorStagePlacement.ToRuntimeTrack(track), 2.5, 0) + new Vector2(0, 40);
            using (var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = atRail })
                stage.HandlePointerInput(click);
            Require(stage.PlacementPreview is { TargetPastLine: true } && !stage.CapturesPointer && stage.PendingPlacementCount == 0,
                "the nearest grid beat behind the rail is explicitly invalid; it never commits unseen");
            Command("update", new { revision = 2, chart = json, title = source.ChartId });
            Require(root.Visible && stage.SelectionBounds(note) is null,
                "a placement snapshot cannot resurrect plotted notes that already crossed the rail");
            var pool = root.GetChildren().ToHashSet();
            Wheel(MouseButton.WheelUp);
            Require(!HasResidual() && stage.SelectionBounds(note) is not null &&
                pool.SetEquals(root.GetChildren()), "rewind silently restores the note without rebuilding native pools");
            Wheel(MouseButton.WheelDown);
            Require(HasResidual(), "recrossing the rail judges the rewound note again");
            Command("playerSpeed", new { multiplier = 1.2, rateRequest = 8 });
            Command("playbackRate", new { multiplier = .8, rateRequest = 9 });
            Command("play", new { playing = true });
            controller._Process(.01);
            Command("play", new { playing = false });
            Require(root.Visible && HasResidual(), "pausing playback in PLACE keeps the judged frame");
            var rateTicks = messages.Select(line => JsonSerializer.Deserialize<JsonElement>(line["DYNA_STAGE ".Length..]))
                .Where(message => message.GetProperty("event").ValueEquals("tick") && message.GetProperty("rateRequest").GetInt64() == 9).ToArray();
            Require(rateTicks.Any(tick => tick.GetProperty("frame").GetBoolean()) && rateTicks.Any(tick => !tick.GetProperty("frame").GetBoolean()) &&
                rateTicks.All(tick => tick.GetProperty("playerSpeed").GetDouble() == 1.2 && tick.GetProperty("playbackRate").GetDouble() == .8),
                "boundary and frame ticks acknowledge both applied rate intents");
            Command("update", new { revision = 3, chart = json, title = source.ChartId });
            Require(root.Visible && stage.SelectionBounds(note) is null && root.ProcessMode == Node.ProcessModeEnum.Disabled,
                "an incremental update keeps a frozen PLACE frame judged");
        }
        finally { controller.Free(); }
    }

    private static void VerifyGhostLine(V2RuntimeChartMetadata metadata, EditorTrack track)
    {
        var overlay = new EditorPlacementOverlay();
        try
        {
            var head = ExactBarTime.FromFraction(1, 8);
            var tail = ExactBarTime.FromFraction(3, 8);
            var ghost = new EditorPlacementVisual((int)V2NoteType.Hold, (int)track, head, tail, 2.5, 1, true, true);
            var root = overlay.GetNode<Node2D>("PlacementGhost");
            overlay.SetPlacement(ghost, metadata, .24, 1, null);
            var headView = root.GetNode<NoteView>("Head");
            var tailView = root.GetNode<NoteView>("Tail");
            var body = root.GetNode<Polygon2D>("Body");
            Require(headView.Visible && tailView.Visible && body.Visible, "ghost appears in front of the rail");
            overlay.SetPlacement(ghost, metadata, .27, 1, null);
            Require(!headView.Visible && tailView.Visible && body.Visible, "ghost head crosses but does not erase the body");
            overlay.SetPlacement(ghost, metadata, .77, 1, null);
            Require(!headView.Visible && !tailView.Visible && !body.Visible, "tail and body leave at the rail, not at the viewport edge");
            overlay.SetPlacement(ghost, metadata, .24, 1, null);
            Require(headView.Visible && tailView.Visible && body.Visible, "rewind restores the same retained ghost nodes");
        }
        finally { overlay.Free(); }
    }

    private static void VerifyMixedSnap(V2RuntimeChartMetadata metadata)
    {
        var author = new EditorStageAuthoring();
        author.Configure("PLACE", V2NoteType.Hold, EditorTrack.Center, 1, 4);
        var head = ExactBarTime.FromFraction(3, 8);
        var tail = ExactBarTime.FromFraction(35, 4);
        Vector2 Point(ExactBarTime time, double now) => EditorPlacementGhost.Point(Track.Center, 2.5,
            (float)((2 * time.ToDouble() - now) * GameplayStageGeometry.BaseFallSpeedPx));
        using var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true };
        using var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left };
        using var zDown = new InputEventKey { Keycode = Key.Z, Pressed = true };
        using var zUp = new InputEventKey { Keycode = Key.Z };
        Input.ParseInputEvent(zDown); Input.FlushBufferedEvents();
        try
        {
            author.HandleInput(down, Point(head, 0), [], metadata, 0, 1);
            author.HandleInput(up, Point(head, 0), [], metadata, 0, 1);
        }
        finally { Input.ParseInputEvent(zUp); Input.FlushBufferedEvents(); }
        StagePlacementIntent? placed = null;
        author.PlaceRequested += (intent, _) => placed = intent;
        author.RefreshPlacementTarget(Point(tail, 17), [], metadata, 17, 1, new HashSet<int>());
        Require(author.PlacementPreview is { Snapped: false, TailSnapped: true } preview && preview.Time == head && preview.TailTime == tail,
            "release Z for the tail without reinterpreting the fixed free head");
        author.HandleInput(down, Point(tail, 17), [], metadata, 17, 1);
        Require(placed?.Time == head && placed.TailTime == tail, "mixed snap commit matches its preview");
    }

    private static void VerifyOffscreenEnds(V2RuntimeChartMetadata metadata, EditorTrack track, int bars)
    {
        var overlay = new EditorPlacementOverlay();
        try
        {
            var path = new EditorPlacementVisual((int)V2NoteType.Hold, (int)track, ExactBarTime.Zero,
                ExactBarTime.FromFraction(bars, 1), 2.5, 1, true, true);
            overlay.SetPlacement(path, metadata, 2 * bars * .5, 1, null);
            var root = overlay.GetNode<Node2D>("PlacementGhost");
            var body = root.GetNode<Polygon2D>("Body");
            var frame = root.GetNode<Line2D>("Frame");
            Require(body.Visible && frame.Visible && root.GetChildren().OfType<NoteView>().All(n => !n.Visible),
                "ribbon is visible even when neither endpoint is in the viewport");
            var children = root.GetChildren().ToArray();
            overlay.SetPlacement(path, metadata, 2 * bars * .5 + .2, 1, null);
            Require(children.SequenceEqual(root.GetChildren()) && body.Visible && frame.Visible,
                "navigation does not allocate replacement ghost nodes");
        }
        finally { overlay.Free(); }
    }

    private static void VerifyPlacement(Node host, V2RuntimeAdapterResult empty, EditorTrack track, int bars, V2NoteType type)
    {
        var stage = new EditorStagePreview();
        host.AddChild(stage);
        try
        {
            stage.Size = new Vector2(1920, 1080);
            stage.SetChart(empty);
            stage.SetAuthoring("PLACE", type, track, 1, 4);

            var runtime = EditorStagePlacement.ToRuntimeTrack(track);
            var p = GameplayStageGeometry.PositionAt(runtime, 2.5, GameplayStageGeometry.BaseFallSpeedPx * .5f);
            var point = new Vector2(p.X, p.Y + 40);
            var initialTime = ExactBarTime.FromFraction(1, 4);
            var intents = new List<StagePlacementIntent>();
            stage.PlaceRequested += intents.Add;
            var wheelDelta = 0d;
            stage.WheelSteps += steps =>
            {
                wheelDelta += steps;
                stage.ScrubTo(stage.CurrentBar * 2 + steps * 100d / GameplayStageGeometry.BaseFallSpeedPx);
            };
            void InputAt(MouseButton button, bool down, float factor = 1)
            {
                using var input = new InputEventMouseButton { ButtonIndex = button, Pressed = down, Position = point, Factor = factor };
                stage.HandlePointerInput(input);
            }
            void ScrollBars(int count) => InputAt(count >= 0 ? MouseButton.WheelDown : MouseButton.WheelUp,
                true, (float)(Math.Abs(count) * 2d * GameplayStageGeometry.BaseFallSpeedPx / 100d));

            using (var hover = new InputEventMouseMotion { Position = point }) stage.HandlePointerInput(hover);
            Require(stage.PlacementPreview?.Time == initialTime, "initial hover resolves the pointer");
            ScrollBars(1);
            Require(stage.PlacementPreview?.Time == initialTime + ExactBarTime.One, "wheel re-resolves a stationary hover");
            stage.CurrentBar = 0;
            InputAt(MouseButton.Left, true);
            Require(stage.CapturesPointer && stage.PlacementPreview is { Resizing: true }, "width adjustment captures the button");
            var wheelBefore = wheelDelta;
            ScrollBars(1);
            Require(wheelDelta == wheelBefore, "width adjustment does not scroll");
            InputAt(MouseButton.Left, false);
            Require(!stage.CapturesPointer && stage.HasActiveDrag && stage.PlacementPreview is { TailValid: false },
                "released head opens a cancellable, non-capturing draft with an invalid stationary tail");
            InputAt(MouseButton.Left, true);
            InputAt(MouseButton.Left, false);
            Require(intents.Count == 0 && stage.PlacementPreview?.Time == initialTime, "invalid tail click keeps the fixed head");

            ScrollBars(bars);
            var target = initialTime + ExactBarTime.FromFraction(bars, 1);
            Require(stage.PlacementPreview is { TailValid: true } far && far.Time == initialTime && far.TailTime == target,
                "cross-screen wheel keeps the head and updates the tail without mouse motion");
            var overlay = stage.GetNode<Node2D>("GameplayStage").GetChildren().OfType<EditorPlacementOverlay>().Single();
            var ghost = overlay.GetNode<Node2D>("PlacementGhost");
            var body = ghost.GetNode<Polygon2D>("Body");
            Require(body.Visible && !ghost.GetNode<NoteView>("Head").Visible && ghost.GetNode<NoteView>("Tail").Visible,
                "body and tail remain visible after the head leaves the stage");
            stage.SetChart(empty, preserveCurrentBar: true, second: stage.CurrentBar * 2);
            Require(stage.PlacementPreview?.TailTime == target, "an ordinary same-difficulty snapshot keeps the draft");
            ScrollBars(-2);
            Require(stage.PlacementPreview?.TailTime == target - ExactBarTime.FromFraction(2, 1), "tail follows reverse navigation");
            ScrollBars(2);
            Require(stage.PlacementPreview?.TailTime == target && ReferenceEquals(body, ghost.GetNode<Polygon2D>("Body")),
                "return to the same beat reuses the ribbon");
            InputAt(MouseButton.Left, true);
            InputAt(MouseButton.Left, false);
            Require(intents.Count == 1 && intents[0].Time == initialTime && intents[0].TailTime == target &&
                stage.PendingPlacementCount == 1, "click commits the displayed head/tail once and leaves a visible receipt pending");
            var request = intents[0].RequestId;
            var pending = overlay.GetNode<Node2D>($"PendingPlacement_{request}");
            Require(pending.GetNode<Polygon2D>("Body").Visible, "submitted ribbon does not disappear while waiting");
            stage.SetChart(empty, preserveCurrentBar: true, second: stage.CurrentBar * 2);
            Require(stage.PendingPlacementCount == 1, "an older snapshot cannot clear a pending placement");
            stage.RejectPlacement(request, "test rejection");
            Require(stage.PendingPlacementCount == 0 && stage.PlacementPreview is { TailStage: true } restored &&
                restored.Time == initialTime && restored.TailTime == target, "rejection restores the long draft for correction");
            InputAt(MouseButton.Left, true);
            InputAt(MouseButton.Left, false);
            Require(intents.Count == 2 && stage.PendingPlacementCount == 1, "retry emits a new placement request");
            stage.SetChart(empty, preserveCurrentBar: true, second: stage.CurrentBar * 2, appliedPlacementThrough: intents[^1].RequestId);
            Require(stage.PendingPlacementCount == 0, "installed coalesced snapshot acknowledges earlier placements");
        }
        finally { stage.Free(); }
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Placement: " + message);
    }
}
