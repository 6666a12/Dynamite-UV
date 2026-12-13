using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

public enum EditorSelectionKind
{
    None,
    Note,
    PathNode,
    Bpm,
    Scroll,
}

public sealed record EditorSelection(EditorSelectionKind Kind, string? Id, EditorEntityKey? Key = null)
{
    public static EditorSelection None { get; } = new(EditorSelectionKind.None, null);
}

public enum EditorTrack
{
    Left,
    Center,
    Right,
}

/// <summary>Non-serialized identity used by editor selection and history; unlike v2 IDs it never changes on rename.</summary>
public readonly record struct EditorEntityKey(Guid Value)
{
    public static EditorEntityKey New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}

public sealed class EditableBpm
{
    public EditorEntityKey Key { get; internal set; } = EditorEntityKey.New();
    public required ExactBarTime Time { get; set; }
    public required double Bpm { get; set; }
}

public sealed class EditableScroll
{
    public EditorEntityKey Key { get; internal set; } = EditorEntityKey.New();
    public required ExactBarTime Time { get; set; }
    public required double Value { get; set; }
    public V2ScrollCurve? CurveToNext { get; set; }
    public string? CustomExpr { get; set; }

    public EditableScroll Clone() => (EditableScroll)MemberwiseClone();
    internal V2ScrollEvent ToSnapshot() => new()
    {
        Time = Time, Value = Value, CurveToNext = CurveToNext, CustomExpr = CustomExpr,
    };
}

public sealed class EditablePathNode
{
    internal Action? Mutated { get; set; }
    public EditorEntityKey Key { get; internal set; } = EditorEntityKey.New();
    private string _id = null!; private ExactBarTime _time; private double _center, _width;
    private V2PathCurve? _curve; private string? _expr; private bool? _judge;
    private IReadOnlyList<V3MotionKey> _keys = [];
    public required string Id { get => _id; set { _id = value; Mutated?.Invoke(); } }
    public required ExactBarTime Time { get => _time; set { _time = value; Mutated?.Invoke(); } }
    public required double Center { get => _center; set { _center = value; Mutated?.Invoke(); } }
    public required double Width { get => _width; set { _width = value; Mutated?.Invoke(); } }
    public V2PathCurve? CurveToNext { get => _curve; set { _curve = value; Mutated?.Invoke(); } }
    public string? CustomExpr { get => _expr; set { _expr = value; Mutated?.Invoke(); } }
    public bool? Judge { get => _judge; set { _judge = value; Mutated?.Invoke(); } }
    public IReadOnlyList<V3MotionKey> PositionKeys { get => _keys; set { _keys = value; Mutated?.Invoke(); } }
    internal EditablePathNode Clone() => new()
    {
        Key = Key, Id = Id, Time = Time, Center = Center, Width = Width, CurveToNext = CurveToNext,
        CustomExpr = CustomExpr, Judge = Judge, PositionKeys = PositionKeys.ToArray(),
    };
}

public sealed class EditableNote
{
    internal Action? Mutated { get; set; }
    internal Action? IdChanged { get; set; }
    public EditorEntityKey Key { get; internal set; } = EditorEntityKey.New();
    // Scalar edits invalidate comparisons with a detached row. Child lists and motion
    // key arrays can also be modified in place, so the baseline checks them separately.
    [System.Text.Json.Serialization.JsonIgnore]
    public long Revision { get; private set; }
    private string _id = null!;
    private V2NoteType _type;
    private EditorTrack _track;
    private ExactBarTime _time;
    private double _center;
    private double _width;
    private double _scrollSpeedMultiplier = 1.0;
    private V2PathCurve? _curveToNext;
    private string? _customExpr;
    private IReadOnlyList<V3MotionKey> _speedKeys = [];
    private IReadOnlyList<V3MotionKey> _positionKeys = [];
    private IReadOnlyList<V3MotionKey> _headPositionKeys = [];

    public required string Id { get => _id; set { _id = value; ++Revision; Mutated?.Invoke(); IdChanged?.Invoke(); } }
    public required V2NoteType Type { get => _type; set { _type = value; ++Revision; Mutated?.Invoke(); } }
    public required EditorTrack Track { get => _track; set { _track = value; ++Revision; Mutated?.Invoke(); } }
    public required ExactBarTime Time { get => _time; set { _time = value; ++Revision; Mutated?.Invoke(); } }
    public required double Center { get => _center; set { _center = value; ++Revision; Mutated?.Invoke(); } }
    public required double Width { get => _width; set { _width = value; ++Revision; Mutated?.Invoke(); } }
    public double ScrollSpeedMultiplier { get => _scrollSpeedMultiplier; set { _scrollSpeedMultiplier = value; ++Revision; Mutated?.Invoke(); } }
    public V2PathCurve? CurveToNext { get => _curveToNext; set { _curveToNext = value; ++Revision; Mutated?.Invoke(); } }
    public string? CustomExpr { get => _customExpr; set { _customExpr = value; ++Revision; Mutated?.Invoke(); } }
    public IReadOnlyList<V3MotionKey> SpeedKeys { get => _speedKeys; set { _speedKeys = value; ++Revision; Mutated?.Invoke(); } }
    public IReadOnlyList<V3MotionKey> PositionKeys { get => _positionKeys; set { _positionKeys = value; ++Revision; Mutated?.Invoke(); } }
    public IReadOnlyList<V3MotionKey> HeadPositionKeys { get => _headPositionKeys; set { _headPositionKeys = value; ++Revision; Mutated?.Invoke(); } }
    public List<EditablePathNode> Nodes { get; } = [];

    internal void AttachMutation(Action callback)
    {
        Mutated = callback;
        foreach (var node in Nodes) node.Mutated = () => { ++Revision; callback(); };
    }

    internal void NotifyStructureChanged()
    {
        ++Revision;
        Mutated?.Invoke();
    }

    public EditableNote Clone()
    {
        var clone = new EditableNote
        {
            Key = Key,
            Id = Id,
            Type = Type,
            Track = Track,
            Time = Time,
            Center = Center,
            Width = Width,
            ScrollSpeedMultiplier = ScrollSpeedMultiplier,
            SpeedKeys = SpeedKeys.ToArray(), PositionKeys = PositionKeys.ToArray(), HeadPositionKeys = HeadPositionKeys.ToArray(),
            CurveToNext = CurveToNext,
            CustomExpr = CustomExpr,
        };
        clone.Nodes.AddRange(Nodes.Select(node => node.Clone()));
        return clone;
    }
}

public sealed class EditableChart
{
    public EditorEntityKey Key { get; internal set; } = EditorEntityKey.New();
    public required string Id { get; set; }
    public required V2Difficulty Difficulty { get; set; }
    public string? DifficultyKey { get; set; }
    public int? Level { get; set; }
    public bool Unrated { get; set; }
    public List<string> Charters { get; } = [];
    public required string File { get; set; }
    public string? Audio { get; set; }
    public V2Preview? Preview { get; set; }
    internal ChartOffsetPosition OffsetPosition { get; set; }
    public required double AudioOffsetSec
    {
        get => OffsetPosition.Seconds;
        set => OffsetPosition = ChartOffsetPosition.FromSeconds(value);
    }
    public List<EditableBpm> Bpms { get; } = [];
    public List<EditableScroll> ScrollSpeeds { get; } = [];
    public List<EditableNote> Notes { get; } = [];
    private Dictionary<string, EditableNote>? _noteIndex;
    private Dictionary<EditorEntityKey, int>? _notePositions;
    private int _indexedCount = -1;
    internal EditableNote? FindNote(string id)
    {
        if (_noteIndex is null || _indexedCount != Notes.Count)
        {
            _noteIndex = Notes.ToDictionary(note => note.Id, StringComparer.Ordinal);
            _notePositions = new(Notes.Count);
            for (var i = 0; i < Notes.Count; ++i) _notePositions.Add(Notes[i].Key, i);
            _indexedCount = Notes.Count;
        }
        return _noteIndex.GetValueOrDefault(id);
    }
    internal int FindNoteIndex(EditableNote note)
    {
        _ = FindNote(note.Id);
        return _notePositions!.GetValueOrDefault(note.Key, -1);
    }
    internal void InvalidateNoteIndex() { _noteIndex = null; _notePositions = null; _indexedCount = -1; }
    internal long MutationVersion { get; private set; }
    internal EditableNote? LastMutatedNote { get; private set; }
    internal bool StructuralMutation { get; private set; }
    internal bool MutationTrackingAttached { get; private set; }
    internal void MarkStructureChanged()
    {
        ++MutationVersion;
        StructuralMutation = true;
        InvalidateNoteIndex();
    }
    internal void ClearStructuralMutation() => StructuralMutation = false;
    internal void AttachMutation(Action callback)
    {
        MutationTrackingAttached = true;
        foreach (var note in Notes)
        {
            note.AttachMutation(() => { ++MutationVersion; LastMutatedNote = note; StructuralMutation = false; callback(); });
            note.IdChanged = InvalidateNoteIndex;
        }
    }
    internal void AttachNote(EditableNote note, Action callback)
    {
        note.AttachMutation(() => { ++MutationVersion; LastMutatedNote = note; StructuralMutation = false; callback(); });
        note.IdChanged = InvalidateNoteIndex;
    }

    public CustomCurveCache CurveCache { get; internal set; } = new();

    // An explicitly v2.1 source without Custom is legal and its existing ruleset is part of its identity.
    public int FormatVersion { get; init; } = V2Format.FormatVersion;
    internal int DeclaredMinorFloor { get; set; }
    public int FormatMinor => FormatVersion != V2Format.FormatVersion ? 0 : DeclaredMinorFloor != 0 || ScrollSpeeds.Exists(s => s.CurveToNext == V2ScrollCurve.Custom) ||
        Notes.Exists(n => n.CurveToNext == V2PathCurve.Custom || n.Nodes.Exists(p => p.CurveToNext == V2PathCurve.Custom))
            ? V2Format.CustomCurvesMinor : 0;

    public EditableChart Clone()
    {
        var clone = new EditableChart
        {
            Key = Key, FormatVersion = FormatVersion, DeclaredMinorFloor = DeclaredMinorFloor, CurveCache = CurveCache.Fork(),
            Id = Id, Difficulty = Difficulty, DifficultyKey = DifficultyKey, Level = Level,
            Unrated = Unrated, File = File, Audio = Audio, Preview = Preview,
            AudioOffsetSec = AudioOffsetSec, OffsetPosition = OffsetPosition,
        };
        clone.Charters.AddRange(Charters);
        clone.Bpms.AddRange(Bpms.Select(item => new EditableBpm { Key = item.Key, Time = item.Time, Bpm = item.Bpm }));
        clone.ScrollSpeeds.AddRange(ScrollSpeeds.Select(item => item.Clone()));
        clone.Notes.AddRange(Notes.Select(item => item.Clone()));
        return clone;
    }
}

public sealed partial class EditorDocument
{
    /// <summary>DynaMaker's default magnetic grid: 1/16 of a chart bar. Single source for the
    /// document default, the canvas reset shortcut and the new-project request.</summary>
    public const int DefaultGridDivisor = 16;

    private readonly Stack<EditorHistoryEntry> _undo = new();
    private readonly Stack<EditorHistoryEntry> _redo = new();
    private int _historyPosition;
    private int _savedHistoryPosition;
    private bool _hasUnsavedMediaSettings;
    private int _nextId = 1;
    // Lazily rebuilt note/node ID cache. Every mutation entry point (Execute/Undo/Redo and
    // InsertChart/RemoveChart) invalidates it; never mutate note/node IDs outside those paths.
    private HashSet<string>? _allIds;
    private ChartOffsetNudge? _activeOffsetNudge;

    public string? PackageDirectory { get; private set; }
    /// <summary>Minor version of the last opened or successfully written package, not the live edits.</summary>
    public int SourceFormatMinor { get; private set; }
    public int FormatVersion { get; private init; } = V2Format.FormatVersion;
    private int _declaredPackMinorFloor;
    public int FormatMinor => FormatVersion != V2Format.FormatVersion ? 0 : _declaredPackMinorFloor != 0 || Charts.Exists(chart => chart.FormatMinor != 0)
        ? V2Format.CustomCurvesMinor : 0;
    public required string PackId { get; set; }
    public required long Revision { get; set; }
    public required string Title { get; set; }
    public required string Artist { get; set; }
    public string? Audio { get; set; }
    public string? Cover { get; set; }
    public V2Preview? Preview { get; set; }
    public List<EditableChart> Charts { get; } = [];
    internal sealed record EditorPendingMedia(string Source, long Revision);
    private long _nextMediaRevision;
    private readonly Dictionary<string, EditorPendingMedia> _pendingResourceReplacements = new(StringComparer.OrdinalIgnoreCase);
    public string SelectedChartId { get; private set; } = string.Empty;
    public EditorSelection Selection { get; private set; } = EditorSelection.None;
    public int GridDivisor { get; set; } = DefaultGridDivisor;
    public bool SnapEnabled { get; set; } = true;
    public bool IsUnpersisted { get; private set; }
    public bool HasUnsavedChanges { get; private set; }
    public bool IsDirty => HasUnsavedChanges;
    public long ChangeVersion { get; private set; }
    private bool _executingCommand;
    internal long ExternalMutationVersion { get; private set; }
    private void NoteMutated()
    {
        if (!_executingCommand) ++ExternalMutationVersion;
    }
    private void AttachChartMutations(EditableChart chart) => chart.AttachMutation(NoteMutated);
    internal void AttachNoteMutations(EditableNote note) => SelectedChart.AttachNote(note, NoteMutated);
    public IReadOnlyList<V2ExternalResourceMapping> PendingResourceReplacements =>
        _pendingResourceReplacements.Select(item => new V2ExternalResourceMapping(item.Value.Source, item.Key)).ToArray();

    public EditableChart SelectedChart => Charts.Single(chart => chart.Id == SelectedChartId);
    public bool CanUndo => CanUndoRecordedCommand || _activeOffsetNudge?.HasChange == true;
    public bool CanRedo => CanRedoRecordedCommand && _activeOffsetNudge?.HasChange != true;

    public static EditorDocument FromPackage(string? packageDirectory, V2Pack pack,
        IReadOnlyDictionary<string, V2Chart> charts, int? persistedMinor = null)
    {
        var document = new EditorDocument
        {
            PackageDirectory = packageDirectory,
            FormatVersion = pack.FormatVersion,
            SourceFormatMinor = packageDirectory is null ? 0 : persistedMinor ?? pack.FormatMinor,
            PackId = pack.Id,
            Revision = pack.Revision,
            Title = pack.Title,
            Artist = pack.Artist,
            Audio = pack.Audio,
            Cover = pack.Cover,
            Preview = pack.Preview,
        };
        foreach (var entry in pack.Charts)
        {
            if (!charts.TryGetValue(entry.Id, out var chart))
                throw new InvalidOperationException($"Chart '{entry.Id}' is missing from editor load data.");
            if (chart.FormatVersion != pack.FormatVersion)
                throw new InvalidOperationException($"Chart '{entry.Id}' must use the same major format version as its package.");
            var editable = new EditableChart
            {
                FormatVersion = chart.FormatVersion,
                CurveCache = CustomCurveCache.For(chart).Fork(),
                Id = entry.Id,
                Difficulty = entry.Difficulty,
                DifficultyKey = entry.DifficultyKey,
                Level = entry.Level,
                Unrated = entry.Unrated,
                File = entry.File,
                Audio = entry.Audio,
                Preview = entry.Preview,
                AudioOffsetSec = chart.AudioOffsetSec,
            };
            editable.Charters.AddRange(entry.Charters);
            editable.Bpms.AddRange(chart.Bpms.Select(item => new EditableBpm
            {
                Time = item.Time,
                Bpm = item.Bpm,
            }));
            editable.ScrollSpeeds.AddRange(chart.ScrollSpeeds.Select(item => new EditableScroll
            {
                Time = item.Time,
                Value = item.Value,
                CurveToNext = item.CurveToNext, CustomExpr = item.CustomExpr,
            }));
            editable.Notes.AddRange(ToEditableNotes(chart.NotesLeft, EditorTrack.Left));
            editable.Notes.AddRange(ToEditableNotes(chart.NotesCenter, EditorTrack.Center));
            editable.Notes.AddRange(ToEditableNotes(chart.NotesRight, EditorTrack.Right));
            if (editable.FormatMinor == 0) editable.DeclaredMinorFloor = chart.FormatMinor;
            document.Charts.Add(editable);
            document.AttachChartMutations(editable);
        }
        if (document.FormatMinor == 0) document._declaredPackMinorFloor = pack.FormatMinor;
        document.SelectedChartId = document.Charts[0].Id;
        document._nextId = document.AllIds().Select(TrailingNumber).DefaultIfEmpty(0).Max() + 1;
        document.IsUnpersisted = packageDirectory is null;
        document.InitializeAuthorSource(pack);
        document.UpdateDirtyState();
        return document;
    }

    public void SelectChart(string id)
    {
        if (!Charts.Any(chart => chart.Id == id))
            throw new KeyNotFoundException($"Chart '{id}' is not open.");
        if (id != SelectedChartId) EndChartOffsetNudge();
        SelectedChartId = id;
        Selection = EditorSelection.None;
    }

    public ChartOffsetNudge BeginChartOffsetNudge()
    {
        EndChartOffsetNudge();
        return _activeOffsetNudge = new ChartOffsetNudge(this, SelectedChart);
    }

    internal void OffsetStepApplied()
    {
        ChangeVersion++;
        UpdateDirtyState();
    }

    public void EndChartOffsetNudge()
    {
        if (_activeOffsetNudge is not { } nudge) return;
        _activeOffsetNudge = null;
        if (nudge.Finish() is { } command) RecordCommand(command, nudge.ChartId);
        UpdateDirtyState();
    }

    /// <summary>Normalizes legacy serialized IDs to stable keys at the document boundary.</summary>
    public void Select(EditorSelection selection)
    {
        if (selection.Kind == EditorSelectionKind.None || selection.Key is not null)
        {
            Selection = selection;
            return;
        }
        var key = selection.Kind switch
        {
            EditorSelectionKind.Note => SelectedChart.Notes.SingleOrDefault(item => item.Id == selection.Id)?.Key,
            EditorSelectionKind.PathNode => SelectedChart.Notes.SelectMany(item => item.Nodes)
                .SingleOrDefault(item => item.Id == selection.Id)?.Key,
            EditorSelectionKind.Bpm => ExactBarTimeText.TryParse(selection.Id ?? string.Empty, out var bpmTime)
                ? SelectedChart.Bpms.SingleOrDefault(item => item.Time == bpmTime)?.Key : null,
            EditorSelectionKind.Scroll => ExactBarTimeText.TryParse(selection.Id ?? string.Empty, out var scrollTime)
                ? SelectedChart.ScrollSpeeds.SingleOrDefault(item => item.Time == scrollTime)?.Key : null,
            _ => null,
        };
        Selection = selection with { Key = key };
    }

    internal void SetPendingResource(string packageRelativePath, string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(packageRelativePath) || string.IsNullOrWhiteSpace(sourcePath))
            throw new ArgumentException("Resource paths cannot be empty.");
        _pendingResourceReplacements[packageRelativePath] = new(Path.GetFullPath(sourcePath), checked(++_nextMediaRevision));
    }

    internal void RemovePendingResource(string packageRelativePath) =>
        _pendingResourceReplacements.Remove(packageRelativePath);

    internal EditorPendingMedia? GetPendingMedia(string slot) => _pendingResourceReplacements.GetValueOrDefault(slot);

    internal void RestorePendingMedia(string slot, EditorPendingMedia? import)
    {
        // Undo/rollback restores this exact selection, rather than re-reading the picker path
        // as a new import. Keep the allocation counter monotonic for future selections.
        if (import is null) RemovePendingResource(slot);
        else _pendingResourceReplacements[slot] = import;
    }

    internal string? GetPendingResource(string packageRelativePath) => GetPendingMedia(packageRelativePath)?.Source;

    internal long PendingResourceRevision(string slot) => GetPendingMedia(slot)?.Revision ?? 0;

    internal void InsertChart(int index, EditableChart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (chart.FormatVersion != FormatVersion)
            throw new InvalidOperationException("A difficulty must use the package's format version.");
        if (index < 0 || index > Charts.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (Charts.Any(item => string.Equals(item.Id, chart.Id, StringComparison.Ordinal)))
            throw new InvalidOperationException($"Chart ID '{chart.Id}' already exists.");
        if (Charts.Any(item => string.Equals(item.File, chart.File, StringComparison.Ordinal)))
            throw new InvalidOperationException($"Chart file '{chart.File}' is already used.");
        var copy = chart.Clone();
        Charts.Insert(index, copy);
        AttachChartMutations(copy);
        _allIds = null;
    }

    internal (EditableChart Chart, int Index) RemoveChart(string id)
    {
        if (Charts.Count <= 1)
            throw new InvalidOperationException("A package must contain at least one Chart.");
        var index = Charts.FindIndex(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        if (index < 0)
            throw new KeyNotFoundException($"Chart '{id}' is not open.");
        var removed = Charts[index].Clone();
        Charts.RemoveAt(index);
        _allIds = null;
        if (SelectedChartId == id)
            SelectChart(Charts[Math.Min(index, Charts.Count - 1)].Id);
        return (removed, index);
    }

    internal int MoveChart(string id, int destinationIndex)
    {
        var currentIndex = Charts.FindIndex(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        if (currentIndex < 0)
            throw new KeyNotFoundException($"Chart '{id}' is not open.");
        if (destinationIndex < 0 || destinationIndex >= Charts.Count)
            throw new ArgumentOutOfRangeException(nameof(destinationIndex));
        if (currentIndex == destinationIndex)
            return currentIndex;
        var chart = Charts[currentIndex];
        Charts.RemoveAt(currentIndex);
        Charts.Insert(destinationIndex, chart);
        return currentIndex;
    }

    public ExactBarTime Snap(ExactBarTime time)
    {
        if (!SnapEnabled)
            return time;
        if (GridDivisor <= 0)
            throw new InvalidOperationException("Grid divisor must be positive.");
        return EditorGeometry.Snap(time, GridDivisor);
    }

    public string AllocateId(string prefix)
    {
        _allIds ??= new HashSet<string>(AllIds(), StringComparer.Ordinal);
        while (true)
        {
            var id = $"{prefix}-{_nextId++:D4}";
            if (!_allIds.Contains(id))
                return id;
        }
    }

    public void Execute(IEditorCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        EndChartOffsetNudge();
        var chartId = SelectedChartId;
        ExecuteValidated(command);
        ChangeVersion++;
        TrackParentEdit(command, undo: false);
        RecordCommand(command, chartId);
        CancelReusedMediaRequests();
        UpdateDirtyState();
    }

    internal void ApplyPackageSettings(IEditorCommand? media, IEditorCommand? history)
    {
        if (media is null)
        {
            if (history is not null) Execute(history);
            return;
        }

        EndChartOffsetNudge();
        var chartId = SelectedChartId;
        // Apply and validate the exact requested combination, rolling back both on failure.
        // Only the authoring part is retained after the transaction succeeds.
        ExecuteValidated(history is null ? media : new CompositeEditorCommand(media, history));
        if (history is not null) RecordCommand(history, chartId);
        _hasUnsavedMediaSettings = true;
        ChangeVersion++;
        CancelReusedMediaRequests();
        UpdateDirtyState();
    }

    private void ExecuteValidated(IEditorCommand command)
    {
        var owner = SelectedChart;
        var chartId = owner.Id;
        var selection = Selection;
        var previous = owner.CurveCache;
        var candidates = previous.ForkForCommand();
        owner.CurveCache = candidates;
        try
        {
            _executingCommand = true;
            try { command.Execute(this); }
            finally { _executingCommand = false; }
            // Individual path/Scroll edits can all be valid but their combined chart may
            // exceed the strict limit. Never publish history or an unusable stage snapshot.
            var current = SelectedChart;
            var minor = current.FormatMinor;
            try
            {
                ValidateReservedMediaReferences();
                if (current.FormatVersion != V2Format.FormatVersion || minor != 0)
                    ValidateEditedChart(current, command);
                else _validatedNotes = null;
            }
            catch
            {
                command.Undo(this);
                if (SelectedChartId != chartId) SelectChart(chartId);
                Select(selection);
                throw;
            }
            // Drop stale tables on downgrade; keep only validated entries on success.
            previous = ReferenceEquals(current, owner) && current.FormatVersion == V2Format.FormatVersion && minor == 0 ? new() : candidates.Fork();
        }
        finally
        {
            owner.CurveCache = previous;
            _allIds = null;
        }
    }

    private void RecordCommand(IEditorCommand command, string chartId)
    {
        _undo.Push(new EditorHistoryEntry(command, chartId));
        if (_redo.Count > 0 && _savedHistoryPosition > _historyPosition)
            _savedHistoryPosition = -1;
        _redo.Clear();
        _historyPosition++;
    }

    private EditorNoteBaseline? _validatedNotes;

    private void ValidateEditedChart(EditableChart chart, IEditorCommand command)
    {
        if (_validatedNotes is not null && command is ISingleParentEdit edit &&
            BuildParentPatch(chart, edit.ParentId, command is AddNoteCommand, command is DeleteNoteCommand) is { } patch &&
            _validatedNotes.Advance(chart, patch, validate: true, ExternalMutationVersion))
        {
            chart.ClearStructuralMutation();
            return;
        }
        var snapshot = BuildChartSnapshot(chart.Id);
        V2SemanticValidator.ValidateChart(snapshot, requireMainJudgement: false);
        _validatedNotes = snapshot.NotesLeft.Count + snapshot.NotesCenter.Count + snapshot.NotesRight.Count == chart.Notes.Count
            ? new(chart, snapshot, ExternalMutationVersion) : null;
        chart.ClearStructuralMutation();
    }

    public void Undo()
    {
        EndChartOffsetNudge();
        if (!CanUndoRecordedCommand)
            return;
        var entry = _undo.Peek();
        var priorChart = SelectedChartId;
        var priorSelection = Selection;
        if (Charts.Any(chart => chart.Id == entry.ChartId))
            SelectChart(entry.ChartId);
        try
        {
            _executingCommand = true;
            try { entry.Command.Undo(this); }
            finally { _executingCommand = false; }
            try { ValidateReservedMediaReferences(); }
            catch
            {
                _executingCommand = true;
                try { entry.Command.Execute(this); }
                finally { _executingCommand = false; }
                SelectChart(priorChart);
                Select(priorSelection);
                throw;
            }
        }
        finally
        {
            _allIds = null;
        }
        _undo.Pop();
        _redo.Push(entry);
        ChangeVersion++;
        TrackParentEdit(entry.Command, undo: true);
        _historyPosition--;
        CancelReusedMediaRequests();
        UpdateDirtyState();
    }

    public void Redo()
    {
        EndChartOffsetNudge();
        if (!CanRedoRecordedCommand)
            return;
        var entry = _redo.Peek();
        if (Charts.Any(chart => chart.Id == entry.ChartId))
            SelectChart(entry.ChartId);
        ExecuteValidated(entry.Command);
        _redo.Pop();
        ChangeVersion++;
        TrackParentEdit(entry.Command, undo: false);
        _undo.Push(entry);
        _historyPosition++;
        CancelReusedMediaRequests();
        UpdateDirtyState();
    }

    internal void CompleteSave(string directory, long version, int savedMinor, IReadOnlyDictionary<string,long> savedImports)
    {
        foreach (var (slot, revision) in savedImports)
            if (PendingResourceRevision(slot) == revision) _pendingResourceReplacements.Remove(slot);
        PackageDirectory = Path.GetFullPath(directory);
        SourceFormatMinor = savedMinor;
        IsUnpersisted = false;
        var savedCurrentVersion = ChangeVersion == version;
        _savedHistoryPosition = savedCurrentVersion ? _historyPosition : -1;
        if (savedCurrentVersion) _hasUnsavedMediaSettings = false;
        UpdateDirtyState();
    }

    public void MarkSaved(string packageDirectory)
    {
        EndChartOffsetNudge();
        ArgumentException.ThrowIfNullOrWhiteSpace(packageDirectory);
        PackageDirectory = Path.GetFullPath(packageDirectory);
        SourceFormatMinor = FormatMinor;
        IsUnpersisted = false;
        _savedHistoryPosition = _historyPosition;
        _hasUnsavedMediaSettings = false;
        UpdateDirtyState();
    }

    private void UpdateDirtyState() => HasUnsavedChanges = IsUnpersisted || _hasUnsavedMediaSettings ||
        _historyPosition != _savedHistoryPosition || _activeOffsetNudge?.HasChange == true || HasStoryboardEdit;

    internal EditableNote RequireNote(string id) => SelectedChart.Notes.Single(note => note.Id == id);
    internal EditablePathNode RequirePathNode(string noteId, string nodeId) =>
        RequireNote(noteId).Nodes.Single(node => node.Id == nodeId);
    internal EditableBpm RequireBpm(ExactBarTime time) => SelectedChart.Bpms.Single(item => item.Time == time);
    internal EditableScroll RequireScroll(ExactBarTime time) =>
        SelectedChart.ScrollSpeeds.Single(item => item.Time == time);

    internal void RequireChartWideIdAvailable(string id, string? exceptId = null)
    {
        if (id == exceptId) return;
        foreach (var note in SelectedChart.Notes)
        {
            if (note.Id == id || note.Nodes.Exists(node => node.Id == id))
                throw new InvalidOperationException($"Chart object ID '{id}' already exists.");
        }
    }

    public V2Pack BuildPackSnapshot() => new()
    {
        Id = PackId,
        FormatVersion = FormatVersion,
        FormatMinor = FormatMinor,
        Revision = Revision,
        Title = Title,
        Artist = Artist,
        Audio = Audio,
        Cover = Cover,
        Preview = Preview,
        Charts = Charts.Select(chart => new V2ChartEntry
        {
            Id = chart.Id,
            Difficulty = chart.Difficulty,
            DifficultyKey = chart.DifficultyKey,
            Level = chart.Level,
            Unrated = chart.Unrated,
            Charters = chart.Charters.ToArray(),
            File = chart.File,
            Audio = chart.Audio,
            Preview = chart.Preview,
        }).ToArray(),
    };

    public V2Chart BuildChartSnapshot(string id) => BuildChartSnapshot(id, isolateCache: false);
    /// <summary>Detached graph and curve cache: a background encoder never touches live authoring state.</summary>
    public V2Chart BuildStageSnapshot(string id) => BuildChartSnapshot(id, isolateCache: true);

    private EditorNoteBaseline? _publishedNotes;
    private long _publishedVersion;
    public V2Chart CaptureStageBaseline()
    {
        var snapshot = BuildStageSnapshot(SelectedChartId);
        _publishedNotes = new(SelectedChart, snapshot, ExternalMutationVersion);
        _publishedVersion = ChangeVersion;
        return snapshot;
    }

    private (long Version, EditorEntityKey Chart, string Id, bool Added, bool Deleted)? _parentEdit;

    private void TrackParentEdit(IEditorCommand command, bool undo)
    {
        _parentEdit = command is ISingleParentEdit edit
            ? (ChangeVersion, SelectedChart.Key, edit.ParentId,
                undo ? command is DeleteNoteCommand : command is AddNoteCommand,
                undo ? command is AddNoteCommand : command is DeleteNoteCommand)
            : null;
    }

    public StageNotePatch? BuildStagePatch(long previousVersion)
    {
        if (_parentEdit is not { } edit || edit.Version != ChangeVersion || previousVersion != ChangeVersion - 1 ||
            edit.Chart != SelectedChart.Key || _publishedNotes is null || _publishedVersion != previousVersion) return null;
        var patch = BuildParentPatch(SelectedChart, edit.Id, edit.Added, edit.Deleted);
        if (patch is null || !_publishedNotes.Advance(SelectedChart, patch, validate: false, ExternalMutationVersion)) return null;
        _publishedVersion = ChangeVersion;
        return patch;
    }

    private StageNotePatch? BuildParentPatch(EditableChart chart, string id, bool added, bool deleted)
    {
        var changes = BuildHeader(chart);
        if (!deleted)
        {
            var parent = chart.FindNote(id);
            if (parent is null) return null;
            var note = ToSnapshot(parent);
            changes = parent.Track switch
            {
                EditorTrack.Left => changes with { NotesLeft = [note] },
                EditorTrack.Center => changes with { NotesCenter = [note] },
                EditorTrack.Right => changes with { NotesRight = [note] },
                _ => null,
            };
            if (changes is null) return null;
        }
        return new(chart.CurveCache.Fork().Attach(changes), added ? [] : [id]);
    }

    private V2Chart BuildChartSnapshot(string id, bool isolateCache)
    {
        var chart = Charts.Single(item => item.Id == id);
        return (isolateCache ? chart.CurveCache.Fork() : chart.CurveCache).Attach(BuildHeader(chart) with
        {
            NotesLeft = BuildTrack(chart, EditorTrack.Left),
            NotesCenter = BuildTrack(chart, EditorTrack.Center),
            NotesRight = BuildTrack(chart, EditorTrack.Right),
        });
    }

    private static V2Chart BuildHeader(EditableChart chart) => new()
    {
        ChartId = chart.Id,
        FormatVersion = chart.FormatVersion,
        FormatMinor = chart.FormatMinor,
        AudioOffsetSec = chart.AudioOffsetSec,
        Bpms = chart.Bpms.OrderBy(item => item.Time)
            .Select(item => new V2BpmEvent(item.Time, item.Bpm)).ToArray(),
        ScrollSpeeds = chart.ScrollSpeeds.OrderBy(item => item.Time)
            .Select(item => item.ToSnapshot()).ToArray(),
        NotesLeft = [], NotesCenter = [], NotesRight = [],
    };

    public IReadOnlyDictionary<string, V2Chart> BuildAllChartSnapshots() => Charts.ToDictionary(
        chart => chart.Id,
        chart => BuildChartSnapshot(chart.Id, isolateCache: true),
        StringComparer.Ordinal);

    private static IReadOnlyList<V2Note> BuildTrack(EditableChart chart, EditorTrack track) => chart.Notes
        .Where(note => note.Track == track)
        .OrderBy(note => note.Time)
        .ThenBy(note => note.Id, StringComparer.Ordinal)
        .Select(ToSnapshot)
        .ToArray();

    internal static V2Note ToSnapshot(EditableNote note)
    {
        if (note.Type is not (V2NoteType.Hold or V2NoteType.Mixer))
        {
            if (note.CustomExpr is not null || note.CurveToNext is not null || note.Nodes.Count != 0 || note.HeadPositionKeys.Count != 0)
                throw new InvalidOperationException($"Non-path note '{note.Id}' has path data.");
            return new V2BasicNote
            {
                Id = note.Id,
                Type = note.Type,
                Time = note.Time,
                Center = note.Center,
                Width = note.Width,
                ScrollSpeedMultiplier = note.ScrollSpeedMultiplier, SpeedKeys = note.SpeedKeys.ToArray(), PositionKeys = note.PositionKeys.ToArray(),
            };
        }
        var nodes = note.Nodes.Select((node, index) => new V2PathNode
        {
            Id = node.Id,
            Time = node.Time,
            Center = node.Center,
            Width = node.Width,
            CurveToNext = node.CurveToNext, CustomExpr = node.CustomExpr,
            PositionKeys = node.PositionKeys.ToArray(),
            Judge = note.Type == V2NoteType.Hold ? node.Judge : null,
            JudgeWasExplicit = note.Type == V2NoteType.Hold &&
                (node.Judge is not null || index + 1 == note.Nodes.Count),
        }).ToArray();
        return new V2PathNote
        {
            Id = note.Id,
            Type = note.Type,
            Time = note.Time,
            Center = note.Center,
            Width = note.Width,
            ScrollSpeedMultiplier = note.ScrollSpeedMultiplier, SpeedKeys = note.SpeedKeys.ToArray(), PositionKeys = note.PositionKeys.ToArray(),
            CurveToNext = note.CurveToNext, CustomExpr = note.CustomExpr,
            HeadPositionKeys = note.HeadPositionKeys.ToArray(),
            Nodes = nodes,
        };
    }

    private static IEnumerable<EditableNote> ToEditableNotes(IReadOnlyList<V2Note> source, EditorTrack track)
    {
        foreach (var note in source)
        {
            var editable = new EditableNote
            {
                Id = note.Id,
                Type = note.Type,
                Track = track,
                Time = note.Time,
                Center = note.Center,
                Width = note.Width,
                ScrollSpeedMultiplier = note.ScrollSpeedMultiplier, SpeedKeys = note.SpeedKeys.ToArray(), PositionKeys = note.PositionKeys.ToArray(),
                HeadPositionKeys = (note as V2PathNote)?.HeadPositionKeys.ToArray() ?? [],
                CurveToNext = (note as V2PathNote)?.CurveToNext,
                CustomExpr = (note as V2PathNote)?.CustomExpr,
            };
            if (note is V2PathNote pathNote)
            {
                foreach (var node in pathNote.Nodes)
                {
                    editable.Nodes.Add(new EditablePathNode
                    {
                        Id = node.Id,
                        Time = node.Time,
                        Center = node.Center,
                        Width = node.Width,
                        CurveToNext = node.CurveToNext, CustomExpr = node.CustomExpr,
                        PositionKeys = node.PositionKeys.ToArray(),
                        Judge = node.Judge,
                    });
                }
            }
            yield return editable;
        }
    }

    private IEnumerable<string> AllIds()
    {
        foreach (var chart in Charts)
        foreach (var note in chart.Notes)
        {
            yield return note.Id;
            foreach (var node in note.Nodes) yield return node.Id;
        }
    }

    private sealed record EditorHistoryEntry(IEditorCommand Command, string ChartId);

    private static int TrailingNumber(string id)
    {
        var digits = new string(id.Reverse().TakeWhile(char.IsAsciiDigit).Reverse().ToArray());
        return int.TryParse(digits, out var value) ? value : 0;
    }
}
