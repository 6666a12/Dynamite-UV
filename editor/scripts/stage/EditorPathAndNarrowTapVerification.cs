using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using Godot;

namespace DynamiteUniverse.Editor;

/// <summary>Drives the native stage's real polygon slots and mouse dispatch, without Shell or HWND input.</summary>
internal static class EditorPathAndNarrowTapVerification
{
    internal static void Run(Node host, V2Chart template)
    {
        var stage = new EditorStagePreview { Size = new Vector2(1920, 1080) };
        host.AddChild(stage);
        try
        {
            foreach (var track in Enum.GetValues<EditorTrack>())
            {
                VerifyPath(stage, template, track);
                VerifyNarrowTap(stage, template, track);
            }
        }
        finally { stage.Free(); }
        GD.Print("PASS PATH actual step/straight ribbons, clipping and exact Z insertion; narrow Tap center/edge on all tracks");
    }

    private static void VerifyPath(EditorStagePreview stage, V2Chart template, EditorTrack track)
    {
        var added = new List<StagePathAddRequest>();
        stage.PathAddRequested += added.Add;
        void Install(V2PathNote path, int grid = 32)
        {
            added.Clear();
            stage.SetChart(Adapt(template, track, path));
            stage.SetAuthoring("PATH", path.Type, track, path.Width, grid);
        }
        void Click(double bar, double center, float cross = 0, double now = 0) =>
            DoubleClick(stage, Point(track, bar, center, now) + Cross(track, cross));

        try
        {
            foreach (var type in new[] { V2NoteType.Hold, V2NoteType.Mixer })
            {
                Install(new V2PathNote
                {
                    Id = "step", Type = type, Time = At(1, 16), Center = 1, Width = .3,
                    CurveToNext = V2PathCurve.Hold,
                    Nodes = [PathNode("step-mid", type, At(1, 4), 4, .3), PathNode("step-tail", type, At(3, 8), 4, .3)],
                });
                Click(5d / 32, 2.5); // Midpoint of the old timestamp-sorted, nonexistent diagonal.
                Click(.25, 2.5);     // The same-time discontinuity isn't an insertable face.
                Require(added.Count == 0, $"{track} {type}: no bogus step diagonal or step bridge");
                Click(5d / 32, 1);
                Click(5d / 16, 4);
                Require(added.SequenceEqual(new StagePathAddRequest[] { new("step", At(5, 32)), new("step", At(5, 16)) }),
                    $"{track} {type}: both real plateaus retain the parent and exact time");
            }

            var wide = Straight("wide", V2NoteType.Hold, At(1, 8), At(3, 8), 2);
            Install(wide);
            Click(.25, 2.5, cross: 42); // In the rendered face, but outside the old 30px centerline radius.
            Require(added.SequenceEqual(new StagePathAddRequest[] { new("wide", At(1, 4)) }), $"{track}: straight Hold width");
            stage.CurrentBar = .25;
            Click(3d / 16, 2.5, now: .25);
            Click(5d / 16, 2.5, now: .25);
            Require(added.Count == 2 && added[^1].Time == At(5, 16), $"{track}: judgement-line clip keeps the actual remaining span");

            Install(Straight("thin", V2NoteType.Mixer, At(1, 8), At(3, 8), 2));
            Click(.25, 2.5, cross: 12);
            Click(.25, 2.5, cross: 4);
            Require(added.SequenceEqual(new StagePathAddRequest[] { new("thin", At(1, 4)) }),
                $"{track}: Mixer uses the actual rendered 10px ribbon, not its note width or a proximity radius");

            Install(Straight("free", V2NoteType.Hold, At(5, 4), At(13, 8), 1), grid: 4);
            stage.CurrentBar = 9d / 8;
            Click(11d / 8, 2.5, now: 9d / 8);
            using var zDown = new InputEventKey { Keycode = Key.Z, Pressed = true };
            using var zUp = new InputEventKey { Keycode = Key.Z };
            Input.ParseInputEvent(zDown); Input.FlushBufferedEvents();
            try { Click(11d / 8, 2.5, now: 9d / 8); }
            finally { Input.ParseInputEvent(zUp); Input.FlushBufferedEvents(); }
            Require(added.SequenceEqual(new StagePathAddRequest[] { new("free", At(3, 2)), new("free", At(11, 8)) }),
                $"{track}: same pointer resolves to 1+1/2 normally and exact 1+3/8 with Z");

            Install(Straight("overscan", V2NoteType.Hold, At(1, 8), At(3, 8), 30));
            var inBounds = Point(track, .25, 2.5);
            var outsideClip = track == EditorTrack.Center ? new Vector2(-1, inBounds.Y) : new Vector2(inBounds.X, -1);
            DoubleClick(stage, outsideClip);
            Require(added.Count == 0, $"{track}: no hit in the unshown part of an overscan polygon");
        }
        finally { stage.PathAddRequested -= added.Add; }
    }

    private static void VerifyNarrowTap(EditorStagePreview stage, V2Chart template, EditorTrack track)
    {
        var tap = new V2BasicNote { Id = "narrow-tap", Type = V2NoteType.Tap, Time = At(1, 4), Center = 2.5, Width = .02 };
        stage.SetChart(Adapt(template, track, tap));
        stage.SetAuthoring("SELECT", V2NoteType.Tap, track, tap.Width, 16);
        var moves = new List<StageNoteMoveRequest>();
        var resizes = new List<StageNoteResizeRequest>();
        stage.NoteMoveRequested += moves.Add;
        stage.NoteResizeRequested += resizes.Add;
        void Drag(Vector2 from, Vector2 to)
        {
            using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from };
            using var motion = new InputEventMouseMotion { Position = to };
            using var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = to };
            stage.HandlePointerInput(press); stage.HandlePointerInput(motion); stage.HandlePointerInput(release);
        }
        try
        {
            var point = Point(track, .25, tap.Center);
            var future = Point(track, .375, tap.Center);
            Drag(point, future);
            Drag(point + Cross(track, 2), future + Cross(track, 2));
            Require(moves.Count == 2 && moves.All(move => move.NoteId == tap.Id && move.StartBar == .25 &&
                move.EndBar == .375 && move.StartCenter == move.EndCenter) && resizes.Count == 0,
                $"{track}: center and interior time drag issue moves, not minimum-width resizes");
            var startEdge = point + (track == EditorTrack.Center ? Vector2.Left : Vector2.Down) * 6;
            var endEdge = point - (startEdge - point);
            Drag(startEdge, startEdge + (startEdge - point) * 4);
            Drag(endEdge, endEdge + (endEdge - point) * 4);
            Require(moves.Count == 2 && resizes.Count == 2 && resizes[0].MoveStartEdge && !resizes[1].MoveStartEdge,
                $"{track}: both actual 12px body edges remain resize handles");
        }
        finally { stage.NoteMoveRequested -= moves.Add; stage.NoteResizeRequested -= resizes.Add; }
    }

    internal static void VerifyPlaybackPath(Node host)
    {
        const EditorTrack track = EditorTrack.Center;
        var template = new V2Chart
        {
            ChartId = "path-auto", AudioOffsetSec = 0, Bpms = [new(ExactBarTime.Zero, 120)],
            ScrollSpeeds = [new() { Time = ExactBarTime.Zero, Value = .5, CurveToNext = V2ScrollCurve.Hold },
                new() { Time = At(1, 4), Value = 2 }],
            NotesLeft = [], NotesCenter = [], NotesRight = [],
        };
        var path = Straight("playing", V2NoteType.Hold, At(1, 4), At(3, 8), 1);
        var stage = new EditorStagePreview { Size = new Vector2(1920, 1080) };
        host.AddChild(stage);
        try
        {
            stage.SetChart(Adapt(template, track, path));
            stage.SetAuthoring("PATH", path.Type, track, path.Width, 32);
            stage.CurrentBar = 3d / 16;
            stage.SetPlaying(true);
            var added = new List<StagePathAddRequest>();
            stage.PathAddRequested += added.Add;
            DoubleClick(stage, Point(track, 5d / 16, 2.5, now: 3d / 16, speed: 2));
            DoubleClick(stage, Point(track, 5d / 16, 2.5, now: 3d / 16, speed: .5));
            Require(added.SequenceEqual(new StagePathAddRequest[] { new("playing", At(5, 16)) }),
                "active Auto face follows the current Scroll rate, not the hidden static polygon");
        }
        finally { stage.Free(); }
        GD.Print("PASS PATH picks live Auto ribbon under a different Scroll projection");
    }

    private static void DoubleClick(EditorStagePreview stage, Vector2 point)
    {
        using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, DoubleClick = true, Pressed = true, Position = point };
        using var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = point };
        stage.HandlePointerInput(press); stage.HandlePointerInput(release);
    }

    private static V2RuntimeAdapterResult Adapt(V2Chart template, EditorTrack track, V2Note note) =>
        V2RuntimeAdapter.Adapt(template with
        {
            NotesLeft = track == EditorTrack.Left ? [note] : [],
            NotesCenter = track == EditorTrack.Center ? [note] : [],
            NotesRight = track == EditorTrack.Right ? [note] : [],
        }, requireMainJudgement: false);

    private static V2PathNote Straight(string id, V2NoteType type, ExactBarTime head, ExactBarTime tail, double width) => new()
    {
        Id = id, Type = type, Time = head, Center = 2.5, Width = width,
        Nodes = [PathNode(id + "-tail", type, tail, 2.5, width)],
    };

    private static V2PathNode PathNode(string id, V2NoteType type, ExactBarTime time, double center, double width) => new()
    {
        Id = id, Time = time, Center = center, Width = width,
        Judge = type == V2NoteType.Hold ? true : null, JudgeWasExplicit = type == V2NoteType.Hold,
    };

    private static Vector2 Point(EditorTrack track, double bar, double center, double now = 0, double speed = 1)
    {
        var p = GameplayStageGeometry.PositionAt(EditorStagePlacement.ToRuntimeTrack(track), center,
            (float)((bar - now) * 2 * speed * GameplayStageGeometry.BaseFallSpeedPx));
        return new(p.X, p.Y + 40);
    }

    private static Vector2 Cross(EditorTrack track, float pixels) => track == EditorTrack.Center
        ? new Vector2(pixels, 0) : new Vector2(0, pixels);

    private static ExactBarTime At(int numerator, int denominator) => ExactBarTime.FromFraction(numerator, denominator);
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Stage body gesture: " + message);
    }
}
