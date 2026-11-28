using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

internal enum DiskChoice { Cancel, Merge, Overwrite, SaveCopy, Reload }

internal static class SaveConflictDialog
{
    internal static Task<DiskChoice> Show(WorkbenchModalHost modal, IWorkbenchLocalizer text, EditorDiskReview review)
    {
        var result = new TaskCompletionSource<DiskChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        modal.Show((lifetime, close) =>
        {
            var actions = new WrapPanel { Orientation = Orientation.Horizontal };
            var paths = new TextBlock { Text = string.Join("\n", review.ChangedPaths), TextWrapping = TextWrapping.Wrap };
            foreach (var (choice, key) in new[] { (DiskChoice.Cancel, "Create.Cancel"), (DiskChoice.Merge, "Conflict.Merge"),
                         (DiskChoice.SaveCopy, "Conflict.SaveCopy"), (DiskChoice.Reload, "Conflict.Reload"), (DiskChoice.Overwrite, "Conflict.Overwrite") })
            {
                var button = new Button { Name = "DiskChoice" + choice, Content = text[key], Margin = new Avalonia.Thickness(3) };
                button.Click += (_, _) => { result.TrySetResult(choice); close(); };
                actions.Children.Add(button);
            }
            lifetime.Register(() => result.TrySetResult(DiskChoice.Cancel));
            return new StackPanel { Spacing = 12, Children = {
                new TextBlock { Text = text["Conflict.Title"], Classes = { "section" } },
                new TextBlock { Text = text["Conflict.Instructions"], TextWrapping = TextWrapping.Wrap },
                new ScrollViewer { MaxHeight = 150, Content = paths }, actions } };
        });
        return result.Task;
    }
}
