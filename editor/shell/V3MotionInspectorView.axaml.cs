using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal sealed record MotionEventRow(string Offset, string Value, string Curve);

/// <summary>Owns uncommitted rows per chart and motion track; the host owns document history.</summary>
public sealed partial class V3MotionInspectorView : UserControl
{
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private readonly Dictionary<DraftKey, TrackDraft> _pending = [];
    private EditorDocument? _document;
    private EditorEntityKey? _chart;
    private EditableNote? _note;
    private EditablePathNode? _node;
    private MotionTarget? _target;
    private TrackDraft? _draft;
    private RowDraft? _selectedRow;
    private V3EditorMotionTrack _positionTrack = V3EditorMotionTrack.Position;
    private bool _refreshing;

    internal Func<EditorDocument, EditableNote, EditablePathNode?, V3EditorMotionTrack,
        IReadOnlyList<V3MotionKey>, string?>? ApplyRequested { get; set; }
    internal bool HasSubmissionDraft => _pending.Count != 0;
    internal event Action? SubmissionDraftsChanged;

    internal void DiscardSubmissionDrafts()
    {
        if (_pending.Count == 0) return;
        _pending.Clear();
        BindTarget();
        SubmissionDraftsChanged?.Invoke();
    }

    private T C<T>(string name) where T : Control => this.FindControl<T>(name)!;
    private ListBox EventList => C<ListBox>("KeyList");

    public V3MotionInspectorView()
    {
        _refreshing = true;
        AvaloniaXamlLoader.Load(this);
        // TextChanged is deferred. Read each field synchronously so an immediate tab/target
        // transition cannot lose the last keystroke or apply the previous parsed intent.
        AttachTextSync("OffsetInput", () => ChangeSelected(row => row.Offset = C<TextBox>("OffsetInput").Text ?? ""));
        AttachTextSync("ValueInput", () => ChangeSelected(row => row.Value = C<TextBox>("ValueInput").Text ?? ""));
        AttachTextSync("ExpressionInput", () => ChangeSelected(row => row.Expression = C<TextBox>("ExpressionInput").Text ?? ""));
        RegularEditKeys.Bind(SubmitDraft, ResetDraft, C<TextBox>("OffsetInput"), C<TextBox>("ValueInput"),
            C<TextBox>("ExpressionInput"), C<ComboBox>("CurveChoice"));
        _refreshing = false;
        AttachedToVisualTree += (_, _) => { _text.LanguageChanged += Localize; Localize(); };
        DetachedFromVisualTree += (_, _) => _text.LanguageChanged -= Localize;
    }

    internal void Show(EditorDocument? document, EditableNote? note, EditablePathNode? node)
    {
        var dropped = !ReferenceEquals(_document, document) && _pending.Count != 0;
        if (dropped) _pending.Clear();
        _document = document;
        _chart = document?.SelectedChart.Key;
        _note = note;
        _node = node;
        BindTrackChoice();
        if (dropped) SubmissionDraftsChanged?.Invoke();
    }

    private void BindTrackChoice()
    {
        var speed = C<TabStrip>("ModeTabs").SelectedIndex == 0;
        var targets = new List<MotionTarget>();
        if (_note is { } note)
        {
            if (speed) targets.Add(new(V3EditorMotionTrack.Speed, null, _text["V3.Motion.SpeedTab"], note.Time));
            else
            {
                targets.Add(new(V3EditorMotionTrack.Position, null, _text["V3.Motion.Position"], note.Time));
                if (note.Type is V2NoteType.Hold or V2NoteType.Mixer)
                    targets.Add(new(V3EditorMotionTrack.HeadPosition, null, _text["V3.Motion.HeadPosition"], note.Time));
                if (_node is { } node)
                    targets.Add(new(V3EditorMotionTrack.NodePosition, node.Key, _text.Format("V3.Motion.NodeTarget", node.Id), node.Time));
            }
        }
        var preferred = targets.FindIndex(target => target.Track == _positionTrack);
        var choice = C<ComboBox>("TargetChoice");
        _refreshing = true;
        try
        {
            choice.ItemsSource = targets;
            choice.SelectedIndex = targets.Count == 0 ? -1 : Math.Max(preferred, 0);
            choice.IsVisible = targets.Count > 1;
        }
        finally { _refreshing = false; }
        BindTarget();
    }

    private void ModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_refreshing && ReferenceEquals(e.Source, sender)) BindTrackChoice();
    }

    private void TargetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || !ReferenceEquals(e.Source, sender)) return;
        if (C<ComboBox>("TargetChoice").SelectedItem is MotionTarget { Track: not V3EditorMotionTrack.Speed } choice)
            _positionTrack = choice.Track;
        BindTarget();
    }

    private DraftKey? CurrentKey => _chart is { } chart && _note is { } note && _target is { } target
        ? new(chart, note.Key, target.Track, target.NodeKey) : null;

    private static TrackBaseline? ReadCurrent(EditorDocument? document, DraftKey key)
    {
        if (document?.FormatVersion != V2Format.MotionVersion || document.SelectedChart.Key != key.Chart) return null;
        var note = document.SelectedChart.Notes.SingleOrDefault(item => item.Key == key.Note);
        if (note is null) return null;
        return key.Track switch
        {
            V3EditorMotionTrack.Speed => new(note.Time, note.SpeedKeys),
            V3EditorMotionTrack.Position => new(note.Time, note.PositionKeys),
            V3EditorMotionTrack.HeadPosition when note.Type is V2NoteType.Hold or V2NoteType.Mixer => new(note.Time, note.HeadPositionKeys),
            V3EditorMotionTrack.NodePosition when note.Nodes.SingleOrDefault(node => node.Key == key.Node) is { } node =>
                new(node.Time, node.PositionKeys),
            _ => null,
        };
    }

    private void BindTarget()
    {
        _target = C<ComboBox>("TargetChoice").SelectedItem as MotionTarget;
        C<TextBlock>("AnchorHint").Text = _target is { } target
            ? _text.Format("V3.Motion.Anchor", ExactBarTimeText.Format(target.Anchor), target.Label) : "";
        C<TextBlock>("EventTitle").Text = _text[_target?.Track == V3EditorMotionTrack.Speed
            ? "V3.Motion.SpeedEvents" : "V3.Motion.PositionEvents"];
        _draft = CurrentKey is { } key && ReadCurrent(_document, key) is { } current
            ? _pending.GetValueOrDefault(key) ?? new TrackDraft(current) : null;
        RenderRows();
    }

    private void RenderRows()
    {
        var selected = _selectedRow;
        _refreshing = true;
        try
        {
            EventList.Items.Clear();
            if (_draft is { } draft)
            {
                for (var index = 0; index < draft.Rows.Count; index++)
                {
                    var row = draft.Rows[index];
                    EventList.Items.Add(new ListBoxItem
                    {
                        Tag = row,
                        Content = Present(row, index),
                        ContentTemplate = EventList.ItemTemplate,
                    });
                }
                selected = selected is not null && draft.Rows.Contains(selected) ? selected : draft.Rows.FirstOrDefault();
                EventList.SelectedItem = EventList.Items.OfType<ListBoxItem>().FirstOrDefault(item => ReferenceEquals(item.Tag, selected));
            }
        }
        finally { _refreshing = false; }
        LoadSelectedRow();
        UpdateValidity();
    }

    private ListBoxItem? SelectedItem => EventList.SelectedItem as ListBoxItem;

    private void KeySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || !ReferenceEquals(e.Source, sender)) return;
        LoadSelectedRow();
        UpdateValidity();
    }

    private void LoadSelectedRow()
    {
        _selectedRow = SelectedItem?.Tag as RowDraft;
        var row = _selectedRow;
        _refreshing = true;
        try
        {
            C<TextBox>("OffsetInput").Text = row?.Offset ?? "";
            C<TextBox>("ValueInput").Text = row?.Value ?? "";
            var choices = CurveOptions();
            var curve = C<ComboBox>("CurveChoice");
            curve.ItemsSource = choices;
            curve.SelectedIndex = choices.FindIndex(item => item.Id == row?.Curve);
            C<TextBox>("ExpressionInput").Text = row?.Expression ?? "";
            C<TextBox>("ExpressionInput").IsVisible = row?.Curve == V2ScrollCurve.Custom;
            C<TextBox>("OffsetInput").IsReadOnly = row is null;
            C<TextBox>("ValueInput").IsReadOnly = row is null;
            C<TextBox>("ExpressionInput").IsReadOnly = row is null;
            curve.IsEnabled = row is not null;
        }
        finally { _refreshing = false; }
    }

    private MotionEventRow Present(RowDraft row, int index)
    {
        var tail = _draft is not null && index == _draft.Rows.Count - 1;
        var value = (_target?.Track == V3EditorMotionTrack.Speed ? "×" : "") + row.Value;
        return new(row.Offset, value, tail && row.Curve is null ? "—" : CurveLabel(row.Curve));
    }

    private string CurveLabel(V2ScrollCurve? curve) => curve switch
    {
        null => _text["V3.Motion.NoCurve"],
        V2ScrollCurve.Custom => _text["Curve.Custom"],
        _ => _text[$"Inspector.{curve}"],
    };

    private void RefreshListRow(RowDraft row)
    {
        if (_draft is null) return;
        var index = _draft.Rows.IndexOf(row);
        var item = EventList.Items.OfType<ListBoxItem>().FirstOrDefault(candidate => ReferenceEquals(candidate.Tag, row));
        if (index >= 0 && item is not null) item.Content = Present(row, index);
    }

    private void AttachTextSync(string name, Action changed)
    {
        var field = C<TextBox>(name);
        field.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) changed(); };
    }

    private void CurveChanged(object? sender, SelectionChangedEventArgs e)
    {
        ChangeSelected(row =>
        {
            row.Curve = (C<ComboBox>("CurveChoice").SelectedItem as CurveOption)?.Id;
            C<TextBox>("ExpressionInput").IsVisible = row.Curve == V2ScrollCurve.Custom;
        });
    }

    private void ChangeSelected(Action<RowDraft> change)
    {
        if (_refreshing || _draft is not { } draft || _selectedRow is not { } row || !draft.Rows.Contains(row)) return;
        change(row);
        StoreDraft();
        RefreshListRow(row);
        UpdateValidity();
    }

    private List<CurveOption> CurveOptions() => [new(null, _text["V3.Motion.NoCurve"]),
        .. Enum.GetValues<V2ScrollCurve>().Select(curve => new CurveOption(curve,
            curve == V2ScrollCurve.Custom ? _text["Curve.Custom"] : _text[$"Inspector.{curve}"]))];

    private void StoreDraft()
    {
        if (CurrentKey is not { } key || _draft is not { } draft) return;
        var added = !_pending.ContainsKey(key);
        _pending[key] = draft;
        if (added) SubmissionDraftsChanged?.Invoke();
    }

    private void AddKey(object? sender, RoutedEventArgs e)
    {
        if (_draft is not { } draft || _target is null || draft.Rows.Count >= V2Format.MaxMotionKeysPerTrack) return;
        // Position tracks commonly end at or before their anchor; append at zero if possible,
        // otherwise let the author specify an exact offset instead of guessing past the endpoint.
        var offset = draft.Rows.Count == 0 ? "0" : "";
        if (draft.Rows.LastOrDefault() is { } last && V3MotionTrackText.TryOffset(last.Offset.Trim(), out var previous))
            offset = _target.Track == V3EditorMotionTrack.Speed
                ? FormatOffset(previous + ExactBarTime.FromFraction(1, 4)) : previous < ExactBarTime.Zero ? "0" : "";
        var row = new RowDraft(offset, draft.Rows.LastOrDefault()?.Value ?? (_target.Track == V3EditorMotionTrack.Speed ? "1" : "0"), null, "");
        draft.Rows.Add(row);
        _selectedRow = row;
        StoreDraft();
        RenderRows();
        C<TextBox>("OffsetInput").Focus();
    }

    private void RemoveKey(object? sender, RoutedEventArgs e)
    {
        if (_draft is not { } draft || _selectedRow is not { } row || !draft.Rows.Contains(row)) return;
        var index = draft.Rows.IndexOf(row);
        draft.Rows.RemoveAt(index);
        _selectedRow = draft.Rows.Count == 0 ? null : draft.Rows[Math.Min(index, draft.Rows.Count - 1)];
        StoreDraft();
        RenderRows();
        if (draft.Rows.Count == 0) C<TextBox>("OffsetInput").Focus();
    }

    private static string FormatOffset(ExactBarTime time) => time.ImproperNumerator.ToString(CultureInfo.InvariantCulture) +
        (time.Denominator.IsOne ? "" : "/" + time.Denominator.ToString(CultureInfo.InvariantCulture));

    private void UpdateValidity()
    {
        var draft = _draft;
        var key = CurrentKey;
        var changed = key is { } id && _pending.ContainsKey(id);
        var stale = draft is not null && key is { } bound && !draft.Baseline.Matches(ReadCurrent(_document, bound));
        C<Button>("AddKeyButton").IsEnabled = draft is not null && !stale && draft.Rows.Count < V2Format.MaxMotionKeysPerTrack;
        C<Button>("DeleteKeyButton").IsEnabled = _selectedRow is not null;
        C<Button>("ResetButton").IsEnabled = changed;
        C<TextBlock>("EmptyHint").IsVisible = draft is { Rows.Count: 0 };
        C<TextBlock>("EmptyHint").Text = _text[_target?.Track == V3EditorMotionTrack.Speed ? "V3.Motion.SpeedHelp" : "V3.Motion.PositionHelp"];
        EventList.IsVisible = draft is { Rows.Count: > 0 };
        CanSubmitDraft = false;
        ShowError(null);
        if (draft is null) return;
        draft.Intent = null;
        if (stale) { ShowError(_text["V3.Motion.TargetChanged"]); return; }
        if (!changed || _target is null) return;
        try
        {
            var parsed = ParseRows(draft.Rows);
            if (_target.Track == V3EditorMotionTrack.Speed && parsed.Any(keyframe => !V2Format.IsValidMotionSpeed(keyframe.Value)))
                throw new FormatException(_text["V3.Motion.SpeedRange"]);
            if (_target.Track != V3EditorMotionTrack.Speed && _note is { } note)
            {
                var maximum = _target.Track == V3EditorMotionTrack.Position && note.Nodes.Count > 0
                    ? note.Nodes[^1].Time - note.Time : ExactBarTime.Zero;
                if (parsed.Any(keyframe => keyframe.Offset > maximum)) throw new FormatException(_text["V3.Motion.AfterEndpoint"]);
            }
            draft.Intent = parsed;
            CanSubmitDraft = !parsed.SequenceEqual(draft.Baseline.Keys);
            ShowError(draft.ApplyError);
        }
        catch (FormatException error) { ShowError(error.Message); }
    }

    private V3MotionKey[] ParseRows(IReadOnlyList<RowDraft> rows)
    {
        // Each cell is a field, never a second row or an alternative spelling of the next field.
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (!V3MotionTrackText.TryOffset(row.Offset.Trim(), out _) ||
                !double.TryParse(row.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value) ||
                (row.Curve == V2ScrollCurve.Custom && row.Expression.IndexOfAny(['\r', '\n']) >= 0))
                throw new FormatException(_text.Format("V3.Motion.InvalidRow", index + 1));
        }
        var lines = rows.Select(row => $"{row.Offset.Trim()} {row.Value.Trim()} {row.Curve} " +
            (row.Curve == V2ScrollCurve.Custom ? row.Expression.Trim() : ""));
        return V3MotionTrackText.Parse(string.Join(Environment.NewLine, lines));
    }

    internal bool CanSubmitDraft { get; private set; }

    private void ResetDraft()
    {
        if (CurrentKey is not { } key || !_pending.Remove(key)) return;
        BindTarget();
        SubmissionDraftsChanged?.Invoke();
    }

    private void SubmitDraft()
    {
        if (!CanSubmitDraft || _document is not { } document || _note is not { } note ||
            CurrentKey is not { } key || _draft is not { Intent: { } intent } draft) return;
        if (!draft.Baseline.Matches(ReadCurrent(document, key))) { UpdateValidity(); return; }
        var error = ApplyRequested is null ? _text["Batch.Unavailable"] :
            ApplyRequested(document, note, key.Track == V3EditorMotionTrack.NodePosition ? _node : null, key.Track, intent);
        if (error is not null) { draft.ApplyError = error; UpdateValidity(); return; }
        _pending.Remove(key);
        BindTarget();
        SubmissionDraftsChanged?.Invoke();
    }

    private void Reset(object? sender, RoutedEventArgs e) => ResetDraft();

    private void ShowError(string? error)
    {
        var block = C<TextBlock>("DraftError");
        block.Text = error ?? "";
        block.IsVisible = error is not null;
    }

    private void Localize() => BindTrackChoice();

    private readonly record struct DraftKey(EditorEntityKey Chart, EditorEntityKey Note, V3EditorMotionTrack Track, EditorEntityKey? Node);
    private sealed record MotionTarget(V3EditorMotionTrack Track, EditorEntityKey? NodeKey, string Label, ExactBarTime Anchor)
    {
        public override string ToString() => Label;
    }
    private sealed record CurveOption(V2ScrollCurve? Id, string Label)
    {
        public override string ToString() => Label;
    }
    private sealed class RowDraft(string offset, string value, V2ScrollCurve? curve, string expression)
    {
        public string Offset = offset, Value = value, Expression = expression;
        public V2ScrollCurve? Curve = curve;
    }
    private sealed record TrackBaseline(ExactBarTime Anchor, IReadOnlyList<V3MotionKey> Keys)
    {
        public bool Matches(TrackBaseline? other) => other is not null && Anchor == other.Anchor && Keys.SequenceEqual(other.Keys);
    }
    private sealed class TrackDraft(TrackBaseline original)
    {
        public TrackBaseline Baseline { get; } = new(original.Anchor, original.Keys.ToArray());
        public List<RowDraft> Rows { get; } = original.Keys.Select(key => new RowDraft(FormatOffset(key.Offset),
            key.Value.ToString("R", CultureInfo.InvariantCulture), key.CurveToNext, key.CustomExpr ?? "")).ToList();
        public V3MotionKey[]? Intent { get; set; }
        public string? ApplyError { get; set; }
    }
}
