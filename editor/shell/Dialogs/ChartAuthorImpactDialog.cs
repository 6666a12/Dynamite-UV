using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Author choices only. Closing the window, Escape, and Cancel are never approval.
/// Document identity, version checks, mutation and disk I/O all remain outside the dialog.</summary>
internal static class ChartAuthorImpactDialog
{
    private static IWorkbenchLocalizer Text => WorkbenchLocalizer.Shared;

    internal static async Task<bool?> ChooseChartDeletionAsync(WorkbenchModalHost modal, EditorChartDeletion review)
    {
        var body = Text.Format("Author.DeleteChart", review.ChartId) + "\n\n" + Describe(review.Binding);
        CheckBox? request = null;
        if (review.ExclusiveAudio is { } file && !review.Binding.Blocked)
        {
            body += "\n\n" + Text.Format("Author.Exclusive", file.RelativePath, file.Length);
            request = new() { Content = Text["Author.RequestRemoval"], IsChecked = false };
        }
        else if (!review.Binding.Blocked) body += "\n\n" + Text["Author.KeepAll"];
        if (!await Show(modal, Text["Author.DeleteTitle"], body, review.Binding.Blocked ? null : Text["Author.ApplyDelete"], request)) return null;
        return request?.IsChecked == true;
    }

    internal static Task<bool> ConfirmBindingAsync(WorkbenchModalHost modal, EditorChartBindingImpact impact) =>
        Show(modal, Text["Author.BindingTitle"], Describe(impact), impact.Blocked ? null : Text["Author.Apply"]);

    internal static Task<bool> ConfirmPermanentRemovalAsync(WorkbenchModalHost modal, EditorMediaRemovalReview review)
    {
        var body = new StringBuilder(review.IsSaveAs
            ? Text.Format("Author.OmitFromCopy", review.SourceDirectory, review.DestinationDirectory)
            : Text.Format("Author.RemoveFrom", review.DestinationDirectory));
        body.Append("\n\n").Append(Text.Format("Author.VerifiedFiles", review.Version));
        foreach (var file in review.Files)
            body.Append("\n\n").Append(file.RelativePath).Append("\n").Append(Text.Format("Author.Length", file.Length))
                .Append("\nSHA-256: ").Append(file.Sha256);
        body.Append("\n\n").Append(Text["Author.HistoryBarrier"]);
        return Show(modal, Text["Author.PermanentTitle"], body.ToString(), Text[review.IsSaveAs ? "Author.OmitAndSave" : "Author.DeleteAndSave"]);
    }

    private static string Describe(EditorChartBindingImpact impact)
    {
        var script = "storyboard/" + impact.Script;
        var text = impact.Effect switch
        {
            EditorBindingEffect.NotLoaded => Text["Author.NotLoaded"] + "\n" + impact.Problem,
            EditorBindingEffect.Invalid => Text["Author.InvalidIndex"] + "\n" + impact.Problem,
            EditorBindingEffect.Conflict => Text.Format("Author.BindingConflict", impact.TargetId, script),
            EditorBindingEffect.Move => Text.Format("Author.MoveBinding", impact.ChartId, impact.TargetId, script),
            EditorBindingEffect.Remove => Text.Format("Author.RemoveBinding", impact.ChartId, script),
            EditorBindingEffect.LeaveCopyUnbound => Text.Format("Author.CopyUnbound", impact.ChartId, script, impact.TargetId),
            _ => impact.TargetId is null ? Text.Format("Author.NoBinding", impact.ChartId) : Text.Format("Author.NoBindingRename", impact.ChartId, impact.TargetId),
        };
        if (impact.OtherBindings.Count != 0) text += "\n" + Text.Format("Author.OtherBindings", string.Join(", ", impact.OtherBindings));
        return text;
    }

    private static async Task<bool> Show(WorkbenchModalHost modal, string title, string body, string? apply, CheckBox? option = null)
    {
        var window = new Window { Title = title, Width = 650, MinWidth = 440, SizeToContent = SizeToContent.Height,
            CanResize = true, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Spacing = 16, Margin = new Thickness(22) };
        panel.Children.Add(new ScrollViewer { MaxHeight = 340, Content = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap } });
        if (option is not null) panel.Children.Add(option);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
        var accepted = false;
        var cancel = new Button { Content = Text["Create.Cancel"], IsCancel = true };
        cancel.Click += (_, _) => window.Close();
        buttons.Children.Add(cancel);
        if (apply is not null)
        {
            var accept = new Button { Content = apply };
            accept.Click += (_, _) => { accepted = true; window.Close(); };
            buttons.Children.Add(accept);
        }
        panel.Children.Add(buttons); window.Content = panel;
        window.Opened += (_, _) => cancel.Focus();
        await modal.ShowDialog(window);
        return accepted;
    }
}
