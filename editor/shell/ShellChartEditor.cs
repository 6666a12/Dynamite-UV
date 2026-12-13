using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Translates stage and inspector gestures into atomic document commands.</summary>
internal sealed class ShellChartEditor(
    IWorkbenchLocalizer text,
    Action documentChanged,
    Action<string> report)
{
    // The caller publishes the receipt and chart snapshot in order after the command commits.
    public (StagePlacementIntent? Intent, string? Error) PlaceNote(EditorDocument document, JsonElement data)
    {
        try
        {
            var intent = StagePlacementIntent.Read(data);
            var type = (V2NoteType)intent.Type;
            var track = (EditorTrack)intent.Track;
            if (intent.RequestId <= 0 || !Enum.IsDefined(type) || !Enum.IsDefined(track))
                throw new InvalidOperationException("Invalid placement request, Note type or track.");
            var id = new CanvasAuthoringController(document).AddNote(type, track, intent.Time,
                intent.Center, intent.Width, type is V2NoteType.Hold or V2NoteType.Mixer ? intent.TailTime : null);
            report(text.Format("Message.NotePlaced", id, ExactBarTimeText.Format(intent.Time)));
            return (intent, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            report(ex.Message);
            return (null, ex.Message);
        }
    }

    public void AddPathNode(EditorDocument? document, JsonElement data)
    {
        if (document is null) return;
        try
        {
            var (noteId, time) = StagePathAddRequest.Read(data);
            var note = document.SelectedChart.Notes.Single(item => item.Id == noteId);
            var next = note.Nodes.FindIndex(node => node.Time >= time);
            // Double-click inserts in a body, never on an existing point or past the tail.
            // In particular, an unlucky grid hit must not extend a path silently.
            if (time <= note.Time || next < 0 || note.Nodes[next].Time == time)
                throw new InvalidOperationException("Choose a time strictly between two existing path points.");
            if (document.FormatVersion == V2Format.MotionVersion && (note.Nodes[next].PositionKeys.Count != 0 ||
                (next == 0 ? note.HeadPositionKeys : note.Nodes[next - 1].PositionKeys).Count != 0))
            { report(text["Placement.V3PathInsert"]); return; }
            var curve = next == 0 ? note.CurveToNext : note.Nodes[next - 1].CurveToNext;
            if (curve == V2PathCurve.Custom) { report(text["Curve.Insert"]); return; }
            var shape = EditorPathProjection.ShapeOf(note);
            var (center, width) = EditorPathProjection.Sample(shape, time, document.SelectedChart.CurveCache);
            var id = new CanvasAuthoringController(document).AddPathNode(noteId, time, center, width,
                curve, note.Type == V2NoteType.Hold ? true : null);
            documentChanged();
            report(text.Format("Message.PathNodeAdded", id));
        }
        catch (Exception ex) { report(ex.Message); }
    }

    public void MovePathPoint(EditorDocument? document, JsonElement data)
    {
        if (document is null) return;
        try
        {
            var noteId = data.GetProperty("noteId").GetString()!;
            var nodeId = data.TryGetProperty("nodeId", out var node) ? node.GetString() : null;
            var note = document.SelectedChart.Notes.Single(item => item.Id == noteId);
            var pathNode = nodeId is null ? null : note.Nodes.Single(item => item.Id == nodeId);
            var originalTime = pathNode?.Time ?? note.Time;
            var originalCenter = pathNode?.Center ?? note.Center;
            var width = pathNode?.Width ?? note.Width;
            var (delta, centerDelta) = ReadMove(document, data, originalTime, originalCenter);
            var time = originalTime + delta;
            var center = EditorSpatialMath.Add(originalCenter, centerDelta);
            if (time == originalTime && center == originalCenter) return;
            var controller = new CanvasAuthoringController(document);
            if (nodeId is null) controller.MoveNote(noteId, time, center, width);
            else controller.EditPathNode(noteId, nodeId, time, center, width);
            documentChanged();
            report(text.Format("Message.PathPointMoved", nodeId ?? noteId, ExactBarTimeText.Format(time)));
        }
        catch (Exception ex) { report(ex.Message); }
    }

    public string? ApplySpeed(EditorDocument? document, IReadOnlyList<string> selectedIds,
        string id, double speed)
    {
        if (document is null) return text["Timing.Error.NoDocument"];
        try
        {
            var ids = selectedIds.Contains(id) ? selectedIds : new[] { id };
            var commands = ids.Distinct().Select(noteId => document.SelectedChart.Notes.Single(note => note.Id == noteId))
                .Where(note => note.ScrollSpeedMultiplier != speed)
                .Select(note => (IEditorCommand)new SetNoteScrollSpeedMultiplierCommand(note.Id, speed)).ToArray();
            if (commands.Length == 0) return null;
            document.Execute(commands.Length == 1 ? commands[0] : new CompositeEditorCommand(commands));
            documentChanged();
            report(text.Format("Message.NoteSpeedSent", commands.Length == 1 ? id : $"{commands.Length} Notes", speed));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ex.Message; }
    }

    public string? ApplyCurve(EditorDocument? document, string noteId, string? nodeId, V2PathCurve curve, string? expr)
    {
        if (document is null) return text["Timing.Error.NoDocument"];
        try
        {
            document.Execute(new SetPathCurveCommand(noteId, nodeId, curve, expr));
            documentChanged();
            report(text.Format("Message.CurveApplied", nodeId ?? noteId, curve));
            return null;
        }
        catch (Exception ex) { report(ex.Message); return ex.Message; }
    }

    public string? ApplyHoldJudge(EditorDocument? document, string noteId, string nodeId, bool judge)
    {
        if (document is null) return text["Timing.Error.NoDocument"];
        try
        {
            if (document.SelectedChart.Notes.Single(note => note.Id == noteId).Nodes.Single(node => node.Id == nodeId).Judge == judge) return null;
            document.Execute(new SetHoldJudgeCommand(noteId, nodeId, judge));
            documentChanged();
            report(text.Format("Message.HoldJudgeApplied", nodeId, judge));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ex.Message; }
    }

    public void NudgeSelection(EditorDocument? document, string? selectedNoteId,
        IReadOnlyList<string> selectedIds, int snapDenominator, int timeDirection, int positionDirection)
    {
        if (document is null || selectedNoteId is null ||
            timeDirection == 0 && positionDirection == 0) return;
        try
        {
            var timeDelta = ExactBarTime.FromFraction(timeDirection, snapDenominator);
            var centerDelta = positionDirection * .1;
            if (document.Selection is { Kind: EditorSelectionKind.PathNode, Id: { } nodeId })
            {
                var node = document.SelectedChart.Notes.Single(note => note.Id == selectedNoteId)
                    .Nodes.Single(item => item.Id == nodeId);
                var time = timeDirection == 0 ? node.Time : document.Snap(node.Time + timeDelta);
                var center = EditorSpatialMath.Add(node.Center, centerDelta);
                document.Execute(new EditPathNodeCommand(selectedNoteId, nodeId, time, center, node.Width));
            }
            else
            {
                var notes = selectedIds.Distinct()
                    .Select(id => document.SelectedChart.Notes.Single(note => note.Id == id)).ToArray();
                if (MoveSelection(document, notes, timeDelta, centerDelta) == 0) return;
            }
            documentChanged();
            report(text["Message.SelectionNudged"]);
        }
        catch (Exception ex) { report(ex.Message); }
    }

    public void DeleteSelection(EditorDocument? document, string? selectedNoteId,
        IReadOnlyList<string> selectedIds)
    {
        if (document is null || selectedNoteId is null) return;
        try
        {
            var count = selectedIds.Count;
            if (document.Selection is { Kind: EditorSelectionKind.PathNode, Id: { } nodeId })
                document.Execute(new DeletePathNodeCommand(selectedNoteId, nodeId));
            else new CanvasAuthoringController(document).DeleteNotes(selectedIds);
            documentChanged();
            report(text.Format("Message.Deleted", count == 1 ? selectedNoteId : $"{count} Notes"));
        }
        catch (Exception ex) { report(ex.Message); }
    }

    public string? ApplyGeometry(EditorDocument? document, string? noteId, string? nodeId,
        ExactBarTime time, double center, double width)
    {
        if (document is null || noteId is null) return text["Edit.Stale"];
        try
        {
            var note = document.SelectedChart.Notes.Single(item => item.Id == noteId);
            var node = nodeId is null ? null : note.Nodes.Single(item => item.Id == nodeId);
            if ((node?.Time ?? note.Time) == time && (node?.Center ?? note.Center) == center &&
                (node?.Width ?? note.Width) == width) return null;
            document.Execute(nodeId is not null
                ? new EditPathNodeCommand(noteId, nodeId, time, center, width)
                : note.Type is V2NoteType.Hold or V2NoteType.Mixer
                    ? new MovePathNoteCommand(noteId, time, center, width)
                    : new MoveNoteCommand(noteId, time, center, width));
            documentChanged();
            report(text.Format("Message.NotePropertiesApplied", nodeId ?? noteId));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ex.Message; }
    }

    public string? ApplyNoteKind(EditorDocument? document, string? noteId,
        V2NoteType type, EditorTrack track)
    {
        if (document is null || noteId is null) return text["Edit.Stale"];
        try
        {
            var note = document.SelectedChart.Notes.Single(item => item.Id == noteId);
            var commands = new List<IEditorCommand>();
            if (note.Type != type) commands.Add(new ChangeNoteTypeCommand(noteId, type));
            if (note.Track != track) commands.Add(new SetNoteTrackCommand(noteId, track));
            if (commands.Count == 0) return null;
            document.Execute(commands.Count == 1 ? commands[0] : new CompositeEditorCommand(commands.ToArray()));
            documentChanged();
            report(text.Format("Message.NotePropertiesApplied", noteId));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ex.Message; }
    }

    public void MoveNote(EditorDocument? document, IReadOnlyList<string> selectedIds, JsonElement data)
    {
        if (document is null) return;
        try
        {
            var noteId = data.GetProperty("noteId").GetString()!;
            var ids = data.TryGetProperty("noteIds", out var members)
                ? members.EnumerateArray().Select(item => item.GetString() ?? throw new InvalidDataException("Missing move member ID."))
                    .Distinct(StringComparer.Ordinal).ToArray()
                : selectedIds.Contains(noteId) ? selectedIds.Distinct().ToArray() : [noteId];
            if (!ids.Contains(noteId, StringComparer.Ordinal)) throw new InvalidDataException("Move anchor is not a member of its preview.");
            var lookup = ids.Length > 1 ? document.SelectedChart.Notes.ToDictionary(note => note.Id, StringComparer.Ordinal) : null;
            var notes = ids.Select(id => lookup is null ? document.SelectedChart.Notes.Single(n => n.Id == id) : lookup[id]).ToArray();
            var anchor = notes[Array.IndexOf(ids, noteId)];
            var (delta, centerDelta) = ReadMove(document, data, anchor.Time, anchor.Center);
            var destination = anchor.Time + delta;
            var moved = MoveSelection(document, notes, delta, centerDelta, clampToChartStart: !data.TryGetProperty("barDelta", out _),
                translatePath: data.TryGetProperty("translatePath", out var translate) && translate.ValueKind == JsonValueKind.True);
            if (moved == 0) return;
            documentChanged();
            report(text.Format("Message.NoteMoved", moved == 1 ? noteId : $"{moved} Notes",
                ExactBarTimeText.Format(destination)));
        }
        catch (Exception ex) { report(ex.Message); }
    }

    public void ResizeNote(EditorDocument? document, JsonElement data)
    {
        if (document is null) return;
        try
        {
            var noteId = data.GetProperty("noteId").GetString()!;
            var note = document.SelectedChart.Notes.Single(item => item.Id == noteId);
            var moveStartEdge = data.GetProperty("moveStartEdge").GetBoolean();
            var span = data.TryGetProperty("center", out var center)
                ? new EditorStagePlacement.ResizedSpan(center.GetDouble(), data.GetProperty("width").GetDouble())
                : EditorStagePlacement.ResizeSnappedFromEdge(note.Center, note.Width,
                    data.GetProperty("edge").GetDouble(), moveStartEdge,
                    data.TryGetProperty("widthStep", out var step) ? step.GetDouble() : .05d);
            MoveNote(document, noteId, note.Time, span.Center, span.Width);
        }
        catch (Exception ex) { report(ex.Message); }
    }

    public void MoveNote(EditorDocument? document, string noteId, ExactBarTime time,
        double center, double width)
    {
        if (document is null) return;
        try
        {
            var note = document.SelectedChart.Notes.Single(item => item.Id == noteId);
            var snapped = note.Time == time ? note.Time : document.Snap(time);
            if (note.Time == snapped && note.Center == center && note.Width == width) return;
            document.Execute(note.Type is V2NoteType.Hold or V2NoteType.Mixer
                ? new MovePathNoteCommand(noteId, snapped, center, width)
                : new MoveNoteCommand(noteId, snapped, center, width));
            documentChanged();
            report(text.Format("Message.NoteMoved", noteId, ExactBarTimeText.Format(snapped)));
        }
        catch (Exception ex) { report(ex.Message); }
    }

    private int MoveSelection(EditorDocument document, IReadOnlyList<EditableNote> notes,
        ExactBarTime timeDelta, double centerDelta, bool clampToChartStart = true, bool translatePath = false)
    {
        if (notes.Count == 0) return 0;

        var earliest = notes.Min(note => note.Time);
        if (timeDelta < ExactBarTime.Zero && earliest + timeDelta < ExactBarTime.Zero)
        {
            if (!clampToChartStart) throw new InvalidOperationException("Resolved move starts before the chart.");
            timeDelta = ExactBarTime.Zero - earliest;
        }

        var commands = new List<IEditorCommand>();
        foreach (var note in notes)
        {
            var time = note.Time + timeDelta;
            var center = EditorSpatialMath.Add(note.Center, centerDelta);
            if (note.Time == time && note.Center == center) continue;
            commands.Add(note.Type is V2NoteType.Hold or V2NoteType.Mixer
                ? new MovePathNoteCommand(note.Id, time, center, note.Width, translatePath ? centerDelta : 0)
                : new MoveNoteCommand(note.Id, time, center, note.Width));
        }
        if (commands.Count == 0) return 0;
        document.Execute(commands.Count == 1 ? commands[0] : new CompositeEditorCommand(commands.ToArray()));
        return commands.Count;
    }

    public string? ApplyTiming(EditorDocument? document, IEditorCommand command)
    {
        if (document is null) return text["Timing.Error.NoDocument"];
        try
        {
            document.Execute(command);
            documentChanged();
            report(text["Message.TimingApplied"]);
            return null;
        }
        catch (Exception ex) { report(ex.Message); return ex.Message; }
    }

    private static (ExactBarTime Delta, double CenterDelta) ReadMove(EditorDocument document,
        JsonElement data, ExactBarTime originalTime, double originalCenter)
    {
        if (data.TryGetProperty("barDelta", out var resolved))
        {
            var barText = resolved.GetString() ?? throw new InvalidDataException("Missing resolved move time.");
            var negative = barText.StartsWith('-');
            if (!ExactBarTimeText.TryParse(negative ? barText[1..] : barText, out var delta) || !delta.IsJsonSafeCanonical)
                throw new InvalidDataException("Invalid resolved move time.");
            var center = data.GetProperty("centerDelta").GetDouble();
            if (!double.IsFinite(center)) throw new InvalidDataException("Invalid resolved move position.");
            return (negative ? -delta : delta, center);
        }
        // Legacy in-process diagnostics still send floating start/end coordinates.
        var difference = ExactTime(data.GetProperty("endBar").GetDouble()) - ExactTime(data.GetProperty("startBar").GetDouble());
        var snap = !data.TryGetProperty("snap", out var snapValue) || snapValue.GetBoolean();
        var step = data.TryGetProperty("positionStep", out var positionStep) ? positionStep.GetDouble() : 0d;
        return (EditorStagePlacement.ResolveMoveDelta(originalTime, difference, document.GridDivisor, snap && document.SnapEnabled),
            EditorStagePlacement.ResolvePositionDelta(originalCenter, data.GetProperty("endCenter").GetDouble() -
                data.GetProperty("startCenter").GetDouble(), step));
    }

    private static ExactBarTime ExactTime(double bar) =>
        ExactBarTime.FromFraction((long)Math.Round(Math.Max(0, bar) * 1_000_000d), 1_000_000);
}
