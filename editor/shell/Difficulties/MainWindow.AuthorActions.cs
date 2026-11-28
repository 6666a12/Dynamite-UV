using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class MainWindow
{
    private bool AuthorTargetIsCurrent(EditorDocument document, long version, EditorEntityKey key) =>
        ReferenceEquals(CurrentDocument, document) && document.ChangeVersion == version && document.SelectedChart.Key == key;

    private async Task ReviewPackageSettings()
    {
        if (_ioBusy || _closePending || _modal.IsOpen || CurrentDocument is not { } doc) return;
        var version = doc.ChangeVersion; var chart = doc.SelectedChart; var key = chart.Key;
        try
        {
            var dialog = new PackageSettingsDialog(doc);
            await _modal.ShowDialog(dialog);
            if (dialog.Result is not { } request || !AuthorTargetIsCurrent(doc, version, key)) return;
            if (request.ChartId != chart.Id && !await ChartAuthorImpactDialog.ConfirmBindingAsync(_modal,
                    doc.InspectChartRename(chart.Id, request.ChartId))) return;
            if (AuthorTargetIsCurrent(doc, version, key)) ApplyPackageSettings(request);
        }
        catch (Exception ex) { Report(ex.Message); }
    }

    private async Task ReviewChartCopy(bool interactive)
    {
        if (_ioBusy || _closePending || _modal.IsOpen || CurrentDocument is not { } doc) return;
        try
        {
            var version = doc.ChangeVersion; var chart = doc.SelectedChart;
            var (id, file, difficultyKey) = EditorDifficultyNames.SuggestCopy(doc);
            var impact = doc.InspectChartCopy(chart.Id, id);
            if (interactive && impact.Effect != EditorBindingEffect.None && !await ChartAuthorImpactDialog.ConfirmBindingAsync(_modal, impact)) return;
            if (!AuthorTargetIsCurrent(doc, version, chart.Key)) return;
            doc.Execute(new CopyChartCommand(chart.Id, id, file, difficultyKey: difficultyKey));
            RefreshDocument();
            Report(_text.Format("Message.ChartCopied", id));
        }
        catch (Exception ex) { Report(ex.Message); }
    }

    private async Task ReviewChartDeletion(bool interactive)
    {
        if (_ioBusy || _closePending || _modal.IsOpen || CurrentDocument is not { } doc) return;
        try
        {
            var chart = doc.SelectedChart;
            var review = doc.InspectChartDeletion(chart.Id);
            var requestRemoval = interactive ? await ChartAuthorImpactDialog.ChooseChartDeletionAsync(_modal, review) : false;
            if (requestRemoval is null || !AuthorTargetIsCurrent(doc, review.Version, chart.Key)) return;
            doc.Execute(new DeleteChartCommand(review, requestRemoval.Value));
            RefreshDocument();
            Report(_text.Format("Message.ChartDeleted", chart.Id));
        }
        catch (Exception ex) { Report(ex.Message); }
    }
}
