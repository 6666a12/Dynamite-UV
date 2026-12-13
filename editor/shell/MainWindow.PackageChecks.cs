using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class MainWindow
{
    private async Task<EditorSaveResult?> SaveWithProgress(EditorDocument document, string directory,
        EditorMediaRemovalReview? review)
    {
        using var cancellation = new CancellationTokenSource();
        TextBlock? status = null;
        Button? cancel = null;
        var publicationState = 0; // 0 preparing, 1 non-cancelable publication, 2 canceled before publication.
        _modal.SetCloseAllowed(false);
        _modal.Show((_, _) =>
        {
            status = new TextBlock { Text = _text["Save.Progress.Preparing"], TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            cancel = new Button { Content = _text["Save.Progress.Cancel"], Classes = { "ghost" },
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
            cancel!.Click += (_, _) =>
            {
                if (Interlocked.CompareExchange(ref publicationState, 2, 0) == 0)
                {
                    cancellation.Cancel();
                    cancel!.IsEnabled = false;
                    status!.Text = _text["Save.Progress.Canceling"];
                    return;
                }
                cancel!.IsEnabled = false;
                status!.Text = _text["Save.Progress.Publishing"];
            };
            return new Border
            {
                Width = 360, Padding = new Avalonia.Thickness(20),
                Background = (Avalonia.Media.IBrush)Resources["Surface"]!,
                BorderBrush = (Avalonia.Media.IBrush)Resources["Line"]!, BorderThickness = new Avalonia.Thickness(1),
                Child = new StackPanel { Spacing = 14, Children =
                {
                    new TextBlock { Text = _text["Save.Progress.Title"], Classes = { "section" } },
                    status,
                    new ProgressBar { IsIndeterminate = true, Height = 3 },
                    cancel,
                } },
            };
        });

        void BeginPublication()
        {
            if (Interlocked.CompareExchange(ref publicationState, 1, 0) != 0)
                cancellation.Token.ThrowIfCancellationRequested();
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                cancel?.SetCurrentValue(Avalonia.Controls.Primitives.ToggleButton.IsEnabledProperty, false);
                if (status is not null) status.Text = _text["Save.Progress.Publishing"];
            });
        }

        try
        {
            return await _session.SaveAsync(directory, review, cancellation.Token, BeginPublication);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            _modal.SetCloseAllowed(true);
            _modal.Close();
        }
    }

    internal Func<EditorDiskReview, Task<DiskChoice>>? DiskPromptForVerification { get; set; }

    private async Task<EditorSaveResult?> SaveReviewed(EditorDocument document, string directory)
    {
        var review = await document.PrepareMediaRemovalReviewAsync(directory);
        if (!ReferenceEquals(document, CurrentDocument) || _curves.BlockPending()) return null;
        if (review is not null && (!await ChartAuthorImpactDialog.ConfirmPermanentRemovalAsync(_modal, review) || _curves.BlockPending())) return null;
        try { return await SaveWithProgress(document, directory, review); }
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
            if (BlockUnsubmittedReplacement()) return null;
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
