using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

// This tuple is minted by the Shell, echoed by the stage only after installing that snapshot,
// and compared again on the UI thread. It is not the changing revision of an incremental update.
internal sealed record StageDocumentTarget(Guid Session, Guid Document, string Chart, string ChartKey, long Load)
{
    internal object Wire => new { stageSession = Session, documentId = Document, chartId = Chart, chartKey = ChartKey, loadRevision = Load };

    internal bool Matches(JsonElement target) => target.ValueKind == JsonValueKind.Object &&
        GuidField(target, "stageSession", Session) && GuidField(target, "documentId", Document) &&
        target.TryGetProperty("chartId", out var chart) && chart.ValueKind == JsonValueKind.String && chart.ValueEquals(Chart) &&
        target.TryGetProperty("chartKey", out var key) && key.ValueKind == JsonValueKind.String && key.ValueEquals(ChartKey) &&
        Int64Field(target, "loadRevision", out var load) && load == Load;

    private static bool GuidField(JsonElement obj, string field, Guid expected) => obj.TryGetProperty(field, out var value) &&
        value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var guid) && guid == expected;

    internal static bool Int64Field(JsonElement obj, string field, out long number)
    {
        number = 0;
        return obj.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out number);
    }
}

internal sealed record StageMediaSource(string? Path, string? CommittedSha256)
{
    // Hex spelling is not a media change. In particular a normal save must not end the
    // current load (or a native key hold) just because a writer formats hashes differently.
    public string? CommittedSha256 { get; } = CommittedSha256?.ToUpperInvariant();
}

/// <summary>Only the live target is retained. Never select an old chart to execute late input:
/// selection and undo/redo belong to the live Shell document, not a per-chart command queue.</summary>
internal sealed class StageDocumentBinding
{
    private Guid _stageSession, _documentId;
    private EditorDocument? _document;
    private bool _requireLoad;
    private long _publishedVersion;
    internal StageDocumentTarget? Target { get; private set; }
    internal StageMediaSource? Media { get; private set; }
    internal long Revision { get; private set; }
    internal long AppliedPlacementThrough { get; private set; }
    internal EditorSelectionClock SelectionClock { get; private set; }
    internal void ShellSelectionChanged() => SelectionClock = SelectionClock.ShellChanged();
    internal bool AcceptStageSelection(JsonElement data)
    {
        if (!StageDocumentTarget.Int64Field(data, "stageSelection", out var stage)) return true; // Older diagnostic fixtures.
        if (!StageDocumentTarget.Int64Field(data, "shellSelection", out var shell)) return false;
        var incoming = new EditorSelectionClock(shell, stage);
        if (!SelectionClock.AcceptStage(incoming)) return false;
        SelectionClock = SelectionClock.Acknowledge(incoming);
        return true;
    }

    internal void StartStage() { StopStage(); _stageSession = Guid.NewGuid(); }
    internal void StopStage() { _stageSession = Guid.Empty; _document = null; Target = null; Media = null; AppliedPlacementThrough = 0; SelectionClock = default; }
    internal void PlacementApplied(long requestId) => AppliedPlacementThrough = Math.Max(AppliedPlacementThrough, requestId);
    internal void RequireLoad() => _requireLoad = true;
    internal void LeaveTarget() => Target = null;

    internal bool IsCurrent(EditorDocument doc) => ReferenceEquals(doc, _document) && Target is { } target &&
        target.Chart == doc.SelectedChartId && target.ChartKey == doc.SelectedChart.Key.ToString();

    internal bool Publish(EditorDocument doc, StageMediaSource media, out V2Chart snapshot, out StageNotePatch? direct)
    {
        if (_stageSession == Guid.Empty) throw new InvalidOperationException("The stage has not started.");
        var incremental = !_requireLoad && IsCurrent(doc) && Media == media;
        direct = incremental ? doc.BuildStagePatch(_publishedVersion) : null;
        snapshot = direct?.Changes ?? doc.CaptureStageBaseline();
        _publishedVersion = doc.ChangeVersion;
        if (!ReferenceEquals(doc, _document)) _documentId = Guid.NewGuid();
        Revision = checked(Revision + 1);
        if (!incremental)
        {
            Target = new(_stageSession, _documentId, doc.SelectedChartId, doc.SelectedChart.Key.ToString(), Revision);
            AppliedPlacementThrough = 0;
            SelectionClock = default;
        }
        _document = doc;
        Media = media;
        _requireLoad = false;
        return incremental;
    }

    internal static bool IsInteraction(string name) => name is "selection" or "place" or "pathAdd" or "pathMove"
        or "noteMove" or "noteResize" or "key" or "contextAction" or "stageGuide";

    internal bool Accepts(EditorDocument doc, StageMessage message, long epoch)
    {
        var data = message.Data;
        if (!IsCurrent(doc) || Target is not { } target || data.ValueKind != JsonValueKind.Object ||
            !StageDocumentTarget.Int64Field(data, "workbenchEpoch", out var receivedEpoch) || receivedEpoch != epoch ||
            !data.TryGetProperty("target", out var sent) || !target.Matches(sent) ||
            !StageDocumentTarget.Int64Field(data, "baseRevision", out var baseline) || baseline < target.Load || baseline > Revision)
            return false;
        // Native resolved coordinates describe the preview of one installed snapshot. Do not
        // apply them on top of edits that occurred while the gesture was queued.
        var resolved = (message.Event is "noteMove" or "pathMove") && data.TryGetProperty("barDelta", out _) ||
            message.Event == "noteResize" && data.TryGetProperty("center", out _);
        if (resolved) return baseline == Revision;
        // Placement keeps its exact requested position. Legacy resize diagnostics carry an edge baseline.
        return message.Event != "noteResize" || baseline == Revision || StillHasFixedEdge(doc.SelectedChart, data);
    }

    private static bool StillHasFixedEdge(EditableChart chart, JsonElement data)
    {
        if (!data.TryGetProperty("noteId", out var id) || id.ValueKind != JsonValueKind.String ||
            !data.TryGetProperty("moveStartEdge", out var start) || start.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !data.TryGetProperty("fixedEdge", out var edge) || edge.ValueKind != JsonValueKind.Number || !edge.TryGetDouble(out var expected) ||
            !StageDocumentTarget.Int64Field(data, "track", out var track) || !StageDocumentTarget.Int64Field(data, "type", out var type)) return false;
        var note = chart.Notes.Find(n => id.ValueEquals(n.Id));
        if (note is null || (int)note.Track != track || (int)note.Type != type) return false;
        // Match the runtime adapter's left-edge projection, including for off-stage geometry.
        var left = note.Center - note.Width / 2;
        var fixedEdge = left + (start.GetBoolean() ? note.Width : 0);
        return Math.Abs(fixedEdge - expected) <= 1e-10;
    }
}
