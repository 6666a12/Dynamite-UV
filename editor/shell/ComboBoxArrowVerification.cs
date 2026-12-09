using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DynamiteUniverse.Editor.Shell;

internal static class ComboBoxArrowVerification
{
    internal static void Run(Action<string, bool> check)
    {
        var combo = new ComboBox { ItemsSource = new[] { "Alpha", "Beta" }, SelectedIndex = 0 };
        var window = new Window { Content = combo };
        var previous = Avalonia.Application.Current!.Resources["ComboArrowDuration"];
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var arrows = combo.GetVisualDescendants().OfType<PathIcon>()
                .Where(icon => icon.Name == "DropDownGlyph").ToArray();
            check("ComboBox template exposes an arrow for the shared rotation style", arrows.Length > 0);
            check("ComboBox arrows rotate around their centers", arrows.All(arrow =>
                arrow.RenderTransformOrigin == Avalonia.RelativePoint.Center));
            check("ComboBox arrows have render-transform transitions", arrows.All(arrow =>
                arrow.Transitions?.OfType<TransformOperationsTransition>().Any(transition =>
                    transition.Property?.Name == "RenderTransform") == true));
            Avalonia.Application.Current.Resources["ComboArrowDuration"] = TimeSpan.FromMilliseconds(60);
            Dispatcher.UIThread.RunJobs();
            check("ComboBox arrow duration follows the active motion resource", arrows.All(arrow =>
                arrow.Transitions?.OfType<TransformOperationsTransition>().Any(transition =>
                    transition.Property?.Name == "RenderTransform" && transition.Duration == TimeSpan.FromMilliseconds(60)) == true));
            Avalonia.Application.Current.Resources["ComboArrowDuration"] = TimeSpan.Zero;
            Dispatcher.UIThread.RunJobs();
            check("Minimal motion disables ComboBox arrow animation", arrows.All(arrow =>
                arrow.Transitions?.OfType<TransformOperationsTransition>().Any(transition =>
                    transition.Property?.Name == "RenderTransform" && transition.Duration == TimeSpan.Zero) == true));
            foreach (var arrow in arrows) arrow.Transitions = null; // Assert target states without waiting for wall-clock frames.
            combo.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            check("ComboBox arrows rotate 180 degrees while open", arrows.All(arrow => Rotated(arrow.RenderTransform?.Value)));
            combo.IsDropDownOpen = false;
            Dispatcher.UIThread.RunJobs();
            check("ComboBox arrows return to their normal orientation when closed", arrows.All(arrow => Identity(arrow.RenderTransform?.Value)));
        }
        finally
        {
            Avalonia.Application.Current.Resources["ComboArrowDuration"] = previous;
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static bool Rotated(Avalonia.Matrix? value) => value is { } matrix &&
        Math.Abs(matrix.M11 + 1) < 1e-6 && Math.Abs(matrix.M22 + 1) < 1e-6 &&
        Math.Abs(matrix.M12) < 1e-6 && Math.Abs(matrix.M21) < 1e-6;

    private static bool Identity(Avalonia.Matrix? value) => value is { } matrix &&
        Math.Abs(matrix.M11 - 1) < 1e-6 && Math.Abs(matrix.M22 - 1) < 1e-6 &&
        Math.Abs(matrix.M12) < 1e-6 && Math.Abs(matrix.M21) < 1e-6;
}
