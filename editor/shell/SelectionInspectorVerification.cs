using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal static class SelectionInspectorVerification
{
    public static void Run(MainWindow window, Action<string, bool> check)
    {
        var doc = window.CurrentDocument!;
        DynamiteUniverse.ChartEditor.Core.EditableNote Note(string id) => doc.SelectedChart.Notes.Single(n => n.Id == id);
        var ids = doc.SelectedChart.Notes.Select(n => n.Id).ToArray();
        window.SelectNotesForVerification(ids);
        var inspector = window.GetVisualDescendants().OfType<InspectorView>().Single();
        var analyses = inspector.SpatialAnalyses;
        var source = inspector.FindControl<ComboBox>("ObjectChoice")!.ItemsSource;
        window.SelectNoteForVerification(ids[0]);
        window.SelectNotesForVerification(ids);
        check("Selection reuses unchanged spatial reports and locator entries", inspector.SpatialAnalyses == analyses &&
            ReferenceEquals(source, inspector.FindControl<ComboBox>("ObjectChoice")!.ItemsSource));
        var panel = window.GetVisualDescendants().OfType<SelectionInspectorView>().Single();
        T C<T>(string name) where T : Control => panel.FindControl<T>(name)!;
        void Enter(string name) => RegularEditVerification.Press(C<Control>(name));
        var initial = doc.ChangeVersion;
        Enter("TimeInput"); Enter("WidthInput");
        var old = ids.Select(id => Note(id).Time).ToArray();
        check("Multi Inspector visible and quiet", panel.IsVisible && doc.ChangeVersion == initial);
        C<TextBox>("TimeInput").Text = "+1/3";
        Enter("TimeInput");
        check("Multi Inspector applies exact transform", ids.Select((id, i) => Note(id).Time == old[i] + ExactBarTime.FromFraction(1, 3)).All(v => v) && window.SelectedNoteIds.Count == ids.Length);
        window.ShortcutForVerification(Key.Z, KeyModifiers.Control);
        C<TextBox>("TimeInput").Text = "-100";
        Enter("TimeInput");
        check("Invalid batch retains draft and reports error", C<TextBlock>("TransformError").IsVisible && C<TextBox>("TimeInput").Text == "-100" && Note(ids[0]).Time == old[0]);
        RegularEditVerification.Press(C<TextBox>("TimeInput"), Key.Escape);
        var width = Note(ids[0]).Width;
        C<TextBox>("WidthInput").Text = "1.25";
        Enter("WidthInput");
        check("Multi Inspector changes width only", ids.All(id => Note(id).Width == 1.25) && Note(ids[0]).Time == old[0]);
        window.ShortcutForVerification(Key.Z, KeyModifiers.Control);
        check("Multi property edit is one undo", Note(ids[0]).Width == width);
        C<TextBox>("WidthInput").Text = "7";
        window.SelectNoteForVerification(ids[0]);
        window.SelectNotesForVerification(ids);
        check("Selection change discards old drafts", C<TextBox>("WidthInput").Text != "7");
        var secondWidth = Note(ids[1]).Width;
        Note(ids[1]).Width = secondWidth + .5;
        analyses = inspector.SpatialAnalyses;
        window.SelectNotesForVerification(ids);
        check("Same-ID width change invalidates only the edited spatial report", inspector.SpatialAnalyses == analyses + 1);
        check("Mixed widths show empty watermark", C<TextBox>("WidthInput").Text == "");
        var oldTrack = Note(ids[0]).Track;
        C<ComboBox>("BatchTrack").SelectedIndex = ((int)oldTrack + 1) % 3 + 1;
        Enter("WidthInput");
        check("Track edit leaves mixed widths untouched", Note(ids[0]).Width == width && Note(ids[1]).Width == secondWidth + .5);
        window.ShortcutForVerification(Key.Z, KeyModifiers.Control);
        Note(ids[1]).Width = secondWidth;
        window.SelectNotesForVerification(ids);
    }
}
