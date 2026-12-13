using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal static class StageWorkbenchVerification
{
    internal static void Run(MainWindow window, Action<string, bool> check)
    {
        var session = new StageViewSession();
        var sent = new List<(StageViewMode Mode, long Id)>();
        bool Send(StageViewMode mode, long id) { sent.Add((mode, id)); return true; }
        JsonElement Receipt(int index, StageViewMode? mode = null) => JsonSerializer.SerializeToElement(new
        { viewRequest = sent[index].Id, mode = (mode ?? sent[index].Mode).ToString() });
        session.Request(StageViewMode.Left, Send);
        session.Request(StageViewMode.Unfolded, Send);
        check("Stage views: pending and late acknowledgements cannot authorize mutations", session.Pending &&
            !session.Accept(Receipt(0)) && !session.AcceptsInput(Receipt(1)) && !session.Accept(Receipt(1, StageViewMode.Right)));
        check("Stage views: matching acknowledgement opens only the current epoch", session.Accept(Receipt(1)) &&
            !session.Pending && !session.AcceptsInput(Receipt(0)) && session.AcceptsInput(Receipt(1)));
        session.Request(StageViewMode.Right, Send, fromMenu: true);
        session.Request(StageViewMode.Unfolded, Send, fromMenu: true);
        check("Palette sweep accepts intermediate menu choices but never intermediate document edits",
            session.AcceptsMenu(Receipt(1)) && session.AcceptsMenu(Receipt(2)) && !session.AcceptsInput(Receipt(2)) &&
            !session.Accept(Receipt(2)) && session.Accept(Receipt(3)) && !session.AcceptsMenu(Receipt(2)));
        session.Disconnect();
        check("Stage views: reconnect remembers only the desired view", session.Desired == StageViewMode.Unfolded && !session.Pending);

        var stage = window.Stage;
        var cycle = stage.FindControl<Button>("CycleViewButton")!;
        var arrow = stage.FindControl<Button>("PickViewButton")!;
        void Click(Button control) => control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var selector = (MenuFlyout)arrow.Flyout!;
        var items = (MenuItem[])selector.ItemsSource!;
        var revision = window.StageRevision;
        var position = window.CurrentBar;
        var barHeight = stage.FindControl<ComboBox>("BarHeightChoice")!;
        barHeight.SelectedIndex = 6;
        check("Stage bar height is changed by its toolbar and leaves chart and clock intact", window.StageBarScaleForVerification == 2 &&
            window.StageRevision == revision && window.CurrentBar == position);
        barHeight.SelectedIndex = 3;
        var visited = new List<StageViewMode>();
        for (var i = 0; i < 5; i++) { Click(cycle); visited.Add(window.StageViewForVerification); }
        check("Stage views: the primary button cycles all five views without seeking or loading", visited.SequenceEqual(
            [StageViewMode.Right, StageViewMode.Unfolded, StageViewMode.Effects, StageViewMode.Left, StageViewMode.Center]) &&
            window.StageRevision == revision && window.CurrentBar == position);
        items[(int)StageViewMode.Unfolded].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check("Stage views: the arrow menu picks a view directly and checks it", window.StageViewForVerification == StageViewMode.Unfolded &&
            items[(int)StageViewMode.Unfolded].IsChecked && items.Count(item => item.IsChecked) == 1);

        var document = window.CurrentDocument!;
        var note = document.SelectedChart.Notes[0];
        var prior = document.ChangeVersion;
        window.SelectNoteForVerification(note.Id);
        window.StageEventForVerification("place", """{"type":0,"track":1,"bar":1,"center":2,"width":1,"tailBar":1}""");
        window.StageEventForVerification("noteResize", """{"noteId":"fixture-note","moveStartEdge":false,"edge":4}""");
        window.StageEventForVerification("key", """{"key":"Delete","ctrl":false,"shift":false,"alt":false}""");
        check("Unfolded view cannot add, resize or delete from native input", document.ChangeVersion == prior);
        var original = note.Time;
        window.StageEventForVerification("noteMove", """{"noteId":"fixture-note","noteIds":["fixture-note"],"barDelta":"1/3","centerDelta":0}""");
        check("Unfolded move commits a one-third bar exactly without resnapping", note.Time == original + ExactBarTime.FromFraction(1, 3) && document.ChangeVersion == prior + 1);
        window.ShortcutForVerification(Key.Z, KeyModifiers.Control);
        items[(int)StageViewMode.Effects].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        prior = document.ChangeVersion;
        window.StageEventForVerification("noteMove", """{"noteId":"fixture-note","noteIds":["fixture-note"],"barDelta":"1/3","centerDelta":0}""");
        check("Effects view rejects native writes without losing the selection", document.ChangeVersion == prior && window.SelectedNoteId == note.Id);
        var timeline = window.FindControl<TimelineView>("Timeline")!;
        timeline.BeginAdd(timeline.Rhythm!.Scroll, ExactBarTime.Zero);
        var eventEditor = window.GetVisualDescendants().OfType<TimelineEventEditor>().Single();
        var eventValue = eventEditor.FindControl<TextBox>("EventValue")!;
        eventValue.Text = "1.25";
        RegularEditVerification.Press(eventValue, Key.Enter);
        check("Effects workbench commits a timeline Scroll edit through the real sidebar Enter route", eventEditor.IsVisible &&
            document.ChangeVersion == prior + 1 && document.SelectedChart.ScrollSpeeds.SingleOrDefault()?.Value == 1.25);
        window.ShortcutForVerification(Key.Delete);
        check("Delete cannot fall through from timeline event selection to the underlying note", document.SelectedChart.Notes.Count == 1);
        window.ShortcutForVerification(Key.Z, KeyModifiers.Control);
        check("Timeline Scroll edit undoes in one document command", document.SelectedChart.ScrollSpeeds.Count == 0);
        items[(int)StageViewMode.Center].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.StageEventForVerification("selection", """{"ids":[]}""");
        check("Timeline host has a bounded draggable row and preserves the central stage", window.TimelineHeightForVerification is >= 96 &&
            window.FindControl<GridSplitter>("TimelineSplitter") is { ResizeDirection: GridResizeDirection.Rows });
    }
}
