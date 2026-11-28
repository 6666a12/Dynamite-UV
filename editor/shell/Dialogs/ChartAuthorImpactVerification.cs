using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Exercise the actual File menu → settings/owned review windows → Save pipeline. The only
/// substitutions are the headless platform, a synthetic package and an intentionally absent stage process.</summary>
internal static class ChartAuthorImpactVerification
{
    internal static async Task Run(string root, Action<string, bool> check)
    {
        const string slot = "audio/second.wav";
        var pack = Path.Combine(root, "pack");
        Verification.CreatePackage(pack);
        var seed = new EditorDocumentSession(); var original = seed.Open(pack);
        original.Execute(new CopyChartCommand("main", "second", "charts/second.json"));
        var alt = Path.Combine(root, "alternate.wav");
        var wav = File.ReadAllBytes(Path.Combine(root, "fixture.wav")); wav[^1] ^= 8; File.WriteAllBytes(alt, wav);
        original.Execute(new ReplaceChartResourceCommand("second", false, false, slot, alt)); seed.Save(pack);
        File.Delete(alt);
        var board = Directory.CreateDirectory(Path.Combine(pack, "storyboard")).FullName;
        var script = Path.Combine(board, "shared.uvsb"); File.WriteAllText(script, "storyboard 0\n");
        var index = Path.Combine(board, "index.json"); File.WriteAllText(index, "{ \"version\" : 0, \"charts\": { \"second\":\"shared.uvsb\", \"main\":\"shared.uvsb\" } }\n");
        var asset = Path.Combine(pack, slot); var hash = Convert.ToHexString(SHA256.HashData(wav));
        var text = WorkbenchLocalizer.Shared;
        var window = new MainWindow(Path.Combine(root, "preferences"), () => { });
        try
        {
            window.Show(); await window.OpenPackageForVerification(pack);
            window.StageEventForVerification("ready", "{\"hwnd\":0}"); window.SelectChartForVerification("second");
            var doc = window.CurrentDocument!;
            var fileMenu = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, text["Menu.File"]));
            void Menu(string key) => ((MenuFlyout)fileMenu.Flyout!).Items.OfType<MenuItem>().Single(i => Equals(i.Header, text[key]))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            static string Content(Window dialog) => string.Join("\n", dialog.GetVisualDescendants().OfType<TextBlock>().Select(c => c.Text));
            async Task<Window> Dialog(Func<Window, bool> predicate)
            {
                for (var attempt = 0; attempt < 200; attempt++)
                {
                    Dispatcher.UIThread.RunJobs();
                    if (window.OwnedWindows.FirstOrDefault(w => w.IsVisible && predicate(w)) is { } dialog)
                    { dialog.UpdateLayout(); return dialog; }
                    await Task.Delay(10);
                }
                throw new TimeoutException("Missing expected author review dialog. " + window.StatusMessage);
            }
            Task<Window> Titled(string key) => Dialog(w => w.Title == text[key]);
            async Task<Window> DeleteReview() { Menu("File.DeleteChart"); return await Titled("Author.DeleteTitle"); }
            void Press(Window dialog, string key)
            {
                var button = dialog.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, text[key]));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
            }
            async Task<Window> RenameReview()
            {
                Menu("File.Settings"); var settings = await Dialog(w => w is PackageSettingsDialog);
                settings.FindControl<TextBox>("ChartIdValue")!.Text = "renamed";
                settings.FindControl<TextBox>("ChartFileValue")!.Text = "charts/renamed.json";
                Press(settings, "Settings.Apply"); return await Titled("Author.BindingTitle");
            }
            CheckBox? OptIn(Window dialog) => dialog.GetVisualDescendants().OfType<CheckBox>()
                .SingleOrDefault(c => Equals(c.Content, text["Author.RequestRemoval"]));
            void Undo() { window.ShortcutForVerification(Key.Z, KeyModifiers.Control); Dispatcher.UIThread.RunJobs(); }

            var before = Stamp(pack); var version = doc.ChangeVersion;
            var rename = await RenameReview(); var info = Content(rename);
            check("E8 settings shows old/new IDs, exact script and its other chart before applying", info.Contains("second") && info.Contains("renamed") &&
                info.Contains("storyboard/shared.uvsb") && info.Contains("main") && doc.SelectedChartId == "second" && doc.ChangeVersion == version);
            Press(rename, "Create.Cancel");
            check("E8 cancel leaves chart, binding, undo stack and disk unchanged", doc.ChangeVersion == version && !doc.CanUndo && !doc.IsDirty && before.SequenceEqual(Stamp(pack)));
            rename = await RenameReview(); Press(rename, "Author.Apply");
            check("E8 confirmation moves the binding in memory only", doc.SelectedChartId == "renamed" && doc.CaptureStoryboardEdit() is not null && before.SequenceEqual(Stamp(pack)));
            await window.SavePackageForVerification();
            check("E8 reviewed settings reach disk through ordinary Save", StoryboardAttachmentIndex.Decode(File.ReadAllBytes(index))["renamed"] == "shared.uvsb");
            Undo(); await window.SavePackageForVerification();
            Menu("File.CopyChart"); var copy = await Titled("Author.BindingTitle");
            check("E8 copying a bound chart discloses that the new ID has no binding", Content(copy).Contains("second-copy") && Content(copy).Contains("storyboard/shared.uvsb"));
            version = doc.ChangeVersion; Press(copy, "Create.Cancel");
            check("E8 copy review can be cancelled without creating the chart", doc.ChangeVersion == version && doc.Charts.Count == 2);

            window.SelectChartForVerification("main"); var unowned = await DeleteReview();
            check("E2 first review cannot request the package default or a shared recording", OptIn(unowned) is null && Content(unowned).Contains(text["Author.KeepAll"]));
            Press(unowned, "Create.Cancel"); window.SelectChartForVerification("second");
            before = Stamp(pack); version = doc.ChangeVersion;
            var first = await DeleteReview();
            check("E2 first review defaults to keeping the explicitly listed exclusive recording and shows the binding effect", OptIn(first)?.IsChecked == false &&
                Content(first).Contains(slot) && Content(first).Contains("shared.uvsb") && Content(first).Contains("main"));
            Press(first, "Create.Cancel");
            check("E2 cancelling the first review does not remove a chart or write any package file", version == doc.ChangeVersion && doc.Charts.Count == 2 && before.SequenceEqual(Stamp(pack)));
            first = await DeleteReview(); Press(first, "Author.ApplyDelete"); await window.SavePackageForVerification();
            check("E2 unchecked confirmation keeps the recording after Save; Undo remains available", !doc.HasRequestedMediaRemovals && doc.Charts.Count == 1 &&
                doc.CanUndo && File.ReadAllBytes(asset).SequenceEqual(wav));
            Undo(); await window.SavePackageForVerification();
            check("E2 real Undo and Save restore both chart and shared binding", doc.SelectedChartId == "second" &&
                StoryboardAttachmentIndex.Decode(File.ReadAllBytes(index))["second"] == "shared.uvsb");

            before = Stamp(pack); first = await DeleteReview(); var option = OptIn(first)!;
            var p = option.TranslatePoint(new Point(12, option.Bounds.Height / 2), first)!.Value;
            first.MouseDown(p, MouseButton.Left); first.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs();
            check("E2 real checkbox click requests permanent removal", option.IsChecked == true);
            Press(first, "Author.ApplyDelete");
            check("E2 first approval only changes the document graph", doc.HasRequestedMediaRemovals && doc.IsDirty && before.SequenceEqual(Stamp(pack)));
            var save = window.SavePackageForVerification(); var final = await Titled("Author.PermanentTitle");
            info = Content(final);
            check("E2 final review shows destination, exact path, byte length, full content hash and reference check", info.Contains(pack) && info.Contains(slot) &&
                info.Contains(text.Format("Author.Length", wav.Length)) && info.Contains(hash) && info.Contains(text.Format("Author.VerifiedFiles", doc.ChangeVersion)) && before.SequenceEqual(Stamp(pack)));
            Press(final, "Create.Cancel"); await save;
            check("E2 cancelling final Save preserves file bytes and timestamps, request, dirty state and undo", before.SequenceEqual(Stamp(pack)) &&
                doc.HasRequestedMediaRemovals && doc.IsDirty && doc.CanUndo);
            save = window.SavePackageForVerification(); final = await Titled("Author.PermanentTitle"); Press(final, "Author.DeleteAndSave"); await save;
            var bindings = StoryboardAttachmentIndex.Decode(File.ReadAllBytes(index));
            check("E2 final approval removes only the reviewed recording and leaves the shared script usable", !File.Exists(asset) && File.Exists(Path.Combine(pack, doc.Audio!)) &&
                File.ReadAllText(script) == "storyboard 0\n" && bindings["main"] == "shared.uvsb" && !bindings.ContainsKey("second"));
            version = doc.ChangeVersion; Undo();
            check("E2 approved Save fences pre-deletion history", !doc.IsDirty && !doc.CanUndo && !doc.HasRequestedMediaRemovals && doc.ChangeVersion == version && doc.Charts.Count == 1);
            window.SelectNoteForVerification(doc.SelectedChart.Notes[0].Id); window.ApplySpeedForVerification(1.7); Undo();
            check("E2 later ordinary edits can still be undone", doc.ChangeVersion > version && !doc.IsDirty && !doc.CanUndo);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close(); Dispatcher.UIThread.RunJobs();
            window.ClosePromptForVerification = () => Task.FromResult(UnsavedCloseChoice.Discard);
            window.Close(); await window.CloseDecisionForVerification; Dispatcher.UIThread.RunJobs();
        }
    }

    private static (string Path, long WriteTime, string Hash)[] Stamp(string root) => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(path => (Path.GetRelativePath(root, path), File.GetLastWriteTimeUtc(path).Ticks,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))).ToArray();
}
