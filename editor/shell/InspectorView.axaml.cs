using System.Globalization;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class InspectorView : UserControl
{
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private EditorDocument? _document;
    private IReadOnlyList<string> _ids = Array.Empty<string>();
    private string? _primary;
    private readonly record struct PointTarget(EditorEntityKey Chart, EditorEntityKey Point);
    private readonly record struct SpeedTarget(EditorEntityKey Chart, EditorEntityKey Primary, string Members);
    private readonly record struct GeometryFields(string Time, string Width, string Center);
    private readonly RegularEditDraft<PointTarget, GeometryFields, GeometryFields> _geometry;
    private readonly RegularEditDraft<PointTarget, (int Type, int Track), (int Type, int Track)> _kind;
    private readonly RegularEditDraft<PointTarget, bool, bool> _judge;
    private readonly RegularEditDraft<SpeedTarget, string, string> _speed;
    private readonly Action _draftsChanged;
    internal event Action? SubmissionDraftsChanged;

    public Func<string, double, string?>? SpeedCommitRequested { get; set; }
    public Func<string, string?, ExactBarTime, double, double, string?>? GeometryCommitRequested { get; set; }
    public Func<string, V2NoteType, EditorTrack, string?>? NoteKindCommitRequested { get; set; }
    public Func<string, string, bool, string?>? HoldJudgeCommitRequested { get; set; }

    public Func<EditorDocument, EditableNote, EditablePathNode?, V3EditorMotionTrack,
        IReadOnlyList<V3MotionKey>, string?>? MotionApplyRequested { get; set; }
    public Func<EditorBatchEdit, string?>? BatchEditRequested { get; set; }
    public event Action<string>? BatchLocateRequested;
    public Func<string, string?, V2PathCurve, string?, string?>? CurveChangeRequested { get; set; }
    internal CustomCurveEditor Formula => C<CustomCurveEditor>("PathFormula");
    internal bool HasSubmissionDraft => _geometry.HasDraft() || _kind.HasDraft() || _judge.HasDraft() ||
        _speed.HasDraft() || Formula.HasSubmissionDraft || C<SelectionInspectorView>("BatchInspector").HasSubmissionDraft ||
        C<V3MotionInspectorView>("V3MotionEditor").HasSubmissionDraft;
    internal void DiscardSubmissionDrafts()
    {
        UpdateInspector();
        _geometry.DiscardAll(); _kind.DiscardAll(); _judge.DiscardAll(); _speed.DiscardAll();
        Formula.DiscardSubmissionDrafts();
        C<SelectionInspectorView>("BatchInspector").DiscardSubmissionDrafts();
        C<V3MotionInspectorView>("V3MotionEditor").DiscardSubmissionDrafts();
        _draftsChanged();
    }
    public event Action<int, int>? NudgeRequested;

    public InspectorView()
    {
        AvaloniaXamlLoader.Load(this);
        var bar = C<TextBox>("BarTimeValue");
        var width = C<TextBox>("WidthValue");
        var center = C<TextBox>("PositionValue");
        var type = C<ComboBox>("NoteTypeChoice");
        var track = C<ComboBox>("TrackChoice");
        var judge = C<CheckBox>("HoldJudgeValue");
        var speed = C<TextBox>("SpeedValue");
        _geometry = new(() => new(bar.Text ?? "", width.Text ?? "", center.Text ?? ""),
            fields => (bar.Text, width.Text, center.Text) = (fields.Time, fields.Width, fields.Center),
            error => ShowError("GeometryError", error));
        _kind = new(() => (type.SelectedIndex, track.SelectedIndex),
            fields => (type.SelectedIndex, track.SelectedIndex) = fields, error => ShowError("NoteKindError", error));
        _judge = new(() => judge.IsChecked == true, value => judge.IsChecked = value, error => ShowError("HoldJudgeError", error));
        _speed = new(() => speed.Text ?? "", value => speed.Text = value, error => ShowError("SpeedError", error));
        Formula.AttachChoice(C<ComboBox>("CurveChoice"));
        RegularEditKeys.Bind(CommitGeometry, ResetGeometry, bar, width, center);
        RegularEditKeys.Bind(CommitKind, ResetKind, type, track);
        RegularEditKeys.Bind(CommitHoldJudge, ResetHoldJudge, judge);
        RegularEditKeys.Bind(CommitSpeed, ResetSpeed, speed);
        RegularEditKeys.Bind(CommitCurve, ResetCurve, C<ComboBox>("CurveChoice"), Formula.Input);
        _draftsChanged = RegularEditDraftSignal.Observe(() => SubmissionDraftsChanged?.Invoke(), bar, width, center, type, track, judge, speed);
        Formula.DraftsChanged += _draftsChanged;
        var batch = this.FindControl<SelectionInspectorView>("BatchInspector")!;
        batch.SubmissionDraftsChanged += _draftsChanged;
        batch.ApplyRequested = edit => BatchEditRequested?.Invoke(edit) ?? null;
        batch.LocateRequested += id => BatchLocateRequested?.Invoke(id);
        var motionEditor = this.FindControl<V3MotionInspectorView>("V3MotionEditor")!;
        motionEditor.SubmissionDraftsChanged += _draftsChanged;
        motionEditor.ApplyRequested = (document, note, node, track, keys) =>
            MotionApplyRequested is { } apply ? apply(document, note, node, track, keys) : _text["Batch.Unavailable"];
        _text.LanguageChanged += UpdateLocalizedLabels;
        UpdateInspector();
    }

    public void ShowDocument(EditorDocument? document)
    {
        AttachDocument(document);
        _primary = document?.Selection switch
        {
            { Kind: EditorSelectionKind.Note, Id: { } id } => id,
            { Kind: EditorSelectionKind.PathNode, Id: { } nodeId } => document.SelectedChart.Notes
                .FirstOrDefault(note => note.Nodes.Any(node => node.Id == nodeId))?.Id,
            _ => null,
        };
        _ids = _primary is null ? Array.Empty<string>() : new[] { _primary };
        UpdateInspector();
    }

    public void Select(EditorDocument? document, IReadOnlyList<string> ids, string primary)
    {
        AttachDocument(document);
        _ids = ids;
        _primary = primary;
        UpdateInspector();
    }

    private void AttachDocument(EditorDocument? document)
    {
        if (ReferenceEquals(_document, document)) return;
        _document = document;
        _geometry.Clear(); _kind.Clear(); _judge.Clear(); _speed.Clear();
    }

    internal void SetSpeedForVerification(double speed)
    {
        C<TextBox>("SpeedValue").Text = Number(speed);
        CommitSpeed();
    }

    internal void SetCurveForVerification(V2PathCurve curve)
    {
        var choice = this.FindControl<ComboBox>("CurveChoice")!;
        choice.SelectedItem = choice.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, curve.ToString()));
        CommitCurve();
    }

    internal void SetHoldJudgeForVerification(bool judge)
    {
        this.FindControl<CheckBox>("HoldJudgeValue")!.IsChecked = judge;
        CommitHoldJudge();
    }

    internal void NudgeForVerification(int timeDirection, int positionDirection) =>
        NudgeRequested?.Invoke(timeDirection, positionDirection);

    internal void SetGeometryForVerification(string barTime, double center, double width)
    {
        this.FindControl<TextBox>("BarTimeValue")!.Text = barTime;
        this.FindControl<TextBox>("PositionValue")!.Text = center.ToString("R", CultureInfo.InvariantCulture);
        this.FindControl<TextBox>("WidthValue")!.Text = width.ToString("R", CultureInfo.InvariantCulture);
        CommitGeometry();
    }

    internal void SetNoteKindForVerification(V2NoteType type, EditorTrack track)
    {
        this.FindControl<ComboBox>("NoteTypeChoice")!.SelectedIndex = (int)type;
        this.FindControl<ComboBox>("TrackChoice")!.SelectedIndex = (int)track;
        CommitKind();
    }

    private T C<T>(string name) where T : Control => this.FindControl<T>(name)!;
    private bool IsMultiple => _ids.Count > 1;
    private EditableNote? SelectedNote => _primary is { } id ? _document?.SelectedChart.FindNote(id) : null;
    private EditablePathNode? SelectedNode => NodeOf(SelectedNote);
    private EditablePathNode? NodeOf(EditableNote? note) =>
        !IsMultiple && _document?.Selection is { Kind: EditorSelectionKind.PathNode, Id: { } id }
            ? note?.Nodes.SingleOrDefault(node => node.Id == id) : null;
    private static bool IsTail(EditableNote? note, EditablePathNode? node) =>
        node is not null && note is { Nodes.Count: > 0 } && node == note.Nodes[^1];
    private bool CanEditCurve => !IsMultiple && SelectedNote is { Type: V2NoteType.Hold or V2NoteType.Mixer } note &&
        !IsTail(note, SelectedNode);
    private bool CanEditHoldJudge => SelectedNote is { Type: V2NoteType.Hold } note &&
        SelectedNode is { } node && !IsTail(note, node);
    // A lone path node has editable geometry; type and track belong to its parent and are edited on the parent selection.
    private bool CanEditGeometry => !IsMultiple && SelectedNote is not null;
    private bool CanEditKind => CanEditGeometry && SelectedNode is null;
    private bool _refreshingObjects;
    public event Action<string, string?>? LocateRequested;

    private void UpdateLocalizedLabels()
    {
        var note = SelectedNote;
        UpdateLocalizedLabels(note, NodeOf(note));
    }

    private void UpdateLocalizedLabels(EditableNote? note, EditablePathNode? node)
    {
        var type = note is null ? "" : _text[$"Inspector.{note.Type}"];
        C<TextBlock>("NoteTitle").Text = IsMultiple ? _text.Format("Inspector.Notes", _ids.Count) :
            note is null ? _text["Inspector.NoSelection"] : node is null ? type :
            _text[IsTail(note, node) ? "Inspector.TailNode" : "Inspector.PathNode"];
        var meta = C<TextBlock>("NoteMeta");
        meta.IsVisible = !IsMultiple && note is not null;
        meta.Text = note is not null && meta.IsVisible
            ? (node is null ? "" : type + " · ") + _text[$"Inspector.{note.Track}Stage"] : "";
        C<TextBox>("SpeedValue").PlaceholderText = _text["Batch.Mixed"];
        C<TextBlock>("NoteIdLabel").Text = _text[node is null ? "Inspector.NoteId" : "Inspector.ParentNoteId"];
        UpdateSpatialWarnings(node?.Id);
    }

    private void UpdateInspector()
    {
        var note = SelectedNote;
        var node = NodeOf(note);
        var single = !IsMultiple && note is not null;
        var kind = single && node is null;
        var tail = IsTail(note, node);
        var outgoing = single && note!.Type is V2NoteType.Hold or V2NoteType.Mixer && !tail;
        var judge = note?.Type == V2NoteType.Hold && node is not null && !tail;
        C<StackPanel>("IdentityPanel").IsVisible = single;
        C<StackPanel>("NodeIdentity").IsVisible = node is not null;
        C<TextBox>("NoteIdValue").Text = single ? note?.Id : "";
        C<TextBox>("NodeIdValue").Text = node?.Id ?? "";
        C<StackPanel>("LocatePanel").IsVisible = !IsMultiple;
        C<StackPanel>("SinglePanel").IsVisible = single;
        C<TextBlock>("EditKeyHint").IsVisible = note is not null;
        C<StackPanel>("KindPanel").IsVisible = kind;
        C<StackPanel>("SinglePathPanel").IsVisible = outgoing || tail;
        C<StackPanel>("CurvePanel").IsVisible = outgoing;
        C<TextBlock>("TailCurveState").IsVisible = tail;
        C<StackPanel>("HoldJudgePanel").IsVisible = judge;
        C<StackPanel>("HoldTailJudgeState").IsVisible = tail && note?.Type == V2NoteType.Hold;
        var nudge = C<Expander>("ExistingBatchTools");
        nudge.IsVisible = note is not null;
        nudge.IsExpanded = single;
        var batch = C<SelectionInspectorView>("BatchInspector");
        batch.IsVisible = IsMultiple;
        batch.Show(_document, _ids);
        UpdateLocalizedLabels(note, node);
        var motion = _document?.FormatVersion == V2Format.MotionVersion;
        C<StackPanel>("SpeedPanel").IsVisible = note is not null && !motion;
        C<V3MotionInspectorView>("V3MotionEditor").IsVisible = single && motion;
        C<V3MotionInspectorView>("V3MotionEditor").Show(_document, single && motion ? note : null, single && motion ? node : null);
        C<TextBlock>("ParentSpeedHint").IsVisible = node is not null;
        BindGeometry(single ? note : null, node);
        BindKind(kind ? note : null);
        BindJudge(judge ? note : null, node);
        BindSpeed(motion ? null : note);
        ShowCurve(note, node, outgoing);
        C<ComboBox>("CurveChoice").IsEnabled = outgoing;
        C<CheckBox>("HoldJudgeValue").IsEnabled = judge;
        C<TextBox>("BarTimeValue").IsEnabled = single;
        C<TextBox>("WidthValue").IsEnabled = single;
        C<TextBox>("PositionValue").IsEnabled = single;
        C<ComboBox>("NoteTypeChoice").IsEnabled = kind;
        C<ComboBox>("TrackChoice").IsEnabled = kind;
        _draftsChanged();
    }

    private PointTarget Target(EditableNote note, EditablePathNode? node = null) =>
        new(_document!.SelectedChart.Key, node?.Key ?? note.Key);

    private static GeometryFields GeometryOf(EditableNote note, EditablePathNode? node) =>
        new(ExactBarTimeText.Format(node?.Time ?? note.Time), Number(node?.Width ?? note.Width), Number(node?.Center ?? note.Center));

    private void BindGeometry(EditableNote? note, EditablePathNode? node)
    {
        if (note is null) { _geometry.Unbind(); return; }
        var fields = GeometryOf(note, node);
        _geometry.Bind(Target(note, node), fields, fields);
    }

    private void BindKind(EditableNote? note)
    {
        if (note is null) { _kind.Unbind(); return; }
        var fields = ((int)note.Type, (int)note.Track);
        _kind.Bind(Target(note), fields, fields);
    }

    private void BindJudge(EditableNote? note, EditablePathNode? node)
    {
        if (note is null || node is null) { _judge.Unbind(); return; }
        var judge = node.Judge == true;
        _judge.Bind(Target(note, node), judge, judge);
    }

    private (SpeedTarget Target, string Baseline, EditableNote[] Members) SpeedOf(EditableNote note)
    {
        var chart = _document!.SelectedChart;
        var members = _ids.Count == 1 && _ids[0] == note.Id ? [note] :
            chart.Notes.Where(n => _ids.Contains(n.Id)).OrderBy(n => n.Key.Value).ToArray();
        return (new(chart.Key, note.Key, string.Join("/", members.Select(n => n.Key))),
            string.Join("/", members.Select(n => Number(n.ScrollSpeedMultiplier))), members);
    }

    private void BindSpeed(EditableNote? note)
    {
        if (note is null) { _speed.Unbind(); return; }
        var (target, baseline, members) = SpeedOf(note);
        var uniform = members.All(n => n.ScrollSpeedMultiplier == note.ScrollSpeedMultiplier);
        _speed.Bind(target, baseline, uniform ? Number(note.ScrollSpeedMultiplier) : "");
    }

    private void ShowCurve(EditableNote? note, EditablePathNode? node, bool outgoing)
    {
        var curve = (node is null ? note?.CurveToNext : node.CurveToNext) ?? V2PathCurve.Linear;
        Formula.ShowTarget(_document, outgoing ? node?.Key ?? note?.Key : null, node?.Id ?? note?.Id,
            curve.ToString(), node is null ? note?.CustomExpr : node.CustomExpr);
    }

    private sealed class ObjectTarget(string noteId, string? nodeId, string label) : INotifyPropertyChanged
    {
        public string NoteId { get; } = noteId;
        public string? NodeId { get; } = nodeId;
        private string _label = label;
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void SetLabel(string value)
        {
            if (_label == value) return;
            _label = value;
            PropertyChanged?.Invoke(this, new(nameof(Label)));
        }
        public string Label => _label;
        public override string ToString() => _label;
    }

    private sealed record SpatialEntry(EditableNote Source, EditorSpatialReport Report, ObjectTarget[] Targets,
        EditableNote Original, long Revision)
    {
        internal bool Matches(EditableNote note)
        {
            if (ReferenceEquals(Original, note) && Revision == note.Revision) return true;
            if (Source.Track != note.Track || Source.Id != note.Id || Source.Type != note.Type ||
                Source.Time != note.Time || Source.Center != note.Center || Source.Width != note.Width ||
                Source.CurveToNext != note.CurveToNext || Source.CustomExpr != note.CustomExpr ||
                Source.Nodes.Count != note.Nodes.Count) return false;
            for (var i = 0; i < note.Nodes.Count; i++)
            {
                var a = Source.Nodes[i]; var b = note.Nodes[i];
                if (a.Id != b.Id || a.Time != b.Time || a.Center != b.Center || a.Width != b.Width ||
                    a.CurveToNext != b.CurveToNext || a.CustomExpr != b.CustomExpr) return false;
            }
            return true;
        }

        internal static SpatialEntry Create(EditableNote note, CustomCurveCache curves)
        {
            var report = EditorSpatialAnalysis.Analyze(note, curves);
            var marker = report.Risks == EditorSpatialRisk.None ? "" : "⚠ ";
            ObjectTarget[] targets = [new(note.Id, null, $"{marker}{note.Id} · {ExactBarTimeText.Format(note.Time)}"),
                .. note.Nodes.Select(n => new ObjectTarget(note.Id, n.Id, $"  {n.Id} · {ExactBarTimeText.Format(n.Time)}"))];
            return new(note.Clone(), report, targets, note, note.Revision);
        }
    }

    private readonly List<SpatialEntry> _spatial = [];
    private readonly Dictionary<EditorEntityKey, int> _spatialIndex = [];
    private ObservableCollection<ObjectTarget>? _objectTargets;
    private EditorEntityKey _spatialChart;
    private long _spatialMutationVersion = -1;
    private (int Overflow, int Invisible, int Unreachable, int Numeric) _riskCounts;
    internal int SpatialAnalyses { get; private set; }

    private void LocateObject(object? sender, SelectionChangedEventArgs e)
    {
        if (!_refreshingObjects && this.FindControl<ComboBox>("ObjectChoice")!.SelectedItem is ObjectTarget target)
            LocateRequested?.Invoke(target.NoteId, target.NodeId);
    }

    private void UpdateSpatialWarnings(string? selectedNodeId)
    {
        var objects = C<ComboBox>("ObjectChoice");
        _refreshingObjects = true;
        try
        {
            var chart = _document?.SelectedChart;
            if (chart is null)
            {
                _spatial.Clear();
                _spatialIndex.Clear();
                _objectTargets = null;
                _riskCounts = default;
                objects.ItemsSource = null;
                objects.IsEnabled = false;
                return;
            }

            if (_spatialChart != chart.Key || _spatial.Count != chart.Notes.Count || _objectTargets is null)
                RebuildSpatial(chart, objects);
            else if (_spatialMutationVersion != chart.MutationVersion)
            {
                if (chart.StructuralMutation || chart.LastMutatedNote is not { } changed ||
                    !_spatialIndex.TryGetValue(changed.Key, out var index) ||
                    _spatial[index].Source.Id != changed.Id)
                    RebuildSpatial(chart, objects);
                else
                {
                    var old = _spatial[index];
                    var next = SpatialEntry.Create(changed, chart.CurveCache);
                    if (!old.Targets.Select(t => t.NodeId).SequenceEqual(next.Targets.Select(t => t.NodeId)))
                        RebuildSpatial(chart, objects);
                    else
                    {
                        _riskCounts = AddRisk(_riskCounts, old.Report.Risks, -1);
                        _riskCounts = AddRisk(_riskCounts, next.Report.Risks, 1);
                        for (var i = 0; i < old.Targets.Length; ++i)
                            old.Targets[i].SetLabel(next.Targets[i].Label);
                        _spatial[index] = next with { Targets = old.Targets };
                        SpatialAnalyses++;
                    }
                }
                _spatialMutationVersion = chart.MutationVersion;
            }

            var entryIndex = _primary is not null && _spatialIndex.TryGetValue(
                chart.FindNote(_primary)?.Key ?? default, out var selectedIndex) ? selectedIndex : -1;
            var entry = entryIndex >= 0 ? _spatial[entryIndex] : null;
            var risk = entry?.Report.Risks ?? EditorSpatialRisk.None;
            var selectedLines = new List<string>();
            if (risk.HasFlag(EditorSpatialRisk.RecommendedOverflow)) selectedLines.Add(_text["Risk.Overflow"]);
            if (risk.HasFlag(EditorSpatialRisk.Invisible)) selectedLines.Add(_text["Risk.Invisible"]);
            if (risk.HasFlag(EditorSpatialRisk.Unreachable)) selectedLines.Add(_text[entry!.Source.Type switch
            {
                V2NoteType.Mine => "Risk.Mine", V2NoteType.Mixer => "Risk.Mixer", _ => "Risk.Unreachable",
            }]);
            if (risk.HasFlag(EditorSpatialRisk.NumericRange)) selectedLines.Add(_text["Risk.Numeric"]);
            if (entry?.Report.PathSampled == true) selectedLines.Add(_text["Risk.Sampled"]);

            objects.IsEnabled = _spatial.Count > 0;
            objects.SelectedItem = entry?.Targets.FirstOrDefault(t => t.NodeId == selectedNodeId);
            var selectedWarnings = C<TextBlock>("SpatialWarnings");
            selectedWarnings.Text = string.Join("\n", selectedLines);
            selectedWarnings.IsVisible = selectedLines.Count > 0;
            var chartRisks = new List<string>();
            if (_riskCounts.Overflow > 0) chartRisks.Add(_text.Format("Risk.ChartOverflow", _riskCounts.Overflow));
            if (_riskCounts.Invisible > 0) chartRisks.Add(_text.Format("Risk.ChartInvisible", _riskCounts.Invisible));
            if (_riskCounts.Unreachable > 0) chartRisks.Add(_text.Format("Risk.ChartUnreachable", _riskCounts.Unreachable));
            if (_riskCounts.Numeric > 0) chartRisks.Add(_text.Format("Risk.ChartNumeric", _riskCounts.Numeric));
            var summary = C<TextBlock>("ChartRiskSummary");
            summary.IsVisible = chartRisks.Count > 0;
            summary.Text = summary.IsVisible ? _text.Format("Risk.Chart", string.Join(" ? ", chartRisks)) : "";
            C<StackPanel>("RiskSection").IsVisible = summary.IsVisible || selectedWarnings.IsVisible;
        }
        finally { _refreshingObjects = false; }
    }

    private void RebuildSpatial(EditableChart chart, ComboBox objects)
    {
        _spatial.Clear();
        _spatialIndex.Clear();
        _riskCounts = default;
        var targets = new List<ObjectTarget>();
        foreach (var note in chart.Notes)
        {
            var entry = SpatialEntry.Create(note, chart.CurveCache);
            _spatialIndex[note.Key] = _spatial.Count;
            _spatial.Add(entry);
            targets.AddRange(entry.Targets);
            _riskCounts = AddRisk(_riskCounts, entry.Report.Risks, 1);
            SpatialAnalyses++;
        }
        _objectTargets = new(targets);
        _spatialChart = chart.Key;
        _spatialMutationVersion = chart.MutationVersion;
        objects.ItemsSource = _objectTargets;
    }

    private static (int Overflow, int Invisible, int Unreachable, int Numeric) AddRisk(
        (int Overflow, int Invisible, int Unreachable, int Numeric) counts, EditorSpatialRisk risk, int delta) =>
        (counts.Overflow + (((risk & EditorSpatialRisk.RecommendedOverflow) != 0) ? delta : 0),
         counts.Invisible + (((risk & EditorSpatialRisk.Invisible) != 0) ? delta : 0),
         counts.Unreachable + (((risk & EditorSpatialRisk.Unreachable) != 0) ? delta : 0),
         counts.Numeric + (((risk & EditorSpatialRisk.NumericRange) != 0) ? delta : 0));

    private void CommitSpeed()
    {
        if (SelectedNote is not { } note || _document?.FormatVersion == V2Format.MotionVersion) return;
        var (target, baseline, members) = SpeedOf(note);
        if (!_speed.IsCurrent(target, baseline, _text["Edit.Stale"])) return;
        var input = C<TextBox>("SpeedValue").Text;
        var value = ParseDouble(input);
        if (members.All(n => n.ScrollSpeedMultiplier == value) || string.IsNullOrEmpty(input) &&
            members.Any(n => n.ScrollSpeedMultiplier != note.ScrollSpeedMultiplier)) { _speed.Complete(target); return; }
        if (value is < .05 or > 4 || !double.IsFinite(value)) { _speed.Error(_text["Inspector.InvalidSpeed"]); return; }
        var error = SpeedCommitRequested is { } commit ? commit(note.Id, value) : _text["Batch.Unavailable"];
        if (error is null) { BindSpeed(SelectedNote); _speed.Complete(target); }
        else _speed.Error(error);
    }

    private void CommitCurve()
    {
        if (!CanEditCurve || SelectedNote is not { } note) return;
        var node = SelectedNode;
        ShowCurve(note, node, true);
        if (C<ComboBox>("CurveChoice").SelectedItem is not ComboBoxItem { Tag: string name } ||
            !Enum.TryParse<V2PathCurve>(name, out var curve)) return;
        Formula.Submit(expr =>
        {
            var original = (node is null ? note.CurveToNext : node.CurveToNext) ?? V2PathCurve.Linear;
            if (curve == original && expr == (node is null ? note.CustomExpr : node.CustomExpr)) return null;
            return CurveChangeRequested is { } commit ? commit(note.Id, node?.Id, curve, expr) : _text["Timing.Error.NoDocument"];
        });
    }

    private void CommitHoldJudge()
    {
        if (!CanEditHoldJudge || SelectedNote is not { } note || SelectedNode is not { } node) return;
        var target = Target(note, node);
        var current = node.Judge == true;
        if (!_judge.IsCurrent(target, current, _text["Edit.Stale"])) return;
        var value = C<CheckBox>("HoldJudgeValue").IsChecked == true;
        var error = value == current ? null : HoldJudgeCommitRequested is { } commit ? commit(note.Id, node.Id, value)
            : _text["Batch.Unavailable"];
        if (error is null) { BindJudge(SelectedNote, SelectedNode); _judge.Complete(target); }
        else _judge.Error(error);
    }

    private void CommitGeometry()
    {
        if (!CanEditGeometry || SelectedNote is not { } note) return;
        var node = SelectedNode;
        var target = Target(note, node);
        if (!_geometry.IsCurrent(target, GeometryOf(note, node), _text["Edit.Stale"])) return;
        if (!ExactBarTimeText.TryParse(C<TextBox>("BarTimeValue").Text, out var time))
        { _geometry.Error(_text["Inspector.InvalidBarTime"]); return; }
        var width = ParseDouble(C<TextBox>("WidthValue").Text);
        if (!double.IsFinite(width) || width <= 0) { _geometry.Error(_text["Inspector.InvalidWidth"]); return; }
        var center = ParseDouble(C<TextBox>("PositionValue").Text);
        if (!double.IsFinite(center)) { _geometry.Error(_text["Inspector.InvalidPosition"]); return; }
        var error = time == (node?.Time ?? note.Time) && center == (node?.Center ?? note.Center) && width == (node?.Width ?? note.Width)
            ? null : GeometryCommitRequested is { } commit ? commit(note.Id, node?.Id, time, center, width)
            : _text["Batch.Unavailable"];
        if (error is null) { BindGeometry(SelectedNote, SelectedNode); _geometry.Complete(target); }
        else _geometry.Error(error);
    }

    private void CommitKind()
    {
        if (!CanEditKind || SelectedNote is not { } note) return;
        var target = Target(note);
        if (!_kind.IsCurrent(target, ((int)note.Type, (int)note.Track), _text["Edit.Stale"])) return;
        var type = (V2NoteType)C<ComboBox>("NoteTypeChoice").SelectedIndex;
        var track = (EditorTrack)C<ComboBox>("TrackChoice").SelectedIndex;
        if (!Enum.IsDefined(type) || !Enum.IsDefined(track)) return;
        var error = type == note.Type && track == note.Track ? null : NoteKindCommitRequested is { } commit ? commit(note.Id, type, track)
            : _text["Batch.Unavailable"];
        if (error is null) { BindKind(SelectedNote); _kind.Complete(target); }
        else _kind.Error(error);
    }

    private void ResetGeometry() { BindGeometry(CanEditGeometry ? SelectedNote : null, SelectedNode); _geometry.Revert(); }
    private void ResetKind() { BindKind(CanEditKind ? SelectedNote : null); _kind.Revert(); }
    private void ResetHoldJudge() { BindJudge(CanEditHoldJudge ? SelectedNote : null, SelectedNode); _judge.Revert(); }
    private void ResetSpeed() { BindSpeed(SelectedNote); _speed.Revert(); }
    private void ResetCurve() { ShowCurve(SelectedNote, SelectedNode, CanEditCurve); Formula.Revert(); }

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static double ParseDouble(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;

    private void ShowError(string name, string? message)
    {
        var error = C<TextBlock>(name);
        error.Text = message ?? "";
        error.IsVisible = message is not null;
    }

    private void NudgeTimeBack(object? sender, RoutedEventArgs e) => NudgeRequested?.Invoke(-1, 0);
    private void NudgeTimeForward(object? sender, RoutedEventArgs e) => NudgeRequested?.Invoke(1, 0);
    private void NudgePositionBack(object? sender, RoutedEventArgs e) => NudgeRequested?.Invoke(0, -1);
    private void NudgePositionForward(object? sender, RoutedEventArgs e) => NudgeRequested?.Invoke(0, 1);
}
