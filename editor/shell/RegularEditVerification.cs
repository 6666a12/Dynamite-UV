using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Dock.Model.Core;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Use platform-level headless keyboard input rather than raising a Click or calling a submit handler.</summary>
internal static class RegularEditVerification
{
    internal static void Press(Control field, Key key = Key.Enter, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var root = Focus(field);
        var physical = key == Key.Escape ? PhysicalKey.Escape : PhysicalKey.Enter;
        root.KeyPress(key, modifiers, physical, null);
        root.KeyRelease(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    internal static void ActivateTiming(MainWindow workbench)
    {
        var timing = workbench.LayoutFactory.Find(tool => tool.Id == "timing").Single();
        if (timing.Owner is not IDock dock) throw new InvalidOperationException("Timing dock is unavailable.");
        dock.ActiveDockable = timing;
        Dispatcher.UIThread.RunJobs();
        workbench.UpdateLayout();
    }

    internal static TopLevel Focus(Control field)
    {
        Dispatcher.UIThread.RunJobs();
        var root = TopLevel.GetTopLevel(field) ?? throw new InvalidOperationException($"Field {field.Name} is not attached.");
        root.UpdateLayout();
        if (!field.IsFocused && !field.Focus()) throw new InvalidOperationException($"Could not focus field {field.Name}.");
        return root;
    }
}
