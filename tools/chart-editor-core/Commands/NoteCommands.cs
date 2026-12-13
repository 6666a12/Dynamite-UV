using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

public sealed class AddNoteCommand(EditableNote note) : IEditorCommand, ISingleParentEdit
{
    string ISingleParentEdit.ParentId => _note.Id;

    private readonly EditableNote _note = note.Clone();

    public void Execute(EditorDocument document)
    {
        EditorCommandRules.ValidateNote(_note, document.SelectedChart.CurveCache);
        var ids = new[] { _note.Id }.Concat(_note.Nodes.Select(node => node.Id)).ToArray();
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new InvalidOperationException($"Note '{_note.Id}' contains duplicate parent/node IDs.");
        foreach (var id in ids)
            document.RequireChartWideIdAvailable(id);

        var added = _note.Clone();
        document.AttachNoteMutations(added);
        document.SelectedChart.Notes.Add(added);
        document.SelectedChart.InvalidateNoteIndex();
        document.SelectedChart.MarkStructureChanged();
        document.Select(new EditorSelection(EditorSelectionKind.Note, _note.Id));
    }

    public void Undo(EditorDocument document)
    {
        document.SelectedChart.Notes.RemoveAll(item => item.Id == _note.Id);
        document.SelectedChart.InvalidateNoteIndex();
        document.SelectedChart.MarkStructureChanged();
        document.Select(EditorSelection.None);
    }
}

public sealed class DeleteNoteCommand(string noteId) : IEditorCommand, ISingleParentEdit
{
    string ISingleParentEdit.ParentId => noteId;

    private EditableNote? _deleted;
    private int _index;

    public void Execute(EditorDocument document)
    {
        _index = document.SelectedChart.Notes.FindIndex(item => item.Id == noteId);
        if (_index < 0)
            throw new KeyNotFoundException($"Note '{noteId}' was not found.");
        _deleted = document.SelectedChart.Notes[_index].Clone();
        document.SelectedChart.Notes.RemoveAt(_index);
        document.SelectedChart.InvalidateNoteIndex();
        document.SelectedChart.MarkStructureChanged();
        document.Select(EditorSelection.None);
    }

    public void Undo(EditorDocument document)
    {
        if (_deleted is null)
            throw new InvalidOperationException("Delete command has not executed.");
        var restored = _deleted.Clone();
        document.AttachNoteMutations(restored);
        document.SelectedChart.Notes.Insert(_index, restored);
        document.SelectedChart.InvalidateNoteIndex();
        document.SelectedChart.MarkStructureChanged();
        document.Select(new EditorSelection(EditorSelectionKind.Note, _deleted.Id));
    }
}

public sealed class MoveNoteCommand(string noteId, ExactBarTime time, double center, double width) : IEditorCommand, ISingleParentEdit
{
    string ISingleParentEdit.ParentId => noteId;

    private ExactBarTime _oldTime;
    private double _oldCenter;
    private double _oldWidth;
    private bool _captured;

    public void Execute(EditorDocument document)
    {
        var note = document.RequireNote(noteId);
        var candidate = note.Clone();
        candidate.Time = time;
        candidate.Center = center;
        candidate.Width = width;
        EditorCommandRules.ValidateNote(candidate, document.SelectedChart.CurveCache);
        if (!_captured)
        {
            _oldTime = note.Time;
            _oldCenter = note.Center;
            _oldWidth = note.Width;
            _captured = true;
        }
        note.Time = time;
        note.Center = center;
        note.Width = width;
        document.AttachNoteMutations(note);
    }

    public void Undo(EditorDocument document)
    {
        var note = document.RequireNote(noteId);
        note.Time = _oldTime;
        note.Center = _oldCenter;
        note.Width = _oldWidth;
    }
}

public sealed class SetNoteScrollSpeedMultiplierCommand(string noteId, double multiplier) : IEditorCommand, ISingleParentEdit
{
    string ISingleParentEdit.ParentId => noteId;

    private double _before;
    private bool _captured;

    public void Execute(EditorDocument document)
    {
        var note = document.RequireNote(noteId);
        var candidate = note.Clone();
        candidate.ScrollSpeedMultiplier = multiplier;
        EditorCommandRules.ValidateNote(candidate, document.SelectedChart.CurveCache);
        if (!_captured)
        {
            _before = note.ScrollSpeedMultiplier;
            _captured = true;
        }
        note.ScrollSpeedMultiplier = multiplier;
    }

    public void Undo(EditorDocument document)
    {
        if (!_captured)
            throw new InvalidOperationException("Scroll speed multiplier command has not executed.");
        document.RequireNote(noteId).ScrollSpeedMultiplier = _before;
    }
}

/// <summary>Moves a Hold/Mixer head and all of its path nodes by the same exact bar delta.</summary>
public sealed class MovePathNoteCommand(string noteId, ExactBarTime time, double center,
    double width, double nodeCenterDelta = 0) : IEditorCommand, ISingleParentEdit
{
    string ISingleParentEdit.ParentId => noteId;

    private double[]? _nodeCenters;
    private ExactBarTime _oldTime;
    private double _oldCenter;
    private double _oldWidth;
    private ExactBarTime _delta;
    private bool _captured;

    public void Execute(EditorDocument document)
    {
        var note = EditorCommandRules.RequirePathNote(document, noteId);
        if (!_captured)
        {
            _oldTime = note.Time;
            _oldCenter = note.Center;
            _oldWidth = note.Width;
            _delta = time - note.Time;
            if (nodeCenterDelta != 0) _nodeCenters = note.Nodes.Select(node => node.Center).ToArray();
            _captured = true;
        }
        var candidate = note.Clone();
        candidate.Time = time;
        candidate.Center = center;
        candidate.Width = width;
        foreach (var node in candidate.Nodes)
        {
            node.Time += _delta;
            if (_nodeCenters is not null) node.Center = EditorSpatialMath.Add(node.Center, nodeCenterDelta);
        }
        EditorCommandRules.ValidateNote(candidate, document.SelectedChart.CurveCache);

        note.Time = time;
        note.Center = center;
        note.Width = width;
        document.AttachNoteMutations(note);
        for (var i = 0; i < note.Nodes.Count; i++)
        {
            note.Nodes[i].Time = candidate.Nodes[i].Time;
            note.Nodes[i].Center = candidate.Nodes[i].Center;
        }
        document.Select(new EditorSelection(EditorSelectionKind.Note, noteId));
    }

    public void Undo(EditorDocument document)
    {
        if (!_captured)
            throw new InvalidOperationException("Move path command has not executed.");
        var note = EditorCommandRules.RequirePathNote(document, noteId);
        note.Time = _oldTime;
        note.Center = _oldCenter;
        note.Width = _oldWidth;
        for (var i = 0; i < note.Nodes.Count; i++)
        {
            note.Nodes[i].Time -= _delta;
            if (_nodeCenters is not null) note.Nodes[i].Center = _nodeCenters[i];
        }
        document.Select(new EditorSelection(EditorSelectionKind.Note, noteId));
    }
}

public sealed class RenameNoteCommand(string noteId, string newId) : IEditorCommand
{
    public void Execute(EditorDocument document)
    {
        var note = document.RequireNote(noteId);
        EditorCommandRules.ValidateId(newId, "Note");
        document.RequireChartWideIdAvailable(newId, noteId);
        note.Id = newId;
        document.Select(new EditorSelection(EditorSelectionKind.Note, newId, note.Key));
    }

    public void Undo(EditorDocument document)
    {
        var note = document.RequireNote(newId);
        document.RequireChartWideIdAvailable(noteId, newId);
        note.Id = noteId;
        document.Select(new EditorSelection(EditorSelectionKind.Note, noteId, note.Key));
    }
}

public sealed class SetNoteTrackCommand(string noteId, EditorTrack track) : IEditorCommand, ISingleParentEdit
{
    string ISingleParentEdit.ParentId => noteId;

    private EditorTrack _before;
    private bool _captured;

    public void Execute(EditorDocument document)
    {
        var note = document.RequireNote(noteId);
        if (!_captured) { _before = note.Track; _captured = true; }
        note.Track = track;
        document.Select(new EditorSelection(EditorSelectionKind.Note, note.Id, note.Key));
    }

    public void Undo(EditorDocument document)
    {
        var note = document.RequireNote(noteId);
        note.Track = _before;
        document.Select(new EditorSelection(EditorSelectionKind.Note, note.Id, note.Key));
    }
}

public sealed class ChangeNoteTypeCommand : IEditorCommand
{
    private readonly string _noteId;
    private readonly V2NoteType _newType;
    private readonly EditablePathNode? _requestedTerminal;
    private EditableNote? _before;
    private EditableNote? _after;
    private int _index;

    public ChangeNoteTypeCommand(string noteId, V2NoteType newType)
        : this(noteId, newType, null)
    {
    }

    public ChangeNoteTypeCommand(string noteId, V2NoteType newType, EditablePathNode? pathTerminal)
    {
        _noteId = noteId;
        _newType = newType;
        _requestedTerminal = pathTerminal is null ? null : EditorCommandRules.CloneNode(pathTerminal);
    }

    public void Execute(EditorDocument document)
    {
        if (!Enum.IsDefined(_newType))
            throw new InvalidOperationException($"Unknown v2 note type '{_newType}'.");
        _index = document.SelectedChart.Notes.FindIndex(note => note.Id == _noteId);
        if (_index < 0)
            throw new KeyNotFoundException($"Note '{_noteId}' was not found.");

        if (_after is null)
        {
            _before = document.SelectedChart.Notes[_index].Clone();
            try
            {
                var candidate = BuildChangedNote(document, _before);
                EditorCommandRules.ValidateNote(candidate, document.SelectedChart.CurveCache);
                _after = candidate;
            }
            catch
            {
                _before = null;
                throw;
            }
        }
        var replacement = _after.Clone();
        document.AttachNoteMutations(replacement);
        document.SelectedChart.Notes[_index] = replacement;
        document.SelectedChart.MarkStructureChanged();
        document.Select(new EditorSelection(EditorSelectionKind.Note, _noteId));
    }

    public void Undo(EditorDocument document)
    {
        if (_before is null)
            throw new InvalidOperationException("Change note type command has not executed.");
        var restored = _before.Clone();
        document.AttachNoteMutations(restored);
        document.SelectedChart.Notes[_index] = restored;
        document.SelectedChart.MarkStructureChanged();
        document.Select(new EditorSelection(EditorSelectionKind.Note, _noteId));
    }

    private EditableNote BuildChangedNote(EditorDocument document, EditableNote source)
    {
        var changed = source.Clone();
        changed.Type = _newType;
        if (_newType is not (V2NoteType.Hold or V2NoteType.Mixer))
        {
            if (changed.HeadPositionKeys.Count != 0 || changed.Nodes.Any(node => node.PositionKeys.Count != 0))
                throw new InvalidOperationException("Clear the head and node position tracks before changing to a non-path note.");
            (changed.CurveToNext, changed.CustomExpr) = (null, null);
            changed.Nodes.Clear();
            return changed;
        }

        if (changed.Nodes.Count == 0)
        {
            EditablePathNode terminal;
            if (_requestedTerminal is not null)
            {
                terminal = EditorCommandRules.CloneNode(_requestedTerminal);
                document.RequireChartWideIdAvailable(terminal.Id);
            }
            else
            {
                if (document.GridDivisor <= 0)
                    throw new InvalidOperationException("Grid divisor must be positive when creating a path terminal.");
                terminal = new EditablePathNode
                {
                    Id = document.AllocateId(_newType == V2NoteType.Hold ? "hold-node" : "mixer-node"),
                    Time = changed.Time + ExactBarTime.FromFraction(1, document.GridDivisor),
                    Center = changed.Center,
                    Width = changed.Width,
                };
            }
            (terminal.CurveToNext, terminal.CustomExpr) = (null, null);
            changed.Nodes.Add(terminal);
        }

        foreach (var node in changed.Nodes)
            node.Judge = _newType == V2NoteType.Hold ? node.Judge ?? true : null;
        (changed.Nodes[^1].CurveToNext, changed.Nodes[^1].CustomExpr) = (null, null);
        if (_newType == V2NoteType.Hold)
            changed.Nodes[^1].Judge = true;
        return changed;
    }
}
