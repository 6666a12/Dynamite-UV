using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

// Only commands whose entire chart effect is confined to one named parent may implement this.
internal interface ISingleParentEdit
{
    string ParentId { get; }
}

/// <summary>Whole parent replacements, including every path and motion key. Both peers use the
/// same exact bar/ordinal order as EditorDocument.BuildTrack.</summary>
public sealed record StageNotePatch(V2Chart Changes, string[] Removed)
{
    // Custom segments can cross tempo boundaries. Motion keys share a compilation budget.
    // A local validation must neither add nor remove a consumer of either chart-wide budget.
    public static bool Independent(V2Note note) =>
        note.SpeedKeys.Count == 0 && note.PositionKeys.Count == 0 &&
        (note is not V2PathNote path || path.CustomExpr is null && path.HeadPositionKeys.Count == 0 &&
            path.Nodes.All(n => n.CustomExpr is null && n.PositionKeys.Count == 0));

    public static bool Same(V2Note a, V2Note b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Id != b.Id || a.Type != b.Type || a.Time != b.Time || a.Center != b.Center ||
            a.Width != b.Width || a.ScrollSpeedMultiplier != b.ScrollSpeedMultiplier ||
            !a.SpeedKeys.SequenceEqual(b.SpeedKeys) || !a.PositionKeys.SequenceEqual(b.PositionKeys)) return false;
        if (a is not V2PathNote p) return b is not V2PathNote;
        if (b is not V2PathNote q || p.CurveToNext != q.CurveToNext || p.CustomExpr != q.CustomExpr ||
            !p.HeadPositionKeys.SequenceEqual(q.HeadPositionKeys) || p.Nodes.Count != q.Nodes.Count) return false;
        for (var i = 0; i < p.Nodes.Count; ++i)
        {
            var x = p.Nodes[i]; var y = q.Nodes[i];
            if (x.Id != y.Id || x.Time != y.Time || x.Center != y.Center || x.Width != y.Width ||
                x.CurveToNext != y.CurveToNext || x.CustomExpr != y.CustomExpr ||
                x.Judge != y.Judge || x.JudgeWasExplicit != y.JudgeWasExplicit ||
                !x.PositionKeys.SequenceEqual(y.PositionKeys)) return false;
        }
        return true;
    }

    public static bool SameHeader(V2Chart a, V2Chart b) => a.ChartId == b.ChartId &&
        a.FormatVersion == b.FormatVersion && a.FormatMinor == b.FormatMinor && a.AudioOffsetSec == b.AudioOffsetSec &&
        a.Bpms.SequenceEqual(b.Bpms) && a.ScrollSpeeds.SequenceEqual(b.ScrollSpeeds);

    public static int Compare(V2Note a, V2Note b) =>
        a.Time == b.Time ? string.CompareOrdinal(a.Id, b.Id) : a.Time.CompareTo(b.Time);

    public static StageNotePatch? Between(V2Chart before, V2Chart after)
    {
        if (!SameHeader(before, after)) return null;
        var removed = new List<string>();
        V2Note[] Diff(IReadOnlyList<V2Note> old, IReadOnlyList<V2Note> next)
        {
            var changed = new List<V2Note>();
            var i = 0;
            foreach (var note in next)
            {
                while (i < old.Count && Compare(old[i], note) < 0) removed.Add(old[i++].Id);
                if (i < old.Count && Compare(old[i], note) == 0)
                {
                    var previous = old[i++];
                    if (Same(previous, note)) continue;
                    removed.Add(previous.Id);
                }
                changed.Add(note);
            }
            while (i < old.Count) removed.Add(old[i++].Id);
            return changed.ToArray();
        }
        var changes = after with
        {
            NotesLeft = Diff(before.NotesLeft, after.NotesLeft),
            NotesCenter = Diff(before.NotesCenter, after.NotesCenter),
            NotesRight = Diff(before.NotesRight, after.NotesRight),
        };
        return removed.Count + changes.NotesLeft.Count + changes.NotesCenter.Count + changes.NotesRight.Count > 512
            ? null : new(changes, removed.ToArray());
    }

    public V2Chart Apply(V2Chart before)
    {
        if (!SameHeader(before, Changes)) throw new InvalidDataException("Stage patch header changed.");
        var remove = new HashSet<string>(Removed, StringComparer.Ordinal);
        IReadOnlyList<V2Note> Merge(IReadOnlyList<V2Note> old, IReadOnlyList<V2Note> edits)
        {
            var result = new List<V2Note>(old.Count + edits.Count);
            var i = 0;
            foreach (var note in old)
            {
                if (remove.Remove(note.Id)) continue;
                while (i < edits.Count && Compare(edits[i], note) < 0) result.Add(edits[i++]);
                result.Add(note);
            }
            while (i < edits.Count) result.Add(edits[i++]);
            return result;
        }
        var merged = before with
        {
            NotesLeft = Merge(before.NotesLeft, Changes.NotesLeft),
            NotesCenter = Merge(before.NotesCenter, Changes.NotesCenter),
            NotesRight = Merge(before.NotesRight, Changes.NotesRight),
        };
        if (remove.Count != 0) throw new InvalidDataException("Stage patch refers to a missing note.");
        return merged;
    }
}
