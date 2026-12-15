using Godot;
using DynamiteUniverse.Game;

namespace DynamiteUniverse.Ui;

public partial class SongSelect
{
    private CancellationTokenSource? _zipImport;

    private void ChooseChartZip()
    {
        if (_localTransitionBusy || TransitionDirector.IsBusy) return;
        _localTransitionBusy = true;
        _importZipButton.Disabled = true;
        _importZipButton.Text = "正在选择…";
        var result = DisplayServer.FileDialogShow("选择 ZIP 谱包", "", "", false,
            DisplayServer.FileDialogMode.OpenFile, ["*.zip ; ZIP ; application/zip,application/x-zip-compressed"],
            Callable.From<bool, string[], int>(OnZipChosen));
        if (result != Error.Ok)
        {
            EndZipImport();
            ShowZipImportMessage("无法打开系统文件选择器。");
        }
    }

    private async void OnZipChosen(bool selected, string[] paths, int filter)
    {
        if (!IsInsideTree()) return;
        if (!selected || paths.Length != 1)
        {
            EndZipImport();
            return;
        }

        _importZipButton.Text = "导入中…";
        using var cancellation = _zipImport = new CancellationTokenSource();
        using var importer = new LocalZipChartImporter();
        var installed = false;
        try
        {
            var pack = await Task.Run(() => importer.Prepare(paths[0], cancellation.Token));
            if (cancellation.IsCancellationRequested) return;
            importer.Install(pack);
            installed = true;
            RefreshImportedSong(pack.LibraryId);
            ShowZipImportMessage($"已导入「{pack.Title}」。");
        }
        catch (Exception exception)
        {
            if (cancellation.IsCancellationRequested) return;
            GD.PushWarning($"ZIP import: {exception}");
            ShowZipImportMessage(installed ? "谱包已安装，请重新进入选曲页刷新曲库。" :
                exception is InvalidDataException ? exception.Message : "导入失败，请检查文件是否可读和设备剩余空间。");
        }
        finally
        {
            _zipImport = null;
            if (!cancellation.IsCancellationRequested) EndZipImport();
        }
    }

    private void RefreshImportedSong(string libraryId)
    {
        _detailRequest.Invalidate();
        StopPreview();
        CollapseCard(immediate: true);
        CancelListMotion();
        _drum.StopScrollInertia();
        GameSession.RescanPacks();
        foreach (var slot in _rowSlots)
        {
            _rowBox.RemoveChild(slot);
            slot.QueueFree();
        }
        _rowSlots.Clear();
        _rows.Clear();
        BuildSongRows();
        _search.Text = "";
        _browse.Filter("");
        var index = GameSession.Packs.FindIndex(pack => pack.LibraryId == libraryId);
        if (index < 0) throw new InvalidOperationException("Installed song missing from library.");
        _browse.SelectPack(index);
        UpdateRowVisibility();
        BeginRefreshAll(replaceCardText: true);
        RequestListReveal(index, expanded: false);
    }

    private void EndZipImport()
    {
        _localTransitionBusy = false;
        _importZipButton.Disabled = false;
        _importZipButton.Text = "导入 ZIP";
    }

    private void ShowZipImportMessage(string message)
    {
        var dialog = new AcceptDialog { Title = "导入谱包", DialogText = message, DialogAutowrap = true };
        dialog.VisibilityChanged += () => { if (!dialog.Visible) dialog.QueueFree(); };
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(720, 220));
    }
}
