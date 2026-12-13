using Avalonia.Controls;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class MainWindow
{
    private readonly TimelineEventEditor _timelineEventEditor = new();
    private bool HasPendingInputs => _inspector.HasSubmissionDraft || _timing.HasSubmissionDraft || _timeline.HasDraft;
    private long _draftEpoch;

    private void RefreshDraftNotice()
    {
        _draftEpoch++;
        this.FindControl<Button>("DiscardFormulaDrafts")!.IsVisible = HasPendingInputs;
    }

    private bool BlockUnsubmittedReplacement()
    {
        if (_curves.BlockPending()) return true;
        if (!HasPendingInputs) return false;
        this.FindControl<Button>("DiscardFormulaDrafts")!.IsVisible = true;
        Report(_text["Stage.PendingInputs"]);
        return true;
    }

    private Control AssemblePropertiesPanel()
    {
        _timelineEventEditor.Attach(_timeline);
        _timeline.EventEditorVisibilityChanged += () => _inspector.IsVisible = !_timeline.IsEventEditorOpen;
        _timeline.TimelineSelectionRequested += (_, target) => SelectTimelineTarget(target);
        _timeline.TimelineEditRequested += (_, request) => CommitTimelineEdit(request);
        return new Grid { Children = { _inspector, _timelineEventEditor } };
    }

    private void SyncTimelineSelection(EditorDocument? document)
    {
        var note = _selectedNoteIds.Length == 1 && _selection.HasNoteTarget
            ? document?.SelectedChart.Notes.Find(item => item.Id == _selection.Primary) : null;
        _timeline.ActiveNote = note?.Key;
        _timeline.ActiveNode = document?.Selection.Kind == EditorSelectionKind.PathNode
            ? note?.Nodes.Find(item => item.Id == document.Selection.Id)?.Key : null;
    }

    private void PublishWorkbenchSelection(EditorDocument document)
    {
        var clock = _stageBinding.SelectionClock;
        _service.Send(new { command = "setSelection", revision = _stageRevision, selection = _selection.StageIds(document),
            shellSelection = clock.Shell, stageSelection = clock.Stage });
    }

    private void SelectTimelineTarget(TimelineTarget target)
    {
        if (_modal.IsOpen || ShortcutsVisible || _closePending || CurrentDocument is not { } document ||
            document.SelectedChart.Key != target.ChartKey) return;
        var chart = document.SelectedChart;
        switch (target.Kind)
        {
            case TimelineTargetKind.Note when chart.Notes.Find(item => item.Key == target.NoteKey) is { } note:
                _selection.SelectNote(document, note.Id);
                break;
            case TimelineTargetKind.PathNode when chart.Notes.Find(item => item.Key == target.NoteKey) is { } parent &&
                    parent.Nodes.Find(item => item.Key == target.NodeKey) is { } node:
                if (!_selection.SelectPathNode(document, parent.Id, node.Id)) return;
                break;
            case TimelineTargetKind.Scroll when chart.ScrollSpeeds.Find(item => item.Key == target.ScrollKey) is { } scroll:
                _selection.SelectTiming(document, new(EditorSelectionKind.Scroll, ExactBarTimeText.Format(scroll.Time)));
                break;
            case TimelineTargetKind.Motion:
                // Preserve the same selected parent/point so both contextual tracks remain available.
                return;
            default: return;
        }
        _timing.ClearRowSelection();
        _selection.Show(document, _inspector);
        SyncTimelineSelection(document);
        _stageBinding.ShellSelectionChanged();
        PublishWorkbenchSelection(document); // Selection alone must not replace the timeline's drag baseline.
    }

    private void CommitTimelineEdit(TimelineEditRequest request)
    {
        if (_ioBusy || _closePending || _modal.IsOpen || ShortcutsVisible || CurrentDocument is not { } document)
        { request.Error = _text["Timeline.Unavailable"]; return; }
        try
        {
            var command = request.CreateCommand(document.SelectedChart);
            _timingKeys.ResetHeld();
            document.Execute(command);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { request.Error = error.Message; return; }
        RefreshDocument(refreshChartChoices: false);
        Report(_text["Message.TimingApplied"]);
    }
}
