using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>View changes are a separate ordered barrier, not a chart load or transport change.</summary>
internal sealed class StageViewSession
{
    private long _sequence, _requested, _accepted;
    private bool _menuPending;
    internal StageViewMode Desired { get; private set; } = StageViewMode.Center;
    internal bool Pending => _requested != _accepted;
    internal long AcceptedRequest => _accepted;

    internal void Request(StageViewMode mode, Func<StageViewMode, long, bool> send, bool fromMenu = false)
    {
        Desired = mode;
        var id = checked(++_sequence);
        if (send(mode, id))
        {
            _requested = id;
            _menuPending = fromMenu;
        }
    }

    internal bool Accept(JsonElement data)
    {
        if (!StageDocumentTarget.Int64Field(data, "viewRequest", out var id) || id <= 0 || id != _requested ||
            !data.TryGetProperty("mode", out var mode) || mode.ValueKind != JsonValueKind.String ||
            !mode.ValueEquals(Desired.ToString())) return false;
        _accepted = id;
        return true;
    }

    internal bool AcceptsInput(JsonElement data) => !Pending &&
        (StageDocumentTarget.Int64Field(data, "viewRequest", out var id) ? id == _accepted : _accepted == 0);

    // A sweep can emit more palette choices before the latest view acknowledgement.
    // Only the palette may continue across this barrier, never a chart edit.
    internal bool AcceptsMenu(JsonElement data) => Pending && _menuPending &&
        StageDocumentTarget.Int64Field(data, "viewRequest", out var id) && id >= _accepted && id <= _requested;

    internal void Disconnect() { _requested = _accepted = 0; }
}
