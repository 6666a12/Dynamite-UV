using System.Text;
using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using Godot;

namespace DynamiteUniverse.Editor;

/// <summary>Exercise the integrated renderer/picker, gesture commits and controller wire events.
/// No synthetic Shell edit messages or altered runtime track data.</summary>
internal static class EditorStageViewVerification
{
    internal static void Run(Node host)
    {
        var readout = new EditorStageClockReadout();
        readout.Sample(-.25, -1d / 3, .5, 1.2);
        Check(readout.Text == ("-00:00.250", "-0.3333") && readout.Rates == ("0.5×", "1.2×"),
            "readout preserves signed bar, seconds and both preview rates");
        readout.Sample(1e12, -1e12, 1e12, double.PositiveInfinity);
        Check(readout.Text == (" 1E+12 s", "-1E+12") && readout.Rates == ("1E+12×", "—"),
            "extreme finite readouts use invariant scientific notation without clamping");
        readout.Sample(-.0001, -1e-8, 1, 1);
        Check(readout.Text == (" 00:00.000", " 0.0000"), "subprecision negative samples do not render misleading negative zero");
        readout.Sample(double.NaN, double.NegativeInfinity, double.NaN, double.NegativeInfinity);
        Check(readout.Text == ("—", "—") && readout.Rates == ("—", "—"),
            "non-finite readouts remain visibly invalid");
        readout.Free();
        var fixture = new V2Chart
        {
            ChartId = "stage-views", FormatVersion = V2Format.MotionVersion, AudioOffsetSec = -.25,
            Bpms = [new(ExactBarTime.Zero, 240), new(Bar(2), 120)],
            ScrollSpeeds = [new() { Time = Bar(0), Value = -1, CurveToNext = V2ScrollCurve.Hold }, new() { Time = Bar(5), Value = 1 }],
            NotesLeft = [Tap("left", Bar(1, 3))],
            NotesCenter = [Tap("center", Bar(1, 3)), new V2PathNote
            {
                Id = "path", Type = V2NoteType.Hold, Time = Bar(2), Center = 1, Width = .6,
                CurveToNext = V2PathCurve.Hold,
                Nodes = [new() { Id = "mid", Time = Bar(3), Center = 2, Width = .6, Judge = true },
                    new() { Id = "tail", Time = Bar(4), Center = 3, Width = .6, Judge = true, JudgeWasExplicit = true }],
            }, Tap("motion", Bar(31, 5)) with { PositionKeys = [new() { Offset = -ExactBarTime.One, Value = .5 }] }],
            NotesRight = [Tap("right", Bar(1, 3))],
        };
        var json = Encoding.UTF8.GetString(V2JsonEncoder.EncodeChart(fixture));
        var chart = V2RuntimeAdapter.Adapt(fixture);
        var output = new List<JsonElement>();
        var ipc = new EditorStageIpc { InProcessOutput = line => output.Add(JsonSerializer.Deserialize<JsonElement>(line["DYNA_STAGE ".Length..])) };
        var controller = new EditorPreviewController(ipc) { Size = new(1920, 1080) };
        host.AddChild(controller);
        try
        {
            var stage = controller.GetNode<EditorStagePreview>("StagePreview");
            stage.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
            stage.Size = controller.Size;
            var auto = stage.GetNode<Node2D>("GameplayStage/AutoPlayback");
            var titleAccent = stage.GetNode<ColorRect>("EditorHud/StageHud/DifficultyAccent");
            var target = new { chartId = fixture.ChartId, chartKey = fixture.ChartId, loadRevision = 1, documentId = "verification" };
            Command("stageView", new { mode = "Center", viewRequest = 1L });
            Command("load", new { chart = json, title = "Stage views", bar = 0, revision = 1, curveOwner = fixture.ChartId, target });
            Check(stage.ClockReadout.Visible && stage.ClockReadout.Text == ("-00:00.250", " 0.0000"),
                $"readout shows true signed preview time/bar; visible={stage.ClockReadout.Visible}, actual={stage.ClockReadout.Text}, tick={Last("tick")}");
            var baseSample = Last("tick");
            var allSingles = new[] { (StageViewMode.Left, EditorTrack.Left, "left"), (StageViewMode.Center, EditorTrack.Center, "center"),
                (StageViewMode.Right, EditorTrack.Right, "right") };
            var shown = new List<Rect2>();
            foreach (var (mode, rail, noteId) in allSingles)
            {
                View(mode);
                var projection = Project(mode);
                var screenMin = rail == EditorTrack.Center
                    ? (0 - GameplayStageGeometry.CenterX0) / GameplayStageGeometry.CenterUnitPx
                    : (GameplayStageGeometry.SideY0 - GameplayStageGeometry.DesignHeight) / GameplayStageGeometry.SideUnitPx;
                var screenMax = rail == EditorTrack.Center
                    ? (EditorAuthoredProjection.DesignWidth - GameplayStageGeometry.CenterX0) / GameplayStageGeometry.CenterUnitPx
                    : GameplayStageGeometry.SideY0 / GameplayStageGeometry.SideUnitPx;
                var expectedScreenCenter = rail == EditorTrack.Center
                    ? GameplayStageGeometry.CenterX0 + GameplayStageGeometry.MirrorAxis * GameplayStageGeometry.CenterUnitPx
                    : EditorAuthoredProjection.DesignWidth * .5f;
                Check(Math.Abs(projection.CenterAt(rail, 0) - screenMin) < .00001 &&
                    Math.Abs(projection.CenterAt(rail, EditorAuthoredProjection.DesignWidth) - screenMax) < .00001 &&
                    Math.Abs(projection.X(rail, rail == EditorTrack.Center ? GameplayStageGeometry.MirrorAxis : screenMax / 2 + screenMin / 2) - expectedScreenCenter) < .001 &&
                    Math.Abs(projection.CenterAt(rail, projection.X(rail, 4.75)) - 4.75) < .00001,
                    $"{rail} maps the whole screen to its own gameplay position range ({screenMin:0.###}…{screenMax:0.###})");
                Check(Math.Abs(projection.Y(0) - projection.Y(1) - 2.5 * EditorAuthoredProjection.DesignTravel / 4) < .001 &&
                    Math.Abs(projection.Y(0) - projection.Y(1.6) - EditorAuthoredProjection.DesignTravel) < .001,
                    "default bars are 2.5 times taller and independent of BPM and negative Scroll");
                var id = chart.RuntimeIdsBySourceId[noteId];
                Check(stage.AuthoredCanvas.BodyOf(id) is { } body && body.GetCenter().DistanceTo(Point(mode, rail, 1d / 3, 2.5)) < .01,
                    "selected rail displays authored note in the same front geometry");
                shown.Add(stage.AuthoredCanvas.BodyOf(id)!.Value);
                foreach (var (_, _, other) in allSingles)
                    if (other != noteId) Check(stage.AuthoredCanvas.BodyOf(chart.RuntimeIdsBySourceId[other]) is null, "other rails do not draw or hit");
                Click(Point(mode, rail, 1d / 3, 2.5));
                var picked = Last("selection");
                Check(picked.GetProperty("primary").ValueEquals(noteId) && picked.GetProperty("viewRequest").GetInt64() == ipc.ViewRequest &&
                    picked.GetProperty("target").GetProperty("chartId").ValueEquals(fixture.ChartId), "actual hit selects and stamps the bound rail");
            }
            Check(shown[0].Size == shown[2].Size && !auto.Visible &&
                Math.Abs(shown[0].Size.X / Project(StageViewMode.Left).Unit(EditorTrack.Left) -
                    GameplayStageGeometry.SideNoteLengthUnitPx * GameplayStageGeometry.NoteVisualScale / GameplayStageGeometry.SideUnitPx) < .00001 &&
                Math.Abs(shown[1].Size.X / Project(StageViewMode.Center).Unit(EditorTrack.Center) - GameplayStageGeometry.NoteVisualScale) < .00001,
                "single views scale authored widths with their rails and preserve the original note proportions");
            var rightProjection = Project(StageViewMode.Right);
            var canvas = stage.AuthoredCanvas;
            Command("barGuides", new { left = 0, center = 0, right = 0 });
            Check(canvas.GuideLines(rightProjection, EditorTrack.Right).All(line => line.Tick % 32 == 0),
                "off keeps whole bar marks without helper subdivisions");
            Command("barGuides", new { left = 0, center = 0, right = 1 });
            var dim = canvas.GuideLines(rightProjection, EditorTrack.Right).ToArray();
            Check(dim.Any(line => line.Label == "1/4" && line.Y == rightProjection.Y(.25)) &&
                dim.Single(line => line.Tick == 8).Width > dim.Single(line => line.Tick == 1).Width &&
                !canvas.GuideLines(rightProjection, EditorTrack.Center).Any(),
                "default authored guides show fractional labels, distinct levels and only the visible rail");
            Command("barGuides", new { left = 0, center = 0, right = 2 });
            var bright = canvas.GuideLines(rightProjection, EditorTrack.Right).ToArray();
            var brightFullWidthTicks = bright.Select(line => line.Tick)
                .Where(tick => EditorAuthoredCanvas.DrawsFullWidthGuide(tick, guidesEnabled: true)).ToArray();
            Check(brightFullWidthTicks.Length > 4 && brightFullWidthTicks.All(tick => tick % 2 == 0) &&
                  brightFullWidthTicks.Zip(brightFullWidthTicks.Skip(1)).All(pair => pair.Second - pair.First == 2),
                "enabled single-view full-width guides reach sixteenth-note spacing without thirty-second lines");
            Check(dim.Zip(bright).All(pair => pair.First.Tick == pair.Second.Tick && pair.First.Y == pair.Second.Y &&
                    pair.First.Alpha < pair.Second.Alpha) && dim.Length == bright.Length,
                "brightness changes no guide positions or density");
            var coarse = canvas.GuideLines(rightProjection with { VisibleBars = EditorAuthoredProjection.MaxVisibleBars }, EditorTrack.Right).ToArray();
            Check(coarse.All(line => line.Tick % 2 == 0) && coarse.Count(line => line.Label is not null) < coarse.Length / 2 && coarse.Any(line => line.Tick == 32 && line.Label == "1"),
                "low zoom keeps readable bar marks and decimates finer ticks");
            var panned = rightProjection with { Pan = new Vector2(-130, 80) };
            Check(!panned.ShowsBar(0) && panned.ShowsBar(.25) &&
                canvas.GuideLines(panned, EditorTrack.Right).All(line => line.Y <= EditorAuthoredProjection.JudgeY) &&
                panned.PositionSpan(EditorTrack.Right).Position.X >= panned.EditArea(EditorTrack.Right).Position.X &&
                panned.PositionSpan(EditorTrack.Right).End.X <= panned.EditArea(EditorTrack.Right).End.X,
                "panning clips guides and placement targets at the fixed rulers");
            Command("barGuides", new { left = 0, center = 0, right = 0 });
            var authoredNodes = stage.AuthoredCanvas.FindChildren("*", owned: false);
            Check(stage.AuthoredCanvas.VisibleMaterialBodies > 0 && authoredNodes.OfType<MeshInstance2D>().Any(mesh =>
                {
                    if (mesh.Material is not ShaderMaterial material ||
                        material.Shader.ResourcePath != "res://shaders/note_material.gdshader") return false;
                    using var mask = material.GetShaderParameter("u_mask");
                    return mask.AsGodotObject() is Texture2D;
                }), "authored notes reuse the presentation material and embedded mask texture");
            Command("stageView", new { mode = "Left", viewRequest = 2L }); // stale left request cannot replace the current right
            Check(stage.ViewMode == StageViewMode.Right && ipc.ViewRequest == 4 && Last("stageViewReady").GetProperty("mode").ValueEquals("Right"),
                "ordered view requests reject stale swaps and acknowledge the applied mode");

            // Same rail: mouse-up is itself the final input sample and the exact thirds travel on the wire.
            Author("SELECT");
            var start = Point(StageViewMode.Right, EditorTrack.Right, 1d / 3, 2.5);
            var end = Point(StageViewMode.Right, EditorTrack.Right, 2d / 3, 3);
            var movesBeforePickup = Count("noteMove");
            DoubleClick(start); Move(end);
            Check(!stage.CapturesPointer && stage.HasActiveDrag && Count("noteMove") == movesBeforePickup,
                "second release retains pickup with no early document mutation");
            controller._Notification((int)Control.NotificationWMWindowFocusOut);
            Command("seek", new { bar = 4d });
            Click(end);
            Check(stage.HasActiveDrag && Count("noteMove") == movesBeforePickup, "cannot drop outside original screen after focus loss");
            Command("seek", new { bar = 0d });
            Move(end); KeyPress(Key.Escape);
            Check(!stage.HasActiveDrag && Count("noteMove") == movesBeforePickup, "Escape cancels pickup");
            Down(start); Up(end);
            var move = Last("noteMove");
            Check(move.GetProperty("barDelta").ValueEquals("1/3") && move.GetProperty("centerDelta").GetDouble() == .5,
                "unreported intermediate motion still commits the final exact and spatial intent");
            var firstEdit = move.GetProperty("editRequest").GetInt64();
            Check(firstEdit > 0 && stage.AuthoredCanvas.GeometryOverlay == (firstEdit, null), "move keeps its ghost after release");
            View(StageViewMode.Left);
            Check(stage.AuthoredCanvas.GeometryOverlay is null, "pending geometry is hidden on another view");
            View(StageViewMode.Right);
            Check(stage.AuthoredCanvas.GeometryOverlay == (firstEdit, null), "pending geometry reappears on the originating view");
            Down(start); Up(Point(StageViewMode.Right, EditorTrack.Right, 0, 2.5));
            var secondMove = Last("noteMove");
            var secondEdit = secondMove.GetProperty("editRequest").GetInt64();
            Check(secondMove.GetProperty("barDelta").ValueEquals("-1/3") && secondEdit > firstEdit, "signed exact deltas survive native serialization");
            Command("geometryResult", new { editRequest = firstEdit, loadRevision = 1, reason = (string?)null });
            Command("geometryResult", new { editRequest = secondEdit, loadRevision = 0, reason = (string?)null });
            Check(stage.AuthoredCanvas.GeometryOverlay == (secondEdit, null), "older edit and load acknowledgments cannot clear a newer move");
            Command("geometryResult", new { editRequest = secondEdit, loadRevision = 1, reason = "chart changed" });
            Check(stage.AuthoredCanvas.GeometryOverlay == (secondEdit, "chart changed"), "a matching rejection retains the rejected ghost and reason");
            var edge = stage.AuthoredCanvas.BodyOf(chart.RuntimeIdsBySourceId["right"])!.Value;
            var handle = new Vector2(edge.End.X - 1, edge.GetCenter().Y);
            Down(handle); Move(handle + new Vector2(40, 0)); Up(handle + new Vector2(40, 0));
            var resize = Last("noteResize");
            Check(resize.GetProperty("width").GetDouble() > 1 && resize.GetProperty("center").GetDouble() > 2.5,
                "single-rail width handles publish the same resolved geometry as their ghost");
            var resizeEdit = resize.GetProperty("editRequest").GetInt64();
            Check(resizeEdit > secondEdit && stage.AuthoredCanvas.GeometryOverlay == (resizeEdit, null), "resize supersedes the rejected move's ghost");
            Command("geometryResult", new { editRequest = resizeEdit, loadRevision = 1, reason = (string?)null });
            Check(stage.AuthoredCanvas.GeometryOverlay is null, "success removes the matching geometry overlay");
            Command("authoringScale", new { scale = .25d }); // The path fixture spans several bars.
            Author("PATH");
            View(StageViewMode.Center);
            Author("SELECT");
            var pickupHead = Point(StageViewMode.Center, EditorTrack.Center, 2, 1);
            DoubleClick(pickupHead);
            var drop = Point(StageViewMode.Center, EditorTrack.Center, 7d / 3, 1.5);
            Move(drop); Click(drop);
            var translated = Last("noteMove");
            Check(translated.GetProperty("translatePath").GetBoolean() &&
                translated.GetProperty("barDelta").ValueEquals("1/3") && translated.GetProperty("centerDelta").GetDouble() == .5,
                "pickup sends one rigid path translation");
            Command("geometryResult", new { editRequest = translated.GetProperty("editRequest").GetInt64(), loadRevision = 1L, reason = (string?)null });
            Author("PATH");
            var onStep = Point(StageViewMode.Center, EditorTrack.Center, 2.5, 1);
            var outsideStep = Point(StageViewMode.Center, EditorTrack.Center, 2.5, 1.6);
            var insertions = Count("pathAdd");
            DoubleClick(outsideStep);
            Check(Count("pathAdd") == insertions, "a discontinuous path's invisible gap is not pickable");
            DoubleClick(onStep);
            Check(Count("pathAdd") == insertions + 1 && StagePathAddRequest.Read(Last("pathAdd")).Time == Bar(5, 2),
                "PATH picks the actual covered ribbon and sends one exact insertion");
            var mid = Point(StageViewMode.Center, EditorTrack.Center, 3, 2);
            Down(mid); Up(Point(StageViewMode.Center, EditorTrack.Center, 10d / 3, 2.4));
            Check(Last("pathMove").GetProperty("nodeId").ValueEquals("mid") && Last("pathMove").GetProperty("barDelta").ValueEquals("1/3"),
                "authored PATH node drag moves that exact node rather than the rendered tessellation");
            var pathEdit = Last("pathMove").GetProperty("editRequest").GetInt64();
            Check(pathEdit > resizeEdit && stage.AuthoredCanvas.GeometryOverlay == (pathEdit, null), "PATH moves retain the same pending geometry receipt");
            var pathMoves = Count("pathMove");
            Down(mid); Up(Point(StageViewMode.Center, EditorTrack.Center, 13d / 3, 2));
            Check(Count("pathMove") == pathMoves, "cannot drag a node through a neighbor");

            View(StageViewMode.Unfolded);
            var unfolded = Project(StageViewMode.Unfolded) with { VisibleBars = stage.AuthoredCanvas.VisibleBars };
            Command("barGuides", new { left = 2, center = 2, right = 2 });
            var unfoldedMarks = unfolded.Tracks.Select(rail => canvas.GuideLines(unfolded, rail).ToArray()).ToArray();
            Check(unfoldedMarks[0].Length > 0 && unfoldedMarks.All(marks => marks.All(mark => mark.Label is null) &&
                    marks.Select(mark => (mark.Tick, mark.Y)).SequenceEqual(unfoldedMarks[0].Select(mark => (mark.Tick, mark.Y)))),
                "unfolded draws the same guide heights on all rails without time labels");
            var unfoldedFullWidthTicks = unfoldedMarks.Select(marks => marks.Select(mark => mark.Tick)
                .Where(tick => EditorAuthoredCanvas.DrawsFullWidthGuide(tick, guidesEnabled: true)).ToArray()).ToArray();
            Check(unfoldedFullWidthTicks.All(ticks => ticks.Length > 4 && ticks.All(tick => tick % 2 == 0) &&
                    ticks.Zip(ticks.Skip(1)).All(pair => pair.Second - pair.First == 2)) &&
                  unfoldedFullWidthTicks.Skip(1).All(ticks => ticks.SequenceEqual(unfoldedFullWidthTicks[0])),
                "unfolded keeps identical sixteenth-note guide spacing across all three rails");
            foreach (var (mode, track, _) in allSingles)
            {
                var column = unfolded.Column(track);
                var min = unfolded.X(track, Project(mode).CenterAt(track, 0));
                var max = unfolded.X(track, Project(mode).CenterAt(track, EditorAuthoredProjection.DesignWidth));
                var native = track == EditorTrack.Center ? GameplayStageGeometry.DesignWidth : GameplayStageGeometry.DesignHeight;
                Check(min > column.Position.X && max + 40 * unfolded.Scale < column.End.X &&
                    Math.Abs(max - min - native * unfolded.Scale) < .001,
                    $"{track} fits the single screen and effects translation without stretching");
            }
            Check(unfolded.Tracks.SequenceEqual(EditorAuthoredProjection.AllTracks) &&
                Math.Abs(unfolded.Unit(EditorTrack.Left) / unfolded.Unit(EditorTrack.Center) -
                    GameplayStageGeometry.SideUnitPx / GameplayStageGeometry.CenterUnitPx) < .00001 &&
                unfolded.Column(EditorTrack.Center).Size.X > unfolded.Column(EditorTrack.Left).Size.X &&
                unfolded.Column(EditorTrack.Left).Size == unfolded.Column(EditorTrack.Right).Size,
                "unfolded fits full 1080:1920:1080 screens with one scale");
            Check(!titleAccent.IsVisibleInTree() && !stage.GetNode<Control>("EditorHud/EditorTransport").IsVisibleInTree(),
                "authored views release song card and transport space");
            var centers = allSingles.Select(s => stage.AuthoredCanvas.BodyOf(chart.RuntimeIdsBySourceId[s.Item3])!.Value.GetCenter()).ToArray();
            Check(centers.All(p => p.Y == centers[0].Y) && allSingles.All(rail =>
                stage.AuthoredCanvas.BodyOf(chart.RuntimeIdsBySourceId[rail.Item3])!.Value.GetCenter().DistanceTo(
                    new(unfolded.X(rail.Item2, 2.5), unfolded.Y(1d / 3))) < .01),
                "unfolded draws each actual rail at its proportional column and aligned authored time");
            foreach (var rail in unfolded.Tracks)
            {
                var column = unfolded.Column(rail);
                Check(unfolded.TrackAt(new(column.GetCenter().X, 500)) == rail &&
                    Math.Abs(unfolded.CenterAt(rail, unfolded.X(rail, 3.25)) - 3.25) < .00001,
                    "proportional rail hit and inverse position share the same projection");
                var tapWidth = unfolded.Bounds(rail, V2NoteType.Tap, false, 1, 2.5, 1).Size.X;
                var lineWidth = unfolded.Bounds(rail, V2NoteType.BarLine, false, 1, 2.5, 1).Size.X;
                Check(rail == EditorTrack.Center || Math.Abs(lineWidth / tapWidth -
                    GameplayStageGeometry.SidePositionUnitPx / GameplayStageGeometry.SideNoteLengthUnitPx) < .00001,
                    "only side BarLine visuals use the 190px length scale");
            }
            Command("setSelection", new { revision = 1, selection = new[] { "left", "right" } });
            var beforeMove = Count("noteMove"); var beforeResize = Count("noteResize");
            Down(centers[0]); Move(centers[1]); Up(centers[1]);
            Check(Count("noteMove") == beforeMove, "a drag across a seam cannot reassign or move onto another rail");
            Author("PLACE", "Tap"); // A stale external tool choice cannot turn unfolded into a creation tool.
            var leftBody = stage.AuthoredCanvas.BodyOf(chart.RuntimeIdsBySourceId["left"])!.Value;
            var combinedEdge = new Vector2(leftBody.End.X - 1, leftBody.GetCenter().Y);
            Down(combinedEdge); Up(combinedEdge + new Vector2(18, -stage.AuthoredCanvas.PixelsPerBar / 3));
            Check(Count("noteMove") == beforeMove + 1 && Count("noteResize") == beforeResize &&
                Last("noteMove").GetProperty("noteIds").EnumerateArray().Select(item => item.GetString()).SequenceEqual(["left", "right"]),
                "unfolded edge drag only moves the existing selection; group keeps its authored rails");
            var beforePlace = Count("place");
            DoubleClick(Point(StageViewMode.Unfolded, EditorTrack.Center, 2.5, 1));
            KeyPress(Key.Left); KeyPress(Key.Down); KeyPress(Key.Right);
            Check(Count("key") == 3 && Last("key").GetProperty("key").ValueEquals("Right"),
                "Unfolded forwards the three independent guide arrows");
            KeyPress(Key.Delete); KeyPress(Key.V, ctrl: true); KeyPress(Key.X, ctrl: true); KeyPress(Key.O);
            Check(Count("place") == beforePlace && Count("pathAdd") == insertions + 1 && Count("key") == 3,
                "unfolded canvas cannot place, insert, delete, change timing offset, cut, or paste");

            View(StageViewMode.Left);
            Author("PLACE", "Hold");  // The requested authorship preference stays Right; the view is Left.
            var head = Point(StageViewMode.Left, EditorTrack.Left, 1d / 3, 3.5);
            Click(head);
            Check(stage.PlacementPreview is { TailStage: true } fixedHead && fixedHead.Time == Bar(1, 3) && fixedHead.Track == (int)EditorTrack.Left &&
                !stage.CapturesPointer, "Hold width release fixes the head on the view rail and leaves capture");
            Command("authoringScale", new { scale = 2d });
            Check(stage.AuthoredCanvas.VisibleBars == .8 && stage.PlacementPreview is { TailStage: true } scaledDraft &&
                scaledDraft.Time == Bar(1, 3), "bar-height changes preserve a fixed Hold head and its uncommitted tail");
            Command("authoringScale", new { scale = .25d });
            View(StageViewMode.Right); Up(head);
            Check(stage.PlacementPreview is null, "rail swap hides eligible Hold draft and ignores stale release");
            View(StageViewMode.Unfolded);
            View(StageViewMode.Effects);
            Check(titleAccent.IsVisibleInTree() && titleAccent.Position == new Vector2(52, 884), "Effects restores the gameplay song card location");
            Check(stage.PlacementPreview is null && !stage.AuthoredCanvas.Visible && auto.Visible && stage.ClockReadout.Visible,
                "Effects has real Auto rendering, not authored notes or ghost, while readout remains visible");
            IEnumerable<NoteView> AutoBodies() => auto.FindChildren("*", owned: false).OfType<NoteView>();
            Check(!AutoBodies().Any(v => v.IsVisibleInTree() && v.IsResidual), "Effects swap does not replay already passed hits");
            var beforeSelection = Count("selection");
            Click(Point(StageViewMode.Center, EditorTrack.Center, 2, 1)); DoubleClick(onStep); KeyPress(Key.Delete);
            KeyPress(Key.Space);
            Check(Count("selection") == beforeSelection && Count("place") == beforePlace && Count("pathAdd") == insertions + 1 &&
                Last("key").GetProperty("key").ValueEquals("Space"), "Effects only sends transport/seek, never chart interactions");
            Command("seek", new { bar = 6d });
            var motionNote = chart.RuntimeIdsBySourceId["motion"];
            var motionBody = AutoBodies().FirstOrDefault(v => v.IsVisibleInTree() && v.Model.Id == motionNote);
            Check(motionBody?.GetParent()?.GetParent()?.Name.ToString() == "V3CenterNoteClip" &&
                Math.Abs(motionBody.Position.X - GameplayStageGeometry.CenterToStageX(3.0)) < .1,
                "Effects samples the actual v3 local position track with original gameplay geometry");
            Command("play", new { playing = true });
            controller._Process(.05);
            var playing = Last("tick");
            View(StageViewMode.Left);
            Check(!auto.Visible && stage.PlacementPreview is { TailStage: true } returned && returned.Time == Bar(1, 3) &&
                Count("timelineDuration") == 1 && EqualsTick(playing, Last("tick")),
                "view-only swap keeps running transport and chart while resuming the original Hold rail");
            Command("play", new { playing = false });
            Command("seek", new { bar = 9d });
            var tail = Point(StageViewMode.Left, EditorTrack.Left, 10d + 2d / 3, 3.5, 9);
            Move(tail); Down(tail);
            var placement = StagePlacementIntent.Read(Last("place"));
            Check(placement.Time == Bar(1, 3) && placement.TailTime == Bar(32, 3) && placement.Track == (int)EditorTrack.Left &&
                Count("place") == beforePlace + 1 && stage.PendingPlacementCount == 1,
                "resumed cross-screen tail commits the original exact head and width once");
            Up(tail);
            View(StageViewMode.Center);
            Command("placementRejected", new { requestId = placement.RequestId, loadRevision = 1, reason = "stale" });
            Check(stage.PendingPlacementCount == 0 && stage.PlacementPreview is null, "late rejection clears pending without leaking its draft onto another rail");
            View(StageViewMode.Left);
            Check(stage.PlacementPreview is { TailStage: true }, "late rejection restores the eligible draft only on the original rail");

            Author("SELECT");
            Command("seek", new { bar = 0d });
            Down(Point(StageViewMode.Left, EditorTrack.Left, 1d / 3, 2.5));
            View(StageViewMode.Center);
            Up(Point(StageViewMode.Center, EditorTrack.Center, 2, 4));
            Check(Count("noteMove") == beforeMove + 1, "a captured press cannot publish release after a view swap");
            var boxStart = Point(StageViewMode.Center, EditorTrack.Center, 0, 1.7);
            var boxEnd = Point(StageViewMode.Center, EditorTrack.Center, .6, 3.3);
            Down(boxStart); Move(boxEnd); Up(boxEnd);
            Check(Last("selection").GetProperty("primary").ValueEquals("center"), "range selection hits exact authored parent geometry");
            Down(Point(StageViewMode.Center, EditorTrack.Center, 1d / 3, 2.5));
            controller._Notification((int)Control.NotificationWMWindowFocusOut);
            Up(Point(StageViewMode.Center, EditorTrack.Center, 2, 4));
            Check(Count("noteMove") == beforeMove + 1, "focus loss ends a capture without applying later release");
            Author("PAN");
            var pan = new Vector2(960, 500);
            Down(pan); Up(pan + new Vector2(100, stage.AuthoredCanvas.PixelsPerBar));
            controller._Process(0);
            Check(stage.ClockReadout.Text == (" 00:00.750", " 1.0000") && stage.ClockReadout.Visible &&
                Math.Abs(stage.AuthoredCanvas.BodyOf(chart.RuntimeIdsBySourceId["path"])!.Value.GetCenter().X - (Project(StageViewMode.Center).X(EditorTrack.Center, 1) + 100)) < .1,
                "PAN uses equal-bar motion and leaves the sampled lower-right readout fixed");
            View(StageViewMode.Unfolded);
            Check(Math.Abs(stage.AuthoredCanvas.BodyOf(chart.RuntimeIdsBySourceId["path"])!.Value.GetCenter().X -
                Project(StageViewMode.Unfolded).X(EditorTrack.Center, 1)) < .1, "unfolded does not inherit one rail's PAN offset");
            Check(baseSample.GetProperty("revision").GetInt64() == Last("tick").GetProperty("revision").GetInt64(),
                "view and transport interactions never reload the chart");
            foreach (var mode in new[] { StageViewMode.Center, StageViewMode.Effects })
            {
                View(mode);
                foreach (var scale in new[] { .25d, 1d, 4d })
                {
                    Command("authoringScale", new { scale });
                    Command("seek", new { bar = 1d });
                    var beforeWheel = Last("tick").GetProperty("second").GetDouble();
                    Command("timelineWheel", new { steps = 1d, revision = 1L });
                    var step = mode == StageViewMode.Effects
                        ? Last("tick").GetProperty("second").GetDouble() - beforeWheel
                        : Last("tick").GetProperty("bar").GetDouble() - 1;
                    Check(Math.Abs(step * (mode == StageViewMode.Effects ? GameplayStageGeometry.BaseFallSpeedPx :
                        stage.AuthoredCanvas.PixelsPerBar) - 100) < .001, "wheel advances 100 logical pixels in the installed projection");
                    var scaled = new EditorAuthoredProjection(mode, 0, Vector2.Zero, EditorAuthoredProjection.DefaultVisibleBars / scale);
                    Check(Math.Abs(stage.AuthoredCanvas.PixelsPerBar - EditorAuthoredProjection.DesignTravel / (EditorAuthoredProjection.DefaultVisibleBars / scale)) < .0001 &&
                        Math.Abs(scaled.BarAt(scaled.Y(1d / 3)) - 1d / 3) < .000001,
                        "adjustable authored bar height shares an invertible projection with gesture sensitivity");
                }
            }
            Command("authoringScale", new { scale = 1d });
            View(StageViewMode.Unfolded);
            Command("seek", new { bar = 1d });
            var unresolved = Last("noteMove").GetProperty("editRequest").GetInt64();
            Command("update", new { chart = json, title = "Stage views", revision = 2, curveOwner = fixture.ChartId, target });
            Check(stage.AuthoredCanvas.GeometryOverlay == (unresolved, null), "a chart update does not replace the explicit geometry receipt");
            Command("load", new { chart = json, title = "Stage views", bar = 0, revision = 3, curveOwner = fixture.ChartId,
                target = new { chartId = fixture.ChartId, chartKey = fixture.ChartId, loadRevision = 3, documentId = "verification" } });
            Check(stage.AuthoredCanvas.GeometryOverlay is null, "a full chart load discards the previous edit ghost");
            foreach (var (mode, rail, _) in allSingles)
            {
                View(mode);
                Author("PLACE");
                var projection = Project(mode);
                foreach (var x in new[] { 1f, EditorAuthoredProjection.DesignWidth - 1 })
                {
                    var expectedCenter = EditorStagePlacement.QuantizePosition(
                        projection.CenterAt(rail, x), .1);
                    var edgePoint = new Vector2(x, projection.Y(1d / 3));
                    var placements = Count("place");
                    Move(edgePoint);
                    Check(stage.PlacementPreview is { } preview && Math.Abs(preview.Center - expectedCenter) < .000001 &&
                        !preview.TargetPastLine,
                        $"{mode} preview edge x={x}: center={stage.PlacementPreview?.Center}, expected={expectedCenter}, projected={projection.CenterAt(rail, x)}, past={stage.PlacementPreview?.TargetPastLine}");
                    Click(edgePoint);
                    var edgePlacement = StagePlacementIntent.Read(Last("place"));
                    Check(Count("place") == placements + 1 && edgePlacement.Track == (int)rail &&
                        Math.Abs(edgePlacement.Center - expectedCenter) < .000001 && edgePlacement.Time == Bar(1, 3),
                        $"{mode} commits the displayed full-range placement at x={x}");
                }
            }
            V2BasicNote[] EdgeNotes(string rail, EditorTrack track)
            {
                var minimum = track == EditorTrack.Center
                    ? (0 - GameplayStageGeometry.CenterX0) / GameplayStageGeometry.CenterUnitPx
                    : (GameplayStageGeometry.SideY0 - GameplayStageGeometry.DesignHeight) / GameplayStageGeometry.SideUnitPx;
                var maximum = track == EditorTrack.Center
                    ? (EditorAuthoredProjection.DesignWidth - GameplayStageGeometry.CenterX0) / GameplayStageGeometry.CenterUnitPx
                    : GameplayStageGeometry.SideY0 / GameplayStageGeometry.SideUnitPx;
                return [Tap(rail + "-max", Bar(1, 3)) with { Center = maximum },
                    Tap(rail + "-min", Bar(1, 3)) with { Center = minimum }];
            }
            var edgeChart = fixture with
            {
                NotesLeft = EdgeNotes("left", EditorTrack.Left), NotesCenter = EdgeNotes("center", EditorTrack.Center),
                NotesRight = EdgeNotes("right", EditorTrack.Right),
            };
            Command("load", new { chart = Encoding.UTF8.GetString(V2JsonEncoder.EncodeChart(edgeChart)), title = "Edge positions", bar = 0, revision = 4,
                curveOwner = fixture.ChartId, target = new { chartId = fixture.ChartId, chartKey = fixture.ChartId, loadRevision = 4, documentId = "verification" } });
            foreach (var (mode, rail, id) in allSingles)
            {
                View(mode);
                Author("SELECT");
                var projection = Project(mode);
                foreach (var (x, suffix) in new[] { (1f, "-min"), (EditorAuthoredProjection.DesignWidth - 1, "-max") })
                {
                    var startEdge = new Vector2(x, projection.Y(1d / 3));
                    Click(startEdge);
                    Check(Last("selection").GetProperty("primary").ValueEquals(id + suffix), $"{rail} hits the loaded edge note at x={x}");
                    var moves = Count("noteMove");
                    Down(startEdge); Up(new Vector2(x, projection.Y(2d / 3)));
                    var edgeMove = Last("noteMove");
                    Check(Count("noteMove") == moves + 1 && edgeMove.GetProperty("noteId").ValueEquals(id + suffix) &&
                        edgeMove.GetProperty("barDelta").ValueEquals("1/3") && edgeMove.GetProperty("centerDelta").GetDouble() == 0,
                        $"{rail} moves the edge note without changing its position at x={x}");
                }
            }
            View(StageViewMode.Unfolded);
            var full = canvas.Projection;
            foreach (var (mode, rail, id) in allSingles)
            {
                foreach (var (x, suffix) in new[] { (0f, "-min"), (EditorAuthoredProjection.DesignWidth, "-max") })
                {
                    var px = full.X(rail, Project(mode).CenterAt(rail, x));
                    var edgePoint = new Vector2(px, full.Y(1d / 3));
                    Click(edgePoint);
                    Check(Last("selection").GetProperty("primary").ValueEquals(id + suffix),
                        $"{rail} picks the actual visible edge in unfolded");
                    var destination = new Vector2(px, full.Y(2d / 3));
                    Down(edgePoint); Move(destination); Up(destination);
                    var sent = Last("noteMove");
                    Check(sent.GetProperty("noteId").ValueEquals(id + suffix) && sent.GetProperty("barDelta").ValueEquals("1/3")
                        && sent.GetProperty("centerDelta").GetDouble() == 0, "edge move preserves the exact authored center");
                    Command("geometryResult", new { editRequest = sent.GetProperty("editRequest").GetInt64(), loadRevision = 4, reason = (string?)null });
                }
            }
            var edgeScene = new EditorAuthoredScene(V2RuntimeAdapter.Adapt(edgeChart));
            edgeScene.Frame(full);
            Check(edgeScene.Bodies.Count == 6 && edgeScene.Markers.Count == 0, "all six endpoints appear together");
            var seam = full.Column(EditorTrack.Center).Position.X;
            var seamLeft = new Vector2(seam - .5f, full.Y(1d / 3));
            var seamRight = seamLeft + Vector2.Right;
            Check(edgeScene.Hit(EditorTrack.Center, seamLeft) is null && edgeScene.Hit(EditorTrack.Left, seamRight) is null &&
                edgeScene.Hit(EditorTrack.Center, seamRight)?.Parent.Note.Id == "center-min",
                "wide edge notes stop at the column boundary");
            void Range(UnfoldedRange range) => Click(EditorAuthoredCanvas.RangeButton(range).GetCenter());
            Range(UnfoldedRange.Recommended);
            edgeScene.Frame(canvas.Projection);
            Check(edgeScene.Markers.Count == 6 && edgeScene.Markers.Count(m => m.Left) == 3 && !edgeScene.Bodies.Any(),
                "recommended preset marks hidden points on the correct side without adding hit targets");
            Range(UnfoldedRange.Full);
            var focus = new Vector2(full.X(EditorTrack.Right, 7), 420);
            void Zoom()
            {
                using var wheel = new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Position = focus, CtrlPressed = true, Pressed = true };
                stage.HandlePointerInput(wheel);
            }
            Zoom();
            var zoomed = canvas.Projection;
            Check(zoomed.Viewport.Range == UnfoldedRange.Zoom125 && Math.Abs(zoomed.X(EditorTrack.Right, 7) - focus.X) < .001 &&
                zoomed.Bar == full.Bar && zoomed.PixelsPerBar == full.PixelsPerBar, "Ctrl-wheel anchors horizontal zoom independently of time");
            var ruler = new Vector2(220, EditorAuthoredProjection.FooterY - 18);
            Down(ruler); Move(ruler + new Vector2(110, 30)); Zoom();
            Check(stage.CapturesPointer && canvas.Projection.Viewport == zoomed.Viewport.Shift(EditorTrack.Left, 110),
                "ruler drag affects only the originating column and blocks zoom");
            controller._Notification((int)Control.NotificationWMWindowFocusOut);
            Up(ruler);
            Check(!stage.CapturesPointer && canvas.Projection == zoomed, "focus loss restores pre-drag viewport");
            Down(ruler); Up(ruler + new Vector2(100, 0));
            View(StageViewMode.Right); View(StageViewMode.Unfolded);
            Check(canvas.Projection.Viewport == zoomed.Viewport.Shift(EditorTrack.Left, 100), "released pan survives view changes");
            Range(UnfoldedRange.Full);
            Check(canvas.Projection == full, "full restores the three original ranges");
            var leftEdge = new Vector2(full.X(EditorTrack.Left, -240d / 115), full.Y(1d / 3));
            DoubleClick(leftEdge); Zoom(); Range(UnfoldedRange.Zoom200);
            Check(stage.HasActiveDrag && canvas.Projection == full, "zoom cannot change the pickup's original screen");
            KeyPress(Key.Escape);
            View(StageViewMode.Center);
            Author("PLACE");
            var here = Point(StageViewMode.Center, EditorTrack.Center, 1d/3, 2);
            var there = Point(StageViewMode.Center, EditorTrack.Center, 2d/3, 3);
            var wide = there + new Vector2(50, 0);
            var receiptTarget = new { chartId = fixture.ChartId, chartKey = fixture.ChartId, loadRevision = 4, documentId = "verification" };
            var firstPlaced = Tap("p1", Bar(1,3)) with { Center = 2 };
            var received = edgeChart with { NotesCenter = [firstPlaced] };
            void Patch(long rev, long baseline, V2Chart from, V2Chart to)
            {
                var change = StageNotePatch.Between(from, to)!;
                Command("patch", new { chart = Encoding.UTF8.GetString(V2JsonEncoder.EncodeChart(change.Changes, false)),
                    removed = change.Removed, baseRevision = baseline, title = "receipt", revision = rev,
                    curveOwner = fixture.ChartId, appliedPlacementThrough = Last("place").GetProperty("requestId").GetInt64(),
                    target = receiptTarget });
            }
            Click(here);
            var count = Count("place");
            Down(there); Move(wide);
            var widthPreview = canvas.Placement!;
            Patch(5, 4, edgeChart, received);
            Check(ipc.BaseRevision == 5 && stage.CapturesPointer && canvas.Placement == widthPreview,
                "previous patch preserves the next placement's capture and exact preview");
            Up(wide);
            var committed = StagePlacementIntent.Read(Last("place"));
            Check(Count("place") == count + 1 && committed.Width == widthPreview.Width && committed.Time == widthPreview.Time &&
                committed.Center == widthPreview.Center, "second placement commits once with displayed width, time and center");
            Author("SELECT");
            DoubleClick(here); Move(there);
            var inserted = received with { NotesCenter = [firstPlaced, Tap("a", Bar(1))] };
            Patch(6, 5, received, inserted);
            Check(stage.HasActiveDrag && canvas.GuideBar.HasValue && canvas.Scene is { Modified: true },
                "pickup survives unrelated local insert before existing source IDs");
            var previousMoves = Count("noteMove");
            Click(there);
            Check(Count("noteMove") == previousMoves + 1 && Last("noteMove").GetProperty("noteId").ValueEquals("p1") &&
                Last("noteMove").GetProperty("baseRevision").GetInt64() == 6, "pickup keeps source identity on new revision");
            Down(here); Move(there);
            var conflicted = inserted with { NotesCenter = [firstPlaced with { Center = 1 }, Tap("a", Bar(1))] };
            Patch(7, 6, inserted, conflicted); Up(there);
            Check(Count("noteMove") == previousMoves + 1 && !stage.CapturesPointer, "changed drag source cannot commit stale geometry");
            Patch(9, 6, inserted, conflicted);
            Check(ipc.BaseRevision == 7 && Last("snapshotRequired").GetProperty("revision").GetInt64() == 9,
                "missing baseline requests resync without replacing the active chart");
            var edited = canvas.Scene!;
            Check(edited.Modified && edited.Ids["a"] > edited.Ids["p1"], "edit handles stay stable after ordinal insertion");
            var boxed = StageSelection.Box(chart, [], new HashSet<int> { edited.Ids["p1"], edited.Ids["a"] }, edited);
            Check(boxed.Primary == "a" && boxed.Sources.SequenceEqual(["a", "p1"]), "box order uses source IDs");
            var selected = Point(StageViewMode.Center, EditorTrack.Center, 1d/3, 1);
            Click(selected);
            Check(Last("selection").GetProperty("primary").ValueEquals("p1"), "modified head still picks by source");
            var beforeEffects = Last("tick");
            View(StageViewMode.Effects);
            var expected = V2RuntimeAdapter.Adapt(conflicted);
            var rebuilt = canvas.Scene!;
            Check(!rebuilt.Modified && rebuilt.Ids["a"] == expected.RuntimeIdsBySourceId["a"] &&
                rebuilt.Ids["p1"] == expected.RuntimeIdsBySourceId["p1"] &&
                V2JsonEncoder.EncodeChart(rebuilt.Snapshot()).SequenceEqual(V2JsonEncoder.EncodeChart(conflicted)) &&
                EqualsTick(beforeEffects, Last("tick")), "Effects materializes all local edits with canonical handles and preserves clock");
            View(StageViewMode.Center);
            Click(selected);
            Check(Last("selection").GetProperty("primary").ValueEquals("p1"), "return from Effects keeps the same pick");
            Patch(10, 7, conflicted, inserted);
            Patch(11, 10, inserted, received);
            Check(canvas.Scene is { Modified: true } remaining && remaining.Find("a") is null && remaining.Find("p1")!.Note.Center == 2,
                "undo replacements and removal after Effects");
            var keyed = received with { NotesCenter = [firstPlaced with { SpeedKeys = [new() { Offset = Bar(0), Value = -1 }] }] };
            Patch(12, 11, received, keyed);
            Check(canvas.Scene is { Modified: false } motionScene &&
                V2JsonEncoder.EncodeChart(motionScene.Snapshot()).SequenceEqual(V2JsonEncoder.EncodeChart(keyed)),
                "motion fallback merges onto the latest edited source");
            VerifyLocalRails(fixture);
            GD.Print("PASS native five stage views: rail ranges, zoom, gestures, patches, draft lifetime, gates, Auto, readout");

            void Command(string command, object payload) => controller.HandleCommand(command, JsonSerializer.SerializeToElement(payload));
            void Author(string tool, string type = "Tap") => Command("authoring", new { tool, type, track = "Right", width = 1, grid = tool == "PATH" ? 6 : 3 });
            void View(StageViewMode mode) => Command("stageView", new { mode = mode.ToString(), viewRequest = ipc.ViewRequest + 1 });
            int Count(string evt) => output.Count(data => data.GetProperty("event").ValueEquals(evt));
            JsonElement Last(string evt) => output.Last(data => data.GetProperty("event").ValueEquals(evt));
            void KeyPress(Key key, bool ctrl = false) { using var e = new InputEventKey { Keycode = key, Pressed = true, CtrlPressed = ctrl }; controller._Input(e); }
            Vector2 Point(StageViewMode mode, EditorTrack track, double at, double center, double now = 0)
            {
                var projection = Project(mode, now) with { VisibleBars = stage.AuthoredCanvas.VisibleBars };
                return new(projection.X(track, center), projection.Y(at));
            }
            void Move(Vector2 p) { using var e = new InputEventMouseMotion { Position = p }; stage.HandlePointerInput(e); }
            void Down(Vector2 p, bool twice = false) { using var e = new InputEventMouseButton { Position = p, ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = twice }; stage.HandlePointerInput(e); }
            void Up(Vector2 p) { using var e = new InputEventMouseButton { Position = p, ButtonIndex = MouseButton.Left }; stage.HandlePointerInput(e); }
            void Click(Vector2 p) { Down(p); Up(p); }
            void DoubleClick(Vector2 p) { Click(p); Down(p, twice: true); Up(p); }
        }
        finally { controller.Free(); }
    }

    private static void VerifyLocalRails(V2Chart fixture)
    {
        var hold = (V2PathNote)fixture.NotesCenter[1];
        hold = hold with { Time = Bar(0), Nodes = [hold.Nodes[0], hold.Nodes[1] with { Time = Bar(1000000) }] };
        var source = fixture with { NotesLeft = [], NotesCenter = [hold], NotesRight = [] };
        var scene = new EditorAuthoredScene(V2RuntimeAdapter.Adapt(source));
        var empty = source with { NotesCenter = [] };
        var random = new Random(1213);
        for (var i = 0; i < 160; ++i)
        {
            var id = $"tap{(i < 64 ? i : random.Next(64)):D3}";
            var existing = scene.Find(id);
            var tap = Tap(id, Bar(i < 64 ? i : random.Next(18), 3)) with { Center = i % 10 - 2 };
            var edits = i >= 64 && i % 3 == 0 && existing is not null ? empty :
                i >= 64 && i % 4 == 0 ? empty with { NotesLeft = [tap] } : empty with { NotesCenter = [tap] };
            var patch = new StageNotePatch(edits, existing is null ? [] : [id]);
            source = patch.Apply(source);
            Check(scene.TryPatch(patch), "ordinary change uses local rail");
            if (i % 8 != 7) continue;
            var reference = new EditorAuthoredScene(V2RuntimeAdapter.Adapt(source));
            Check(V2JsonEncoder.EncodeChart(scene.Snapshot()).SequenceEqual(V2JsonEncoder.EncodeChart(source)) &&
                scene.RuntimeCount == reference.RuntimeCount, "rail order and runtime count after rotation");
            foreach (var bar in new[] { 0d, 1d/3, 3, 5, 100000d })
            {
                var view = Project(StageViewMode.Unfolded, bar);
                scene.Frame(view);
                reference.Frame(view);
                Check(scene.Bodies.Select(b => (b.Parent.Note.Id, b.Index, b.Bounds, b.Clip))
                    .SequenceEqual(reference.Bodies.Select(b => (b.Parent.Note.Id, b.Index, b.Bounds, b.Clip))) &&
                    scene.Ribbons.Select(r => (r.Parent.Note.Id, r.Index, r.A, r.B, r.HalfA, r.HalfB, r.Clip))
                    .SequenceEqual(reference.Ribbons.Select(r => (r.Parent.Note.Id, r.Index, r.A, r.B, r.HalfA, r.HalfB, r.Clip))) &&
                    scene.Markers.SequenceEqual(reference.Markers), "local clipping matches full rebuild");
                foreach (var body in reference.Bodies)
                {
                    var p = body.Visible.GetCenter();
                    Check(scene.Hit(body.Parent.Track, p)?.Parent.Note.Id == reference.Hit(body.Parent.Track, p)?.Parent.Note.Id,
                        "overlapping hits keep exact head order");
                }
                if (bar == 100000) Check(scene.Ribbons.Count > 0, "long Hold covers a window with neither endpoint");
            }
        }
        var collision = new StageNotePatch(empty with { NotesLeft = [Tap("tail", Bar(1))] }, []);
        Check(!scene.TryPatch(collision) && scene.Find("tail")?.Note.Id == hold.Id, "node ID collision leaves index unchanged");
    }

    private static bool EqualsTick(JsonElement a, JsonElement b) => new[] { "second", "bar", "playing", "revision" }
        .All(key => JsonElement.DeepEquals(a.GetProperty(key), b.GetProperty(key)));
    private static EditorAuthoredProjection Project(StageViewMode mode, double bar = 0) => new(mode, bar, Vector2.Zero);
    private static V2BasicNote Tap(string id, ExactBarTime time) => new() { Id = id, Time = time, Center = 2.5, Width = 1, Type = V2NoteType.Tap };
    private static ExactBarTime Bar(long n, long d = 1) => ExactBarTime.FromFraction(n, d);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
