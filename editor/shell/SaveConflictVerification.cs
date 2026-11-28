using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

internal static class SaveConflictVerification
{
    internal static async Task Run(string root, Action<string,bool> check)
    {
        var package = Path.Combine(root,"package"); Verification.CreatePackage(package);
        var window = new MainWindow(Path.Combine(root,"preferences"), () => { });
        try
        {
            window.Show(); await window.OpenPackageForVerification(package);
            var mine = window.CurrentDocument!;
            var other = new EditorDocumentSession(); var disk = other.Open(package);
            disk.Execute(new EditPackMetadataCommand(disk.PackId,"disk title",disk.Artist)); other.Save(package);
            mine.Execute(new EditPackMetadataCommand(mine.PackId,mine.Title,"local artist"));
            // Exercise the real in-window modal and default cancellation, not a stand-alone model of the decision.
            async Task Choose(string name)
            {
                var save = window.SavePackageForVerification();
                Button? button = null;
                for (var i=0; i<300 && button is null && !save.IsCompleted; ++i)
                { await Task.Delay(10); button = window.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.Name==name); }
                if (button is null) throw new InvalidOperationException("Missing disk conflict action: " + name + "; " + window.StatusMessage);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await save;
            }
            await Choose("DiskChoiceCancel");
            check("Conflict Cancel preserves dirty work and disk",window.CurrentDocument==mine && mine.IsDirty && other.Open(package).Artist != "local artist");
            await Choose("DiskChoiceMerge");
            check("Conflict Merge adopts an unsaved proposal without touching disk",window.CurrentDocument!.Title=="disk title" &&
                window.CurrentDocument.Artist=="local artist" && window.CurrentDocument.IsDirty && other.Open(package).Artist!="local artist");
            await window.SavePackageForVerification();
            check("Explicit Ctrl+S after merge commits both edits",!window.CurrentDocument.IsDirty && other.Open(package).Artist=="local artist");
            await window.CheckPlayability();
            check("Strict playability check is separate from save", window.StatusMessage==WorkbenchLocalizer.Shared["Validate.Pass"] && !window.CurrentDocument.IsDirty);

            void SetTitle(EditorDocument d, string title) => d.Execute(new EditPackMetadataCommand(d.PackId, title, d.Artist));
            var original = window.CurrentDocument; SetTitle(original, "chosen overwrite");
            disk = other.Open(package); SetTitle(disk, "other edit"); other.Save(package);
            await Choose("DiskChoiceOverwrite");
            check("Conflict Overwrite button commits the chosen version and only then installs a clean document",
                window.CurrentDocument != original && !window.CurrentDocument!.IsDirty && other.Open(package).Title == "chosen overwrite");
            SetTitle(window.CurrentDocument!, "discard this local edit");
            disk = other.Open(package); SetTitle(disk, "keep on disk"); other.Save(package);
            await Choose("DiskChoiceReload");
            check("Conflict Reload button discards only the local draft and reopens the reviewed disk generation",
                !window.CurrentDocument!.IsDirty && window.CurrentDocument.Title == "keep on disk" && other.Open(package).Title == "keep on disk");
        }
        finally { window.ClosePromptForVerification = () => Task.FromResult(UnsavedCloseChoice.Discard); window.Close(); await window.CloseDecisionForVerification; }
    }
}
