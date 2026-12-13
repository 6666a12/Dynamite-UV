using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal sealed record TimingEventRow(string Bar, string Value, string Curve = "", V2ScrollCurve? CurveKind = null, bool IsTail = false);

/// <summary>
/// Timing editor for the selected difficulty. BPM/Scroll requests go to the workbench;
/// live offset gestures use a chart-owned undo token. Neither route owns saving.
/// </summary>
public sealed partial class TimingView : UserControl
{
    private readonly Action _draftsChanged;
    internal event Action? SubmissionDraftsChanged;
    internal CustomCurveEditor Formula => C<CustomCurveEditor>("ScrollFormula");
    internal bool HasSubmissionDraft => _offset.HasDraft() || _bpm.HasDraft(target => target.Event is not null) ||
        _scroll.HasDraft(target => target.Event is not null) || Formula.HasSubmissionDraft;
    internal void DiscardSubmissionDrafts()
    {
        UpdateOffset(); UpdateEnabledState();
        _offset.DiscardAll(); _bpm.DiscardAll(); _scroll.DiscardAll(); Formula.DiscardSubmissionDrafts();
        _draftsChanged();
    }

    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private EditorDocument? _document;
    private double _currentBar;
    private ExactBarTime? _exactPlayhead;
    private enum Area { Offset, Bpm, Scroll }
    private bool _updating;
    private readonly Dictionary<Area, Control> _invalidFields = [];
    private readonly record struct EventTarget(EditorEntityKey Chart, EditorEntityKey? Event);
    private readonly record struct EventFields(string Time, string Value);
    private readonly RegularEditDraft<EventTarget, EventFields, EventFields> _bpm, _scroll;
    private readonly RegularEditDraft<EditorEntityKey, double, string> _offset;
    private readonly Dictionary<EditorEntityKey, string> _bpmAddValue = [], _scrollAddValue = [];

    public Func<IEditorCommand, string?>? CommandRequested { get; set; }
    public event Action<EditorSelection>? RowSelectionChanged;
    public event Action<string>? ErrorRequested;

    public TimingView()
    {
        AvaloniaXamlLoader.Load(this);
        var offset = C<TextBox>("OffsetMsInput");
        var bpmTime = C<TextBox>("BpmTimeValue");
        var bpmValue = C<TextBox>("BpmValueInput");
        var scrollTime = C<TextBox>("ScrollTimeValue");
        var scrollValue = C<TextBox>("ScrollValueInput");
        var curve = C<ComboBox>("ScrollCurveChoice");
        _offset = new(() => offset.Text ?? "", value => offset.Text = value, error => DisplayError(Area.Offset, error));
        _bpm = new(() => new(bpmTime.Text ?? "", bpmValue.Text ?? ""), fields => (bpmTime.Text, bpmValue.Text) = (fields.Time, fields.Value),
            error => DisplayError(Area.Bpm, error));
        _scroll = new(() => new(scrollTime.Text ?? "", scrollValue.Text ?? ""), fields => (scrollTime.Text, scrollValue.Text) = (fields.Time, fields.Value),
            error => DisplayError(Area.Scroll, error));
        Formula.AttachChoice(curve);
        RegularEditKeys.Bind(CommitOffset, ResetOffset, offset);
        RegularEditKeys.Bind(CommitBpm, ResetBpm, bpmTime, bpmValue);
        RegularEditKeys.Bind(CommitScroll, ResetScroll, scrollTime, scrollValue, curve, Formula.Input);
        _draftsChanged = RegularEditDraftSignal.Observe(() => SubmissionDraftsChanged?.Invoke(), offset, bpmTime, bpmValue, scrollTime, scrollValue);
        Formula.DraftsChanged += _draftsChanged;
        _text.LanguageChanged += OnLanguageChanged;
        Tabs.SelectionChanged += (_, _) => UpdateEventTab();
        UpdateEventTab();
        UpdateView();
    }

    /// <summary>Swaps the document shown by the panel; call again after every executed command.</summary>
    public void SetDocument(EditorDocument? document)
    {
        var documentChanged = !ReferenceEquals(_document, document);
        var chartKey = document?.SelectedChart.Key;
        if (documentChanged || _offsetChartKey != chartKey) EndOffsetNudge();
        if (documentChanged)
        {
            _offset.Clear(); _bpm.Clear(); _scroll.Clear();
            _bpmAddValue.Clear(); _scrollAddValue.Clear();
        }
        _document = document;
        _offsetChartKey = chartKey;
        UpdateOffset();
        UpdateView();
    }

    /// <summary>Keeps the playhead bar in sync; empty add-time fields default to this bar.</summary>
    public void SetCurrentBar(double bar, ExactBarTime? exactBar = null)
    {
        _currentBar = bar;
        _exactPlayhead = exactBar;
        UpdatePlayheadCaption();
    }

    private T C<T>(string name) where T : Control => this.FindControl<T>(name)!;
    private EditableChart? Chart => _document?.SelectedChart;
    private ListBox BpmListBox => this.FindControl<ListBox>("BpmList")!;
    private ListBox ScrollListBox => this.FindControl<ListBox>("ScrollList")!;
    private TabStrip Tabs => this.FindControl<TabStrip>("EventTabs")!;

    private void UpdateEventTab()
    {
        var showScroll = Tabs.SelectedIndex == 1;
        this.FindControl<Grid>("BpmHeader")!.IsVisible = !showScroll;
        this.FindControl<Grid>("ScrollHeader")!.IsVisible = showScroll;
        this.FindControl<ScrollViewer>("BpmPage")!.IsVisible = !showScroll;
        this.FindControl<ScrollViewer>("ScrollPage")!.IsVisible = showScroll;
    }

    private EditorEntityKey? _offsetChartKey;
    private ChartOffsetNudge? _offsetNudge;
    public event Action? OffsetPreviewChanged;

    public void EndOffsetNudge() { _offsetNudge?.End(); _offsetNudge = null; }
    public bool NudgeOffset(int direction, bool fine)
    {
        if (_document is null || direction is not (1 or -1)) return false;
        _offsetNudge ??= _document.BeginChartOffsetNudge();
        try { if (!_offsetNudge.Step(direction * (fine ? .001 : .010))) return false; }
        catch (Exception ex) when (ex is ArithmeticException or ArgumentException or InvalidOperationException)
        { EndOffsetNudge(); ShowError(Area.Offset, ex.Message, report: true); return false; }
        UpdateOffset(); OffsetPreviewChanged?.Invoke(); return true;
    }

    private void UpdateOffset()
    {
        var chart = Chart;
        var display = chart is null ? "" : ChartOffsetUnits.FormatMilliseconds(chart.AudioOffsetSec, signed: true);
        C<TextBlock>("OffsetReadout").Text = chart is null ? "—" : _text.Format("Timing.OffsetStatus", chart.Id, display);
        if (chart is null) _offset.Unbind();
        else _offset.Bind(chart.Key, chart.AudioOffsetSec, display);
        C<TextBox>("OffsetMsInput").IsEnabled = chart is not null;
        _draftsChanged();
    }

    private void CommitOffset()
    {
        if (_document is null || Chart is not { } chart || !_offset.IsCurrent(chart.Key, chart.AudioOffsetSec, _text["Edit.Stale"])) return;
        var field = C<TextBox>("OffsetMsInput");
        var input = field.Text?.Trim();
        ClearError(Area.Offset);
        // Do not round-trip a previously loaded binary64 value.
        if (input == ChartOffsetUnits.FormatMilliseconds(chart.AudioOffsetSec, signed: true)) { _offset.Revert(); return; }
        if (!ChartOffsetUnits.TryParseMilliseconds(input, out var seconds))
        { ShowError(Area.Offset, _text["Timing.Error.InvalidOffset"], field); return; }
        if (seconds == chart.AudioOffsetSec) { _offset.Revert(); return; }
        EndOffsetNudge();
        try { _document.Execute(new EditChartOffsetCommand(seconds)); }
        catch (Exception error) when (error is not OutOfMemoryException) { ShowError(Area.Offset, error.Message); return; }
        UpdateOffset();
        _offset.Complete(chart.Key);
        OffsetPreviewChanged?.Invoke();
    }

    private void ResetOffset() { UpdateOffset(); _offset.Revert(); }

    private void OnLanguageChanged()
    {
        UpdatePlayheadCaption();
        UpdateOffset();
        foreach (var item in ScrollListBox.Items.OfType<ListBoxItem>())
            if (item.Content is TimingEventRow row) item.Content = row with { Curve = CurveLabel(row.CurveKind, row.IsTail) };
        UpdateEditTargets();
    }

    private void UpdatePlayheadCaption()
    {
        this.FindControl<TextBlock>("PlayheadCaption")!.Text =
            _text.Format("Timing.PlayheadCaption", _exactPlayhead is { } exact
                ? ExactBarTimeText.Format(exact) : _currentBar.ToString("0.##", CultureInfo.InvariantCulture));
    }

    private void UpdateView()
    {
        // Restore a selection brought in by a command/undo, but an ordinary refresh must not
        // change the tab the author chose when the selected event has not changed.
        var beforeBpm = SelectedBpmTime;
        var beforeScroll = SelectedScrollTime;
        _updating = true;
        try
        {
            FillBpmList();
            FillScrollList();
        }
        finally
        {
            _updating = false;
        }
        RestoreSelection(beforeBpm, beforeScroll);
        UpdateEnabledState();
    }

    private void FillBpmList()
    {
        var list = BpmListBox;
        list.Items.Clear();
        if (Chart is { } chart)
        {
            foreach (var bpm in chart.Bpms.OrderBy(item => item.Time))
            {
                list.Items.Add(new ListBoxItem
                {
                    Tag = bpm.Time,
                    Content = new TimingEventRow(ExactBarTimeText.Format(bpm.Time), bpm.Bpm.ToString("G", CultureInfo.InvariantCulture)),
                    ContentTemplate = list.ItemTemplate,
                });
            }
        }
    }

    private void FillScrollList()
    {
        var list = ScrollListBox;
        list.Items.Clear();
        var events = Chart?.ScrollSpeeds.OrderBy(item => item.Time).ToArray() ?? [];
        for (var index = 0; index < events.Length; index++)
        {
            var scroll = events[index];
            var tail = index == events.Length - 1;
            list.Items.Add(new ListBoxItem
            {
                Tag = scroll.Time,
                Content = new TimingEventRow(ExactBarTimeText.Format(scroll.Time), "×" + scroll.Value.ToString("G", CultureInfo.InvariantCulture),
                    CurveLabel(scroll.CurveToNext, tail), scroll.CurveToNext, tail),
                ContentTemplate = list.ItemTemplate,
            });
        }
        this.FindControl<TextBlock>("ScrollEmpty")!.IsVisible = events.Length == 0;
        list.IsVisible = events.Length != 0;
    }

    private string CurveLabel(V2ScrollCurve? curve, bool tail) => tail ? "—" : curve switch
    {
        null or V2ScrollCurve.Linear => _text["Inspector.Linear"],
        V2ScrollCurve.Custom => _text["Curve.Custom"],
        _ => _text[$"Inspector.{curve}"],
    };

    private void RestoreSelection(ExactBarTime? beforeBpm, ExactBarTime? beforeScroll)
    {
        if (_document?.Selection is not { } selection || Chart is null) return;
        var list = selection.Kind == EditorSelectionKind.Bpm ? BpmListBox
            : selection.Kind == EditorSelectionKind.Scroll ? ScrollListBox : null;
        if (list is null || !ExactBarTimeText.TryParse(selection.Id, out var time)) return;
        var row = list.Items.OfType<ListBoxItem>().FirstOrDefault(item => Equals(item.Tag, time));
        if (row is null) return;
        var same = selection.Kind == EditorSelectionKind.Bpm ? beforeBpm == time : beforeScroll == time;
        _updating = true;
        try
        {
            list.SelectedItem = row;
        }
        finally { _updating = false; }
        if (!same) Tabs.SelectedIndex = selection.Kind == EditorSelectionKind.Bpm ? 0 : 1;
    }

    private void UpdateEditTargets()
    {
        this.FindControl<TextBlock>("BpmEditTarget")!.Text = EditTarget(SelectedBpmTime);
        this.FindControl<TextBlock>("ScrollEditTarget")!.Text = EditTarget(SelectedScrollTime);
    }

    private string EditTarget(ExactBarTime? time) => time is { } selected
        ? _text.Format("Timing.EditTarget", ExactBarTimeText.Format(selected)) : _text["Timing.EventInputs"];

    private void UpdateEnabledState()
    {
        UpdateEditTargets();
        var hasDocument = Chart is not null;
        var bpmTime = SelectedBpmTime;
        var scrollTime = SelectedScrollTime;
        var bpmSelected = bpmTime.HasValue;
        var scrollSelected = scrollTime.HasValue;
        var bpmBase = bpmTime is { } selectedBpm && selectedBpm == ExactBarTime.Zero;
        var scrollBase = scrollTime is { } selectedScroll && selectedScroll == ExactBarTime.Zero;

        // The base event time stays editable: the same field also serves Add, and the core
        // commands reject moving a bar 0 base event, so Apply surfaces that error honestly.
        this.FindControl<TextBox>("BpmTimeValue")!.IsReadOnly = !hasDocument;
        C<TextBox>("BpmValueInput").IsEnabled = hasDocument;
        this.FindControl<TextBox>("ScrollTimeValue")!.IsReadOnly = !hasDocument;
        C<TextBox>("ScrollValueInput").IsEnabled = hasDocument;
        this.FindControl<TextBlock>("BpmBaseLocked")!.IsVisible = bpmBase;
        this.FindControl<TextBlock>("ScrollBaseLocked")!.IsVisible = scrollBase;
        this.FindControl<Button>("AddBpmButton")!.IsEnabled = hasDocument;
        this.FindControl<Button>("DeleteBpmButton")!.IsEnabled = bpmSelected && !bpmBase;
        this.FindControl<Button>("AddScrollButton")!.IsEnabled = hasDocument;
        this.FindControl<Button>("DeleteScrollButton")!.IsEnabled = scrollSelected &&
            !(scrollBase && Chart!.ScrollSpeeds.Count > 1);

        // The tail Scroll event must omit curveToNext; the core command enforces this too.
        var scrollTail = hasDocument && scrollSelected && Chart!.ScrollSpeeds.Count > 0 &&
            Chart.ScrollSpeeds.Max(item => item.Time) == scrollTime!.Value;
        this.FindControl<ComboBox>("ScrollCurveChoice")!.IsEnabled = hasDocument && scrollSelected && !scrollTail;
        var current = SelectedScroll;
        BindBpm();
        BindScroll();
        Formula.ShowTarget(_document, scrollTail ? null : current?.Key, current is null ? null : "Scroll " + ExactBarTimeText.Format(current.Time),
            current?.CurveToNext?.ToString() ?? "None", current?.CustomExpr);
        _draftsChanged();
    }

    private ExactBarTime? SelectedBpmTime =>
        BpmListBox.SelectedItem is ListBoxItem { Tag: ExactBarTime time } ? time : null;

    private ExactBarTime? SelectedScrollTime =>
        ScrollListBox.SelectedItem is ListBoxItem { Tag: ExactBarTime time } ? time : null;

    private EditableBpm? SelectedBpm => SelectedBpmTime is { } time ? Chart?.Bpms.SingleOrDefault(i => i.Time == time) : null;
    private EditableScroll? SelectedScroll => SelectedScrollTime is { } time ? Chart?.ScrollSpeeds.SingleOrDefault(i => i.Time == time) : null;

    private static EventFields Fields(ExactBarTime time, double value) => new(ExactBarTimeText.Format(time), value.ToString("R", CultureInfo.InvariantCulture));
    private EventTarget Target(EditorEntityKey? key) => new(Chart!.Key, key);

    private void BindBpm()
    {
        if (Chart is null) { _bpm.Unbind(); return; }
        var bpm = SelectedBpm;
        var key = Chart.Key;
        var fields = bpm is null ? new EventFields("", _bpmAddValue.GetValueOrDefault(key, "")) : Fields(bpm.Time, bpm.Bpm);
        if (bpm is not null) _bpmAddValue[key] = fields.Value;
        _bpm.Bind(Target(bpm?.Key), fields, fields);
    }

    private void BindScroll()
    {
        if (Chart is null) { _scroll.Unbind(); return; }
        var scroll = SelectedScroll;
        var key = Chart.Key;
        var fields = scroll is null ? new EventFields("", _scrollAddValue.GetValueOrDefault(key, "1")) : Fields(scroll.Time, scroll.Value);
        if (scroll is not null) _scrollAddValue[key] = fields.Value;
        _scroll.Bind(Target(scroll?.Key), fields, fields);
    }

    private void BpmSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        if (SelectedBpmTime is { } time)
        {
            Tabs.SelectedIndex = 0;
            if (_document?.Selection is not { Kind: EditorSelectionKind.Bpm, Id: var current } || current != ExactBarTimeText.Format(time))
                RowSelectionChanged?.Invoke(new EditorSelection(EditorSelectionKind.Bpm, ExactBarTimeText.Format(time)));
        }
        else if (_document?.Selection is { Kind: EditorSelectionKind.Bpm })
        {
            RowSelectionChanged?.Invoke(EditorSelection.None);
        }
        ClearOtherTimingSelection(ScrollListBox);
        UpdateEnabledState();
    }

    private void ScrollSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        if (SelectedScrollTime is { } time)
        {
            Tabs.SelectedIndex = 1;
            if (_document?.Selection is not { Kind: EditorSelectionKind.Scroll, Id: var current } || current != ExactBarTimeText.Format(time))
                RowSelectionChanged?.Invoke(new EditorSelection(EditorSelectionKind.Scroll, ExactBarTimeText.Format(time)));
        }
        else if (_document?.Selection is { Kind: EditorSelectionKind.Scroll })
        {
            RowSelectionChanged?.Invoke(EditorSelection.None);
        }
        ClearOtherTimingSelection(BpmListBox);
        UpdateEnabledState();
    }

    internal void ClearRowSelection()
    {
        if (BpmListBox.SelectedItem is null && ScrollListBox.SelectedItem is null) return;
        _updating = true;
        try { BpmListBox.SelectedItem = ScrollListBox.SelectedItem = null; }
        finally { _updating = false; }
        UpdateEnabledState();
    }

    /// <summary>The two timing lists share one selection; keep the document mirror exclusive too.</summary>
    private void ClearOtherTimingSelection(ListBox other)
    {
        _updating = true;
        try { other.SelectedItem = null; }
        finally { _updating = false; }
    }

    private void AddBpm(object? sender, RoutedEventArgs e)
    {
        if (!RequireDocument(Area.Bpm) || !TryReadTime(Area.Bpm, "BpmTimeValue", out var time)) return;
        if (!TryReadBpm(out var bpm)) return;
        var source = Target(SelectedBpm?.Key);
        if (Raise(Area.Bpm, new AddBpmCommand(time, bpm)) is null) _bpm.Complete(source);
    }

    private void CommitBpm()
    {
        // Enter never acts as Add. Without an existing row, only the explicit button creates one.
        if (SelectedBpm is not { } original) return;
        var target = Target(original.Key);
        if (!_bpm.IsCurrent(target, Fields(original.Time, original.Bpm), _text["Edit.Stale"])) return;
        ClearError(Area.Bpm);
        if (!TryReadTime(Area.Bpm, "BpmTimeValue", out var time) || !TryReadBpm(out var bpm)) return;
        if (time == original.Time && bpm == original.Bpm || Raise(Area.Bpm, new EditBpmCommand(original.Time, time, bpm)) is null)
        { BindBpm(); _bpm.Complete(target); }
    }

    private void ResetBpm() { BindBpm(); _bpm.Revert(); }

    private void DeleteBpm(object? sender, RoutedEventArgs e)
    {
        if (!RequireDocument(Area.Bpm) || SelectedBpmTime is not { } time) return;
        Raise(Area.Bpm, new DeleteBpmCommand(time));
    }

    private void AddScroll(object? sender, RoutedEventArgs e)
    {
        if (!RequireDocument(Area.Scroll) || !TryReadTime(Area.Scroll, "ScrollTimeValue", out var time)) return;
        if (!TryReadScrollValue(out var value) || !TryReadCurve(time, out var curve) || !Formula.TryReadInput(out var expr)) return;
        var source = Target(SelectedScroll?.Key);
        if (Raise(Area.Scroll, new AddScrollCommand(time, value, curve, expr)) is null) _scroll.Complete(source);
    }

    private void CommitScroll()
    {
        if (SelectedScroll is not { } original) return;
        var target = Target(original.Key);
        if (!_scroll.IsCurrent(target, Fields(original.Time, original.Value), _text["Edit.Stale"])) return;
        ClearError(Area.Scroll);
        if (!TryReadTime(Area.Scroll, "ScrollTimeValue", out var time) ||
            !TryReadScrollValue(out var value) || !TryReadCurve(time, out var curve, original.Key)) return;
        Formula.Submit(expr =>
        {
            if ((time, value, curve, expr) != (original.Time, original.Value, original.CurveToNext, original.CustomExpr) &&
                Raise(Area.Scroll, new EditScrollCommand(original.Time, time, value, curve, expr)) is { } error) return error;
            BindScroll(); _scroll.Complete(target);
            return null;
        });
    }

    private void ResetScroll()
    {
        UpdateEnabledState();
        _scroll.Revert();
        Formula.Revert();
    }

    private void DeleteScroll(object? sender, RoutedEventArgs e)
    {
        if (!RequireDocument(Area.Scroll) || SelectedScrollTime is not { } time) return;
        Raise(Area.Scroll, new DeleteScrollCommand(time));
    }

    private bool RequireDocument(Area area)
    {
        ClearError(area);
        if (Chart is not null) return true;
        ShowError(area, _text["Timing.Error.NoDocument"]);
        return false;
    }

    /// <summary>Empty time fields use the playhead anchor; continuous time is explicitly rounded on commit only.</summary>
    private bool TryReadTime(Area area, string fieldName, out ExactBarTime time)
    {
        var field = this.FindControl<TextBox>(fieldName)!;
        if (string.IsNullOrWhiteSpace(field.Text))
        {
            if (_exactPlayhead is { } anchor) { time = anchor; return true; }
            if (ExactBarTimeText.TryParse(Math.Round(_currentBar, 6).ToString("0.######", CultureInfo.InvariantCulture), out time))
                return true;
        }
        else if (ExactBarTimeText.TryParse(field.Text, out time)) return true;
        ShowError(area, _text["Timing.Error.InvalidTime"], field);
        return false;
    }

    private static bool TryReadNumber(TextBox field, out double value) =>
        double.TryParse(field.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private bool TryReadBpm(out double bpm)
    {
        var field = C<TextBox>("BpmValueInput");
        if (TryReadNumber(field, out bpm) && bpm > 0) return true;
        ShowError(Area.Bpm, _text["Timing.Error.InvalidBpm"], field);
        return false;
    }

    private bool TryReadScrollValue(out double value)
    {
        var field = C<TextBox>("ScrollValueInput");
        var v3 = Chart?.FormatVersion == V2Format.MotionVersion;
        if (TryReadNumber(field, out value) && (v3 ? V2Format.IsValidMotionSpeed(value) : value <= V2Format.MaxMotionSpeed && value > 0)) return true;
        ShowError(Area.Scroll, _text[v3 ? "V3.Scroll.Invalid" : "Timing.Error.InvalidScroll"], field);
        return false;
    }

    private bool TryReadCurve(ExactBarTime time, out V2ScrollCurve? curve, EditorEntityKey? except = null)
    {
        var field = this.FindControl<ComboBox>("ScrollCurveChoice")!;
        var tag = (field.SelectedItem as ComboBoxItem)?.Tag as string;
        curve = Enum.TryParse<V2ScrollCurve>(tag, out var selected) ? selected : null;
        if (Chart?.ScrollSpeeds.Any(item => item.Key != except && item.Time > time) != true)
        {
            if (curve == V2ScrollCurve.Custom) { ShowError(Area.Scroll, _text["Curve.Tail"], field); return false; }
            curve = null;
        }
        return true;
    }

    private string? Raise(Area area, IEditorCommand command)
    {
        var error = CommandRequested is { } submit ? submit(command) : _text["Timing.Error.NoDocument"];
        if (error is not null) ShowError(area, error, report: false);
        return error;
    }

    private TextBlock ErrorBlock(Area area) => this.FindControl<TextBlock>($"{area}Error")!;

    private void ShowError(Area area, string message, Control? field = null, bool report = false)
    {
        SetError(area, message);
        var block = ErrorBlock(area);
        if (field is not null)
        {
            _invalidFields[area] = field;
            field.Classes.Add("invalid");
            if (field.IsEffectivelyVisible && field.IsEnabled) field.Focus();
        }
        // Add stays at the top even in a short dock. Reveal its error without asking the
        // author to find the editing area manually, while keeping any focused field editable.
        if (block.IsEffectivelyVisible) block.BringIntoView();
        if (report) ErrorRequested?.Invoke(message);
    }

    private void SetError(Area area, string? error)
    {
        switch (area)
        {
            case Area.Offset: _offset.Error(error); break;
            case Area.Bpm: _bpm.Error(error); break;
            case Area.Scroll: _scroll.Error(error); break;
        }
    }

    private void ClearError(Area area) => SetError(area, null);

    private void DisplayError(Area area, string? error)
    {
        if (error is null && _invalidFields.Remove(area, out var field)) field.Classes.Remove("invalid");
        var block = ErrorBlock(area);
        block.Text = error ?? "";
        block.IsVisible = error is not null;
    }
}
