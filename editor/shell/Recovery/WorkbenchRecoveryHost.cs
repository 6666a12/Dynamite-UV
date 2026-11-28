using Avalonia.Threading;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>One window, one owner. Never looks up drafts by source path, title, or PID.</summary>
internal sealed class WorkbenchRecoveryHost(EditorDocumentSession session, EditorRecoveryStore store,
    Func<bool> busy, Action<string> report, IWorkbenchLocalizer text)
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private bool _polling, _closed;
    private string? _lastError;
    private string T(string english, string chinese) => text.CurrentLanguage == "zh-CN" ? chinese : english;

    internal void CheckPackagePath(string directory) => store.CheckPackagePath(directory);

    internal void Start()
    {
        _timer.Tick += Poll;
        _timer.Start();
    }

    private async void Poll(object? sender, EventArgs e) => await TickAsync();

    // Exactly the timer's path; verification drives an individual tick without a clock delay or a native window.
    internal async Task TickAsync()
    {
        if (_closed || _polling || busy()) return;
        _polling = true;
        try
        {
            await session.CheckpointRecoveryAsync(store);
            _lastError = null;
        }
        catch (Exception ex) when (!_closed) { Warning(ex); }
        catch (Exception) when (_closed) { } // An approved close cancels any unpublished capture.
        finally { _polling = false; }
    }

    internal async Task OfferAsync(Func<EditorRecoveryCandidate, Task<RecoveryChoice>> choose, Action adopted)
    {
        // A kept or unreadable candidate never blocks independent sessions from being offered.
        foreach (var id in store.Sessions())
        {
            if (_closed || session.Document is not null) break;
            EditorRecoveryLease? lease = null;
            try
            {
                lease = store.TryClaim(id);
                if (lease is null) continue;
                var candidate = await Task.Run(() => lease.Inspect());
                if (candidate is null) { lease.Discard(); continue; } // No complete publication in the current scope.
                var choice = await choose(candidate); // Claim stays held across the decision, even with two starting windows.
                if (choice == RecoveryChoice.Discard) lease.Discard();
                if (choice != RecoveryChoice.Restore || !candidate.CanRestore || _closed || session.Document is not null) continue;
                session.RestoreRecovery(candidate);
                lease = null; // Session took ownership, including pins for private media.
                adopted();
                break;
            }
            catch (Exception ex) { Warning(ex); }
            finally { lease?.Dispose(); }
        }
    }

    internal bool Fence()
    {
        try { session.RetireRecoveryBeforePermanentDelete(); return true; }
        catch (Exception ex) { Warning(ex); return false; }
    }

    internal void Close()
    {
        _closed = true;
        _timer.Stop(); _timer.Tick -= Poll;
        try { session.EndRecovery(discard: true); }
        catch (Exception ex) { Warning(ex); } // A completed fence still prevents resurrection if file cleanup fails.
    }

    internal void Warning(Exception ex)
    {
        if (_closed || _lastError == ex.Message) return;
        _lastError = ex.Message;
        report(T("Recovery unavailable; the last complete draft (if any) was kept: ", "本次恢复保护未完成，已有的完整快照（如有）保留：") + ex.Message);
    }
}

public sealed partial class MainWindow
{
    private WorkbenchRecoveryHost? _documentRecovery;

    private void AttachDocumentRecovery(string? userDirectory)
    {
        try
        {
            var store = new EditorRecoveryStore(userDirectory ?? WorkbenchUserStore.DefaultDirectory);
            var host = _documentRecovery = new(_session, store, () => _factory.IsShuttingDown, Report, _text);
            Opened += async (_, _) =>
            {
                host.Start();
                if (_ioBusy || CurrentDocument is not null) return;
                _ioBusy = true;
                try
                {
                    await host.OfferAsync(candidate => RecoveryDialog.Show(this, candidate, _text), () =>
                    {
                        _snapDenominator = CurrentDocument!.GridDivisor;
                        _clock.ShowPosition(0, 0);
                        RefreshDocument();
                        _workspace.Enter(); // Not before a user selects Restore on an intact draft.
                        Report(_text.CurrentLanguage == "zh-CN" ? "已恢复为未保存文档；原包未改动。" : "Recovered as unsaved; the source package was not changed.");
                    });
                }
                catch (Exception ex) { host.Warning(ex); }
                finally { _ioBusy = false; }
            };
            // MainWindow.OnClosing only raises Closing after the unsaved-work choice was accepted.
            // Fence before OS teardown. If Dock later vetoes close, the next timer can protect the still-live document again.
            Closing += (_, e) => { if (!e.Cancel && !host.Fence()) e.Cancel = true; };
            Closed += (_, _) => host.Close();
        }
        catch (Exception ex) { Report("Recovery unavailable / 恢复保护不可用: " + ex.Message); }
    }

    // Called only after the explicit save committed, never from its failure path. A recovery cleanup error is not a failed save.
    private bool RecoverySaveCommitted() => _documentRecovery?.Fence() ?? true;
    private void CheckRecoveryPackagePath(string directory) => _documentRecovery?.CheckPackagePath(directory);
}
