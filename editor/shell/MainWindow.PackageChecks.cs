using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class MainWindow
{
    internal Func<EditorDiskReview, Task<DiskChoice>>? DiskPromptForVerification { get; set; }

    private async Task<EditorSaveResult?> SaveReviewed(EditorDocument document, string directory)
    {
        var review = await document.PrepareMediaRemovalReviewAsync(directory);
        if (!ReferenceEquals(document, CurrentDocument) || _curves.BlockPending()) return null;
        if (review is not null && (!await ChartAuthorImpactDialog.ConfirmPermanentRemovalAsync(_modal, review) || _curves.BlockPending())) return null;
        try { return await _session.SaveAsync(directory, review); }
        catch (EditorDiskChangedException change)
        {
            var choice = await (DiskPromptForVerification?.Invoke(change.Review) ?? SaveConflictDialog.Show(_modal, _text, change.Review));
            if (choice == DiskChoice.Cancel || _curves.BlockPending()) return null;
            if (choice is DiskChoice.SaveCopy or DiskChoice.Overwrite)
            {
                var copy = choice == DiskChoice.SaveCopy;
                var target = copy ? await PickFolder("File.SaveAs") : directory;
                if (target is null || _curves.BlockPending()) return null;
                CheckRecoveryPackagePath(target);
                EditorSaveResult? result = null;
                await _curves.ReplaceDocument(async () =>
                {
                    result = await _session.PublishReviewedAsync(change.Review, target,
                        copy ? EditorReviewedSave.SaveCopy : EditorReviewedSave.Overwrite, _curves.ConfirmVersion);
                });
                return result; // SavePackage refreshes only after a successful write.
            }
            var mode = choice == DiskChoice.Reload ? EditorConflictResolution.ReloadDisk : EditorConflictResolution.Merge;
            await _curves.ReplaceDocument(() => _session.ResolveDiskReviewAsync(change.Review, mode));
            var message = _text[choice == DiskChoice.Merge ? "Conflict.Merged" : "Conflict.Reloaded"];
            if (_documentRecovery?.Fence() == false) message += " · " + _text["Conflict.PreviousRecovery"];
            RefreshDocument();
            Report(message);
            return null;
        }
    }

    private async void CheckPlayabilityClicked(object? sender, RoutedEventArgs e) => await CheckPlayability();
    internal async Task CheckPlayability()
    {
        if (_ioBusy || _modal.IsOpen || CurrentDocument is not { } doc || _curves.BlockPending()) return;
        _ioBusy = true;
        try
        {
            var result = await _session.CheckPlayabilityAsync();
            if (CurrentDocument != doc || result.Version != doc.ChangeVersion || _curves.HasDraft)
            { Report(_text["Validate.Outdated"]); return; }
            if (result.Passed) { Report(_text["Validate.Pass"]); return; }
            var message = string.Join("\n", result.Diagnostics.Select(d => $"{d.SourceName} {d.JsonPointer} · {d.Reason}"));
            Report(_text.Format("Validate.Failed", result.Diagnostics.Count));
            _modal.Show((ct, close) =>
            {
                var back = new Button { Content = _text["Validate.Close"] }; back.Click += (_, _) => close();
                return new StackPanel { Spacing = 10, Children = {
                    new TextBlock { Text = _text["File.ValidatePlay"], Classes = { "section" } },
                    new ScrollViewer { MaxHeight = 300, Content = new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap } }, back } };
            });
        }
        catch (Exception ex) { Report(_text.Format("Message.FileError", ex.Message)); }
        finally { _ioBusy = false; }
    }
}
