using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V3;
using DynamiteUniverse.Shared.Judge;

namespace DynamiteUniverse.Verification;

/// <summary>Native renderer and local VFS object checks; no chart playback, settings writes or image claims.</summary>
internal static class V3MotionVisualVerification
{
    internal static bool TryRun(Node2D host)
    {
        if (!OS.GetCmdlineUserArgs().Contains("--verify-v3-motion-visuals") ||
            !ChartPack.IsEditorOrInternal || OS.HasFeature("public_release")) return false;
        try
        {
            Run(host);
            GD.Print("V3_MOTION_VISUAL_VERIFY pass vfs-catalogue signed-source-clip calibrated-clock late-miss settled-fade mirror");
            host.GetTree().Quit();
        }
        catch (Exception e)
        {
            GD.PushError($"V3_MOTION_VISUAL_VERIFY failed: {e}");
            host.GetTree().Quit(1);
        }
        return true;
    }

    private static void Run(Node2D host)
    {
        const string path = "res://testdata/packs/v3-polarity-lab";
        Require(ChartPack.Load(path) is null, "loading identical VFS bits without local provenance must reject v3");
        Require(ChartPack.LoadFromLocalScan("res://testdata/packs", "../v3-polarity-lab") is null,
            "local source cannot traverse package roots");
        var pack = ChartCatalog.ScanAll().Single(p => p.DirPath == path);
        Require(pack.IsV3 && pack.Installation is null, "local scanner enables the original v3 VFS fixture only");
        var diff = pack.ChartOf("motion-test")!;
        Require(!pack.TryLoadChart(diff, out _, ChartLoadMode.V2) && !pack.TryLoadChart(diff, out _, ChartLoadMode.LegacyDirect),
            "explicit v3 cannot be parsed through v2-only or legacy-direct loading");
        var loaded = pack.LoadChart(diff);
        Require(loaded.TryGetScoreIdentity(out var identity) && identity.RulesetId.Contains("3", StringComparison.Ordinal),
            "v3 has a strict, independent score identity");
        var chart = loaded.RuntimeChart;
        Require(V3MotionMap.For(chart.V2Metadata) is not null, "fixture must resolve the native v3 projection");
        var notes = chart.AllNotes.OrderBy(note => note.Second).ThenBy(note => note.Id).ToArray();
        var byId = notes.ToDictionary(note => note.Id);
        var ids = chart.V2Metadata!.RuntimeIdsBySourceId;
        var plan = JudgePlan.Build(chart, JudgeSettings.ForPreset(loaded.Preset));
        var peaks = VisualPoolPlanning.Analyze(plan.Units, notes, plan.Sustains.Values);
        var folder = new Node2D();
        host.AddChild(folder);
        var renderer = new GameplayNoteRenderer(folder, chart,
            new GameSettings { TimingOffsetMs = 350, MirrorEnabled = true, HitResidualMs = 0 },
            loaded.SyncAccentRuntimeIds, notes, byId, new Dictionary<int, double>(), plan.Sustains, peaks, _ => null);
        renderer.SetFallSpeed(.5);
        Require(Math.Abs(renderer.CurrentBarAt(4) - 2) < 1e-12, "v3 must not subtract the simulated 350ms input calibration a second time");

        var hold = ids["signed-hold"];
        var forward = ids["local-forward"];
        var reverse = ids["local-reverse"];
        void HoldSpan(double firstSource, double length)
        {
            var first = double.PositiveInfinity;
            var furthest = 0f;
            renderer.VisitVisibleV3SustainFaces((from, to, polygon, start, end) =>
            {
                if (from.V2Metadata?.ParentSourceId != "signed-hold") return false;
                Require(end > start && start >= firstSource - 1e-9, "Hold only draws its remaining source path");
                first = Math.Min(first, start);
                foreach (var point in polygon)
                {
                    var distance = GameplayStageGeometry.CenterLineY - point.Y;
                    Require(distance >= -.05f, "Hold stays on the visible side of the rail");
                    furthest = Math.Max(furthest, distance);
                }
                return false;
            });
            Require(length == 0 ? double.IsPositiveInfinity(first) :
                Math.Abs(first - firstSource) < 1e-8 &&
                Math.Abs(furthest - length * GameplayStageGeometry.BaseFallSpeedPx * .5) < .05,
                $"Hold starts at {firstSource}s and extends {length} integral units without folding");
        }
        Draw(3.995);
        var preHead = renderer.FindBody(hold);
        Require(preHead is { IsResolved: false, IsMissFalling: false } &&
            preHead.Position.Y > GameplayStageGeometry.CenterLineY,
            "reverse Hold head is behind the line without entering Miss state");
        Require(renderer.VisibleBodyBounds(preHead!) is { } trimmed &&
            trimmed.End.Y <= GameplayStageGeometry.CenterLineY + .05f, "body hit bounds use the drawn half-plane");
        Draw(4);
        Require(preHead!.Position.Y == GameplayStageGeometry.CenterLineY, "head reaches the line on its chart beat");
        HoldSpan(4, 1);
        Draw(4.5);
        HoldSpan(4.5, 1.5);
        Draw(5);
        HoldSpan(5, 2);
        Draw(5.25);
        HoldSpan(5.25, 1.75);
        Draw(7);
        HoldSpan(7, 0);

        Draw(12.995);
        var before = renderer.FindBody(reverse);
        Require(before is { IsResolved: false, IsMissFalling: false } &&
            before.Position.X < GameplayStageGeometry.LeftLineX &&
            renderer.FindBody(forward)?.Position.X < GameplayStageGeometry.RightLineX,
            "same-beat local plus/minus approach opposite directions under mirror");
        Draw(13.0125);
        var late = renderer.FindBody(reverse);
        Require(ReferenceEquals(before, late) && late is { IsResolved: false, IsMissFalling: false } &&
            late.Position.X > GameplayStageGeometry.LeftLineX,
            "unsettled reverse Note may appear after its target beat inside the late window");
        renderer.ResolveNoteView(reverse, ScoreCategory.Tap, JudgeGrade.Miss, false, HitTiming.Late, 13.0125);
        Require(late!.IsResolved && !late.IsMissFalling, "settlement, not sign, starts the visual Miss state");
        Draw(13.25, .24);
        Require(renderer.FindBody(reverse) is null, "settled Miss retires after fade");
        Draw(13.3);
        Require(renderer.FindBody(reverse) is null, "settled Note never reappears");
        folder.QueueFree();

        void Draw(double time, double delta = 0)
        {
            var bar = renderer.CurrentBarAt(time);
            renderer.SpawnNotes(time, bar);
            renderer.UpdateViews(time, bar, delta);
        }
    }

    private static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
}
