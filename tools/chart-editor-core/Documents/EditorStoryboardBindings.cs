using System.Text.Json;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.ChartEditor.Core;

public enum EditorBindingEffect { None, Move, Remove, LeaveCopyUnbound, NotLoaded, Invalid, Conflict }

/// <summary>What the proposed chart operation will actually do, without changing the document or opening a script.</summary>
public sealed record EditorChartBindingImpact(EditorBindingEffect Effect, string ChartId, string? TargetId,
    string? Script, IReadOnlyList<string> OtherBindings, string? Problem = null)
{
    public bool Blocked => Effect is EditorBindingEffect.Invalid or EditorBindingEffect.NotLoaded or EditorBindingEffect.Conflict;
    internal void RequireApplicable()
    {
        if (Blocked) throw new InvalidOperationException(Problem);
    }
}

/// <summary>Byte-exact baseline and edited index for recovery/merge. Contains no authority to delete anything.</summary>
public sealed record EditorStoryboardEdit(byte[] Original, byte[] Edited);

/// <summary>Immutable projection of the optional binding index. Raw bytes are retained so Undo can restore the
/// author's exact input, not a normalized equivalent. Missing, unreadable and invalid are distinct states.</summary>
internal sealed class EditorStoryboardBindings
{
    internal static readonly EditorStoryboardBindings Absent = new(null, new(StringComparer.Ordinal), null);
    internal byte[]? Raw { get; }
    private readonly Dictionary<string, string>? _bindings;
    private readonly string? _error;

    private EditorStoryboardBindings(byte[]? raw, Dictionary<string, string>? bindings, string? error) =>
        (Raw, _bindings, _error) = (raw, bindings, error);

    internal static EditorStoryboardBindings Load(byte[]? raw, string? readError)
    {
        if (readError is not null) return new(null, null, readError);
        if (raw is null) return Absent;
        if (raw.Length > StoryboardAttachmentIndex.MaxIndexBytes)
            return new([], null, "Storyboard index exceeds the 64 KiB limit.");
        var copy = raw.ToArray();
        try { return new(copy, StoryboardAttachmentIndex.Decode(copy), null); }
        catch (IOException error) { return new(copy, null, error.Message); }
    }

    internal EditorChartBindingImpact Inspect(string id, string? target, bool copy = false)
    {
        if (_bindings is null)
            return new(Raw is null ? EditorBindingEffect.NotLoaded : EditorBindingEffect.Invalid, id, target,
                null, [], $"Cannot safely change chart bindings in {StoryboardAttachmentIndex.SourceName}: {_error}");
        if (target == id) return new(EditorBindingEffect.None, id, target, null, []);
        if (target is not null && _bindings.TryGetValue(target, out var occupied))
            return new(EditorBindingEffect.Conflict, id, target, occupied, [],
                $"Target chart ID '{target}' already has a Storyboard binding to '{occupied}'. Choose another ID.");
        if (!_bindings.TryGetValue(id, out var script)) return new(EditorBindingEffect.None, id, target, null, []);
        var others = _bindings.Where(pair => pair.Key != id && StringComparer.OrdinalIgnoreCase.Equals(pair.Value, script))
            .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray();
        return new(copy ? EditorBindingEffect.LeaveCopyUnbound : target is null ? EditorBindingEffect.Remove : EditorBindingEffect.Move,
            id, target, script, Array.AsReadOnly(others));
    }

    internal void RequireUnboundNewId(string id)
    {
        // No source chart: do not accidentally activate a pre-existing orphan index entry.
        var impact = Inspect(string.Empty, id, copy: true);
        impact.RequireApplicable();
    }

    internal EditorStoryboardBindings Apply(EditorChartBindingImpact impact)
    {
        impact.RequireApplicable();
        if (impact.Effect is not (EditorBindingEffect.Move or EditorBindingEffect.Remove)) return this;
        // The validated grammar has exactly one depth-2 object containing string properties (charts).
        // Replace a property *name* token, never a matching value or substring in another key. Retain
        // all unaffected bytes, including the author's ordering, escaping and unusually spaced JSON.
        var source = Raw!;
        var reader = new Utf8JsonReader(source);
        var previousValueEnd = -1;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 2) continue;
            var start = checked((int)reader.TokenStartIndex);
            var keyEnd = start + reader.ValueSpan.Length + 2; // quoted UTF-8 token, excluding its colon
            var matches = reader.ValueTextEquals(impact.ChartId);
            reader.Read(); // the already validated script string
            var valueEnd = checked((int)reader.BytesConsumed);
            if (!matches) { previousValueEnd = valueEnd; continue; }
            int end; byte[] replacement;
            if (impact.TargetId is { } target)
            {
                end = keyEnd;
                replacement = JsonSerializer.SerializeToUtf8Bytes(target);
            }
            else
            {
                replacement = [];
                reader.Read();
                if (reader.TokenType == JsonTokenType.PropertyName) end = checked((int)reader.TokenStartIndex); // eat following separator
                else { end = valueEnd; if (previousValueEnd >= 0) start = previousValueEnd; } // last binding: eat preceding separator
            }
            byte[] raw = [.. source.AsSpan(0, start), .. replacement, .. source.AsSpan(end)];
            return new(raw, StoryboardAttachmentIndex.Decode(raw), null); // also validates post-rename size
        }
        throw new InvalidOperationException("Reviewed Storyboard binding is no longer present.");
    }

    internal static bool SameBytes(EditorStoryboardBindings left, EditorStoryboardBindings right) =>
        ReferenceEquals(left, right) || left.Raw is { } a && right.Raw is { } b && a.AsSpan().SequenceEqual(b);
}

public sealed partial class EditorDocument
{
    private EditorStoryboardBindings _savedBindings = EditorStoryboardBindings.Absent;
    internal EditorStoryboardBindings Bindings { get; set; } = EditorStoryboardBindings.Absent;
    private bool HasStoryboardEdit => !EditorStoryboardBindings.SameBytes(Bindings, _savedBindings);

    /// <summary>Open/restore only. Supply the raw index from the same validated generation as the pack;
    /// null means known absent. A read error is not an empty binding map.</summary>
    public void LoadStoryboardIndex(byte[]? raw, string? readError = null)
    {
        if (HasStoryboardEdit || ChangeVersion != 0 || _activeAuthorSave is not null)
            throw new InvalidOperationException("Cannot replace the binding baseline of an edited document.");
        Bindings = _savedBindings = EditorStoryboardBindings.Load(raw, readError);
    }

    public EditorStoryboardEdit? CaptureStoryboardEdit() => HasStoryboardEdit
        ? new(_savedBindings.Raw!.ToArray(), Bindings.Raw!.ToArray()) : null;

    /// <summary>Only reapply edits against their exact original index. Never repair a malformed index by guessing.</summary>
    public void RestoreStoryboardIndex(byte[] original, byte[] edited)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(edited);
        if (_activeAuthorSave is not null || _undo.Count != 0 || _redo.Count != 0 || HasStoryboardEdit || _savedBindings.Raw is not { } old || !old.AsSpan().SequenceEqual(original))
            throw new InvalidOperationException("Storyboard binding baseline has changed. Review the external index before applying the draft.");
        var from = StoryboardAttachmentIndex.Decode(original);
        var to = StoryboardAttachmentIndex.Decode(edited);
        if (old.AsSpan().SequenceEqual(edited)) return;
        // Recovery is not an attachment editor. Our operations can move or drop existing assignments,
        // never invent a script, copy an assignment, or add bindings to a non-existent chart ID.
        var remaining = from.Values.GroupBy(s => s, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var chartIds = Charts.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (id, script) in to)
        {
            if (!remaining.TryGetValue(script, out var count) || count == 0 ||
                !chartIds.Contains(id) && (!from.TryGetValue(id, out var prior) || prior != script))
                throw new InvalidOperationException("Recovered bindings are not a move/removal of existing script assignments.");
            remaining[script] = count - 1;
        }
        Bindings = EditorStoryboardBindings.Load(edited, null);
        ChangeVersion++;
        UpdateDirtyState();
    }

    public EditorChartBindingImpact InspectChartRename(string id, string newId) =>
        id == newId ? new(EditorBindingEffect.None, id, newId, null, []) : Bindings.Inspect(id, newId);
    public EditorChartBindingImpact InspectChartCopy(string id, string newId) => Bindings.Inspect(id, newId, copy: true);
}
