using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Session clipboard of complete parent notes. No UI, OS clipboard or document ownership.</summary>
public sealed class EditorNoteClipboard
{
    private EditableNote[] _notes = [];
    private int _format;
    public int Count => _notes.Length;
    public bool HasCompatibleFormat(EditorDocument document) => _notes.Length == 0 || _format == document.FormatVersion;

    public int Copy(EditorDocument document, IEnumerable<string> parentIds)
    {
        var ids = parentIds.ToHashSet(StringComparer.Ordinal);
        var notes = document.SelectedChart.Notes.Where(n => ids.Contains(n.Id)).OrderBy(n => n.Time).ToArray();
        if (notes.Length == 0) return 0; // Empty selection must not erase a useful clipboard.
        _notes = notes.Select(n => n.Clone()).ToArray();
        _format = document.FormatVersion;
        return Count;
    }

    public string[] Paste(EditorDocument document, ExactBarTime anchor)
    {
        if (_notes.Length == 0) return [];
        if (_format != document.FormatVersion)
            throw new InvalidOperationException("Notes cannot be pasted between v2 and v3 projects.");
        if (anchor < ExactBarTime.Zero) throw new ArgumentOutOfRangeException(nameof(anchor));
        var delta = anchor - _notes[0].Time;
        var copies = new List<EditableNote>();
        foreach (var source in _notes)
        {
            var note = source.Clone();
            note.Id = document.AllocateId("paste");
            note.Key = EditorEntityKey.New();
            note.Time += delta;
            foreach (var node in note.Nodes)
            {
                node.Id = document.AllocateId("paste-node");
                node.Key = EditorEntityKey.New();
                node.Time += delta;
            }
            copies.Add(note);
        }
        // Each AddNote validates its candidate inside the same bounded compile transaction as
        // the final chart check. Composite rollback restores the notes; preserve selection too.
        var selection = document.Selection;
        try { document.Execute(new CompositeEditorCommand(copies.Select(n => (IEditorCommand)new AddNoteCommand(n)).ToArray())); }
        catch { document.Select(selection); throw; }
        return copies.Select(n => n.Id).ToArray();
    }
}
