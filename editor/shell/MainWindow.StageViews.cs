using Avalonia;
using Avalonia.Controls;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class MainWindow
{
    private readonly StageViewSession _viewSession = new();
    private bool _stageMenuOpen, _switchingTrack;
    private EditorTrack _lastToolTrack = EditorTrack.Center;
    private double _stageBarScale = 1;
    internal double StageBarScaleForVerification => _stageBarScale;
    internal void SetStageBarScaleForVerification(double scale) => SetStageBarScale(scale);

    private void SetStageBarScale(double scale)
    {
        if (!double.IsFinite(scale) || scale is < .25 or > 4) return;
        _stageBarScale = scale;
        _stageView.SetBarScale(scale);
        _preferences.Changed();
        SendStageBarScale();
    }

    private void SendStageBarScale() => _service.Send(new { command = "authoringScale", scale = _stageBarScale });

    private Grid WorkbenchGrid => this.FindControl<Grid>("ProjectWorkspace")!;
    private RowDefinition TimelineRow => WorkbenchGrid.RowDefinitions[3];
    internal double? TimelineHeightForVerification => CaptureTimelineHeight();
    internal string PreviewReadoutForVerification => _clock.Readout;
    internal StageViewMode StageViewForVerification => _viewSession.Desired;
    internal bool StageViewPendingForVerification => _viewSession.Pending;
    internal void SetStageViewForVerification(StageViewMode mode) => RequestStageView(mode);
    internal void SetTimelineHeightForVerification(double height) => RestoreTimelineHeight(height);

    private double? CaptureTimelineHeight() => TimelineRow.Height.IsAbsolute ? TimelineRow.Height.Value : null;

    private void RestoreTimelineHeight(double? value) => TimelineRow.Height = new GridLength(value switch
    {
        double height when double.IsFinite(height) => Math.Clamp(height, 96, 2048),
        _ => 144,
    });

    private void UpdateTimelineHeightLimit()
    {
        if (WorkbenchGrid.Bounds.Height <= 0) return;
        TimelineRow.MaxHeight = Math.Max(96, WorkbenchGrid.Bounds.Height - 44 - 6 - 280);
    }

    private void RequestStageView(StageViewMode mode, bool force = false, bool fromMenu = false)
    {
        if (!force && mode == _viewSession.Desired) return;
        _timingKeys.ResetHeld();
        _viewSession.Request(mode, (view, id) => _service.SetStageView(view, id, fromMenu), fromMenu);
        _timeline.StageGuide = null;
        _timeline.StageMode = mode;
        _stageView.SetView(mode, _viewSession.Pending);
        if (_viewSession.Pending && Ready && CurrentDocument is { } current)
        {
            _stageBinding.ShellSelectionChanged();
            PublishWorkbenchSelection(current);
        }
        if (mode.SingleTrack() is { } track && _tools.PlacementTrack != track)
        {
            _switchingTrack = true;
            try { _tools.SelectTrack(track); }
            finally { _switchingTrack = false; }
        }
    }

    private void SetStageMenuOpen(bool open)
    {
        _stageMenuOpen = open;
        _stageView.Host.SetOccluded(open || _modal.IsOpen || ShortcutsVisible);
        if (open) _timingKeys.ResetHeld();
    }

    private void SyncTrackView()
    {
        var track = _tools.PlacementTrack;
        if (track == _lastToolTrack) return;
        _lastToolTrack = track;
        if (_switchingTrack || _viewSession.Desired.SingleTrack() is null) return;
        RequestStageView(track switch
        {
            EditorTrack.Left => StageViewMode.Left,
            EditorTrack.Right => StageViewMode.Right,
            _ => StageViewMode.Center,
        });
    }

    private bool AcceptsNativeViewEvent(StageMessage message)
    {
        if (_stageMenuOpen) return false;
        if (message.Event == "contextAction" && _viewSession.AcceptsMenu(message.Data)) return true;
        if (!_viewSession.AcceptsInput(message.Data)) return false;
        if (message.Event == "stageGuide") return _viewSession.Desired.SingleTrack() is not null;
        if (message.Event is "key" or "contextAction") return true;
        if (message.Event == "selection") return _viewSession.Desired != StageViewMode.Effects;
        return _viewSession.Desired.AcceptsNativeMutation(message.Event);
    }
}
