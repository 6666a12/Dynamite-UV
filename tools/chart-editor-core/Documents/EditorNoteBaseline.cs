using System.Runtime.InteropServices;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Exact witness for a previously captured chart. The document exposes mutable lists,
/// so version alone cannot establish that a command was the only change. Keep rows in editable
/// order to check the untouched part without sorting, cloning or hashing it again.</summary>
internal sealed class EditorNoteBaseline
{
    private readonly EditorEntityKey _key;
    private long _externalMutationVersion;
    private readonly V2Chart _header;
    private readonly record struct Row(EditableNote Source, long Revision, V2Note Note)
    {
        // Empty arrays cannot gain keys in place. Other IReadOnlyList implementations can.
        internal bool Simple { get; } = Note is V2BasicNote && Source.SpeedKeys is V3MotionKey[] { Length: 0 }
            && Source.PositionKeys is V3MotionKey[] { Length: 0 } && Source.HeadPositionKeys is V3MotionKey[] { Length: 0 };
    }
    private readonly List<Row> _rows;
    private readonly Dictionary<string, Row> _byId;
    private readonly bool _fast;

    internal EditorNoteBaseline(EditableChart chart, V2Chart snapshot, long externalMutationVersion)
    {
        _key = chart.Key;
        _externalMutationVersion = externalMutationVersion;
        _header = snapshot with { NotesLeft = [], NotesCenter = [], NotesRight = [] };
        var byId = snapshot.AllNotes.ToDictionary(x => x.Note.Id, StringComparer.Ordinal);
        _rows = new(chart.Notes.Count);
        _byId = new(chart.Notes.Count, StringComparer.Ordinal);
        _fast = chart.Notes.All(note => note.SpeedKeys.Count == 0 && note.PositionKeys.Count == 0 &&
            note.HeadPositionKeys.Count == 0 && note.Nodes.Count == 0);
        foreach (var note in chart.Notes)
        {
            var item = byId[note.Id];
            var row = new Row(note, note.Revision, item.Note);
            _rows.Add(row);
            _byId.Add(note.Id, row);
        }
    }

    internal bool Advance(EditableChart chart, StageNotePatch patch, bool validate, long externalMutationVersion)
    {
        if (_key != chart.Key || _externalMutationVersion != externalMutationVersion ||
            !StageNotePatch.SameHeader(_header, patch.Changes)) return false;
        var next = patch.Changes.AllNotes.FirstOrDefault().Note;
        var added = patch.Removed.Length == 0;
        var deleted = next is null;
        var id = added ? next!.Id : patch.Removed[0];
        if (_fast)
        {
            if (chart.Notes.Count != _byId.Count + (added ? 1 : deleted ? -1 : 0)) return false;
            _byId.TryGetValue(id, out var priorRow);
            if (added ? priorRow.Source is not null : priorRow.Source is null) return false;
            var live = added ? null : chart.FindNote(id);
            if (!added && (!ReferenceEquals(live, priorRow.Source) || live!.Id != id)) return false;
            if (validate)
            {
                var prior = added ? null : priorRow.Note;
                if (prior is not null && !StageNotePatch.Independent(prior) ||
                    next is not null && !StageNotePatch.Independent(next)) return false;
                if (prior is not null && next is not null &&
                    !NodeIds(prior).SequenceEqual(NodeIds(next), StringComparer.Ordinal)) return false;
                try { V2SemanticValidator.ValidateChart(patch.Changes, requireMainJudgement: false); }
                catch (V2DiagnosticException) { return false; }
            }
            if (deleted) _byId.Remove(id);
            else
            {
                live ??= chart.FindNote(id);
                if (live is null) return false;
                _byId[id] = new(live, live.Revision, next!);
            }
            _externalMutationVersion = externalMutationVersion;
            return true;
        }
        if (chart.Notes.Count != _rows.Count + (added ? 1 : deleted ? -1 : 0)) return false;
        var index = deleted ? _rows.FindIndex(r => r.Note.Id == id) : chart.Notes.FindIndex(n => n.Id == id);
        if (index < 0 || !added && (index >= _rows.Count || _rows[index].Note.Id != id)) return false;
        var rows = CollectionsMarshal.AsSpan(_rows);
        var current = CollectionsMarshal.AsSpan(chart.Notes);
        if (!Matches(rows[..index], current[..index]) ||
            !Matches(rows[(added ? index : index + 1)..], current[(deleted ? index : index + 1)..])) return false;
        if (validate)
        {
            var prior = added ? null : _rows[index].Note;
            if (prior is not null && !StageNotePatch.Independent(prior) ||
                next is not null && !StageNotePatch.Independent(next)) return false;
            // AddNote checks every incoming ID against the whole chart. Replacements must
            // preserve the ID set, otherwise the complete validator checks for collisions.
            if (prior is not null && next is not null &&
                !NodeIds(prior).SequenceEqual(NodeIds(next), StringComparer.Ordinal)) return false;
            try { V2SemanticValidator.ValidateChart(patch.Changes, requireMainJudgement: false); }
            catch (V2DiagnosticException) { return false; } // Preserve full-chart diagnostic pointers.
        }
        if (deleted) _rows.RemoveAt(index);
        else
        {
            var replacement = new Row(current[index], current[index].Revision, next!);
            if (added) _rows.Insert(index, replacement);
            else _rows[index] = replacement;
        }
        _externalMutationVersion = externalMutationVersion;
        return true;
    }

    private static IEnumerable<string> NodeIds(V2Note note) =>
        note is V2PathNote path ? path.Nodes.Select(n => n.Id) : [];

    private static bool Keys(IReadOnlyList<V3MotionKey> a, IReadOnlyList<V3MotionKey> b) =>
        a.Count == b.Count && (a.Count == 0 || a.SequenceEqual(b));

    private static bool Matches(ReadOnlySpan<Row> rows, ReadOnlySpan<EditableNote> notes)
    {
        for (var i = 0; i < rows.Length; ++i)
        {
            ref readonly var row = ref rows[i];
            var note = notes[i];
            if (!ReferenceEquals(row.Source, note) || row.Revision != note.Revision) return false;
            if (row.Simple && note.Nodes.Count == 0) continue;
            if (row.Note is V2PathNote path)
            {
                if (!SamePath(note, path)) return false;
            }
            else if (note.Nodes.Count != 0 || note.HeadPositionKeys.Count != 0) return false;
            if (!Keys(note.SpeedKeys, row.Note.SpeedKeys) || !Keys(note.PositionKeys, row.Note.PositionKeys)) return false;
        }
        return true;
    }

    private static bool SamePath(EditableNote a, V2PathNote path)
    {
        if (!Keys(a.HeadPositionKeys, path.HeadPositionKeys) || a.Nodes.Count != path.Nodes.Count) return false;
        for (var i = 0; i < a.Nodes.Count; ++i)
        {
            var x = a.Nodes[i]; var y = path.Nodes[i];
            if (x.Id != y.Id || x.Time != y.Time || x.Center != y.Center || x.Width != y.Width ||
                x.CurveToNext != y.CurveToNext || x.CustomExpr != y.CustomExpr || x.Judge != y.Judge ||
                !Keys(x.PositionKeys, y.PositionKeys)) return false;
        }
        return true;
    }
}
