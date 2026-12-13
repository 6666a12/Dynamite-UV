using Avalonia.Controls;
using Avalonia.Interactivity;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

internal static class StageViewsDesktopVerification
{
    internal static async Task Run(MainWindow window, Action<string> report, Func<string, Task> capture, Func<Task> pressDown)
    {
        var service = window.StageServiceForVerification;
        // This entry runs against the smoke runner's generated package.
        foreach (var (mode, track) in new[] { (StageViewMode.Left, 0), (StageViewMode.Center, 1), (StageViewMode.Right, 2) })
        {
            window.SetStageViewForVerification(mode);
            await service.AudioSnapshotAsync();
            for (var frame = 0; frame < 30 && window.StageViewPendingForVerification; frame++) await Task.Delay(30);
            foreach (var (type, bar, center, tail) in new[] { (0, 2d, 2.5, 2d), (1, 2.5, 3.5, 2.5), (2, 3d, 2.5, 3d), (3, 3.5, 1.5, 4.75), (5, 4.5, 4d, 4.5) })
                window.StageEventForVerification("place", System.Text.Json.JsonSerializer.Serialize(new
                { type, track, bar, center, width = .8, tailBar = tail }));
            foreach (var (bar, center) in new[] { (1.75, track == 1 ? -1d : -2d), (2.25, track == 1 ? 6d : 7.3) })
                window.StageEventForVerification("place", System.Text.Json.JsonSerializer.Serialize(new
                { type = 0, track, bar, center, width = .8, tailBar = bar }));
        }
        window.SetStageViewForVerification(StageViewMode.Center);
        await service.AudioSnapshotAsync();
        for (var frame = 0; frame < 30 && window.StageViewPendingForVerification; frame++) await Task.Delay(30);
        var host = window.Stage.Host;
        var before = host.Diagnostics();
        var revision = window.StageRevision;
        var pid = window.StageProcessId;
        var document = window.CurrentDocument!;
        var chartVersion = document.ChangeVersion;
        var cycle = window.Stage.FindControl<Button>("CycleViewButton")!;
        var arrow = window.Stage.FindControl<Button>("PickViewButton")!;
        var flyout = (MenuFlyout)arrow.Flyout!;
        var items = (MenuItem[])flyout.ItemsSource!;

        async Task Select(StageViewMode expected, Action invoke)
        {
            invoke();
            await service.AudioSnapshotAsync(); // Queue barrier: stageView must appear before the snapshot.
            for (var frame = 0; frame < 30 && window.StageViewPendingForVerification; frame++) await Task.Delay(30);
            Require(window.StageViewForVerification == expected && !window.StageViewPendingForVerification &&
                items[(int)expected].IsChecked && items.Count(i => i.IsChecked) == 1,
                $"the native stage did not acknowledge {expected}");
            Require(host.Diagnostics().Child == before.Child && window.StageProcessId == pid &&
                window.StageRevision == revision && document.ChangeVersion == chartVersion,
                "changing only the view replaced or edited the chart or native window");
        }

        window.SeekForVerification(1.5);
        var initial = await service.AudioSnapshotAsync();
        await capture("01-center.png");
        foreach (var (mode, name) in new[]
        {
            (StageViewMode.Right, "02-right"), (StageViewMode.Unfolded, "03-unfolded"),
            (StageViewMode.Effects, "04-effects"), (StageViewMode.Left, "05-left"),
        })
        {
            await Select(mode, () => cycle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            await capture(name + ".png");
        }
        flyout.ShowAt(arrow);
        await Task.Delay(140);
        await capture("06-view-menu.png");
        await Select(StageViewMode.Center, () => items[(int)StageViewMode.Center].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
        flyout.Hide();
        var final = await service.AudioSnapshotAsync();
        Require(initial.Second == final.Second && initial.Loads == final.Loads && initial.Restarts == final.Restarts,
            "cycling or choosing directly moved the paused clock or restarted the recording");
        report("PASS five acknowledged stage views and direct choice preserve HWND, chart, clock and audio");
        var heightChoice = window.Stage.FindControl<ComboBox>("BarHeightChoice")!;
        heightChoice.IsDropDownOpen = true;
        await Task.Delay(160);
        await capture("09-bar-height-menu.png");
        heightChoice.SelectedIndex = 6;
        heightChoice.IsDropDownOpen = false;
        await service.AudioSnapshotAsync();
        Require(window.StageBarScaleForVerification == 2 && document.ChangeVersion == chartVersion && window.StageRevision == revision,
            "bar height control did not preserve the active chart");
        await capture("10-bar-height-200.png");
        heightChoice.SelectedIndex = 3;
        var afterHeight = await service.AudioSnapshotAsync();
        Require(afterHeight.Second == final.Second && afterHeight.Loads == final.Loads && afterHeight.Restarts == final.Restarts && host.Diagnostics().Child == before.Child,
            "bar height changes restarted the recording or native stage");
        report("PASS bar-height dropdown changes authored projection and preserves chart, clock and HWND");

        await Select(StageViewMode.Left, () => window.SetStageViewForVerification(StageViewMode.Left));
        heightChoice.SelectedIndex = 6;
        foreach (var (level, name) in new[] { (1, "11-left-guides-dim.png"), (2, "12-left-guides-bright.png"), (0, "13-left-guides-off.png") })
        {
            await pressDown();
            await service.AudioSnapshotAsync();
            Require(window.GuideLevelForVerification(Avalonia.Input.Key.Left) == level &&
                window.GuideLevelForVerification(Avalonia.Input.Key.Down) == 0,
                $"Down must cycle the visible left guide to {level}; left={window.GuideLevelForVerification(Avalonia.Input.Key.Left)}, center={window.GuideLevelForVerification(Avalonia.Input.Key.Down)}, input={window.LastStageInput}");
            await capture(name);
        }
        heightChoice.SelectedIndex = 3;
        await Select(StageViewMode.Center, () => window.SetStageViewForVerification(StageViewMode.Center));
        report("PASS Down cycles the visible left guide at 200% bar height");

        window.SetTimelineHeightForVerification(96);
        await Task.Delay(170);
        var compact = host.Bounds.Height;
        await capture("07-timeline-compact.png");
        window.SetTimelineHeightForVerification(228);
        await Task.Delay(170);
        Require(host.Bounds.Height < compact - 100 && host.Diagnostics().Embedded,
            "resizing the timeline did not reserve the expected native stage space");
        await capture("08-timeline-expanded.png");
        window.ShortcutForVerification(Avalonia.Input.Key.F, Avalonia.Input.KeyModifiers.Control | Avalonia.Input.KeyModifiers.Shift);
        await Task.Delay(350);
        var floating = host.Diagnostics();
        Require(floating.Embedded && floating.Parent != before.Parent && floating.Child == before.Child,
            "floating did not reparent the same Godot HWND");
        window.ShortcutForVerification(Avalonia.Input.Key.D, Avalonia.Input.KeyModifiers.Control | Avalonia.Input.KeyModifiers.Shift);
        await Task.Delay(350);
        Require(host.Diagnostics().Embedded && host.Diagnostics().Parent == before.Parent &&
            window.StageViewForVerification == StageViewMode.Center,
            "redocking lost the retained view or reused the wrong parent HWND");
        report("PASS compact/expanded timeline and float/dock preserve the stage and mode");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
