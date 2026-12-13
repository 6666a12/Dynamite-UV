using System.Globalization;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Owns only the two cursors into the selected group and their separate drafts.</summary>
public sealed partial class SelectionInspectorView : UserControl
{
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private readonly record struct Target(EditorEntityKey Chart, string Members);
    private readonly record struct Transform(int Mode, string Time, string Position);
    private readonly record struct Properties(int Mode, int Scope, string Width, int Track, int Type);
    private readonly RegularEditDraft<Target, string, Transform> _transform;
    private readonly RegularEditDraft<Target, string, Properties> _properties;
    private EditorDocument? _document;
    private IReadOnlyList<string> _ids = [];
    private EditableNote[] _notes = [];
    private Target? _target;
    private bool _refreshing = true;
    private readonly Action _draftsChanged;
    internal event Action? SubmissionDraftsChanged;
    internal bool HasSubmissionDraft => _transform.HasDraft() || _properties.HasDraft();
    internal void DiscardSubmissionDrafts() { _transform.DiscardAll(); _properties.DiscardAll(); UpdateLabels(); _draftsChanged(); }

    public Func<EditorBatchEdit, string?>? ApplyRequested { get; set; }
    public event Action<string>? LocateRequested;
    private T C<T>(string name) where T : Control => this.FindControl<T>(name)!;

    public SelectionInspectorView()
    {
        AvaloniaXamlLoader.Load(this);
        _transform = new(ReadTransform, LoadTransform, error => ShowError("TransformError", error));
        _properties = new(ReadProperties, LoadProperties, error => ShowError("PropertiesError", error));
        RegularEditKeys.Bind(CommitTransform, ResetTransform, C<ComboBox>("TimeMode"), C<TextBox>("TimeInput"), C<TextBox>("PositionInput"));
        RegularEditKeys.Bind(CommitProperties, ResetProperties, C<ComboBox>("WidthMode"), C<ComboBox>("WidthScope"),
            C<TextBox>("WidthInput"), C<ComboBox>("BatchTrack"), C<ComboBox>("BatchType"));
        _draftsChanged = RegularEditDraftSignal.Observe(() => SubmissionDraftsChanged?.Invoke(),
            C<ComboBox>("TimeMode"), C<TextBox>("TimeInput"), C<TextBox>("PositionInput"), C<ComboBox>("WidthMode"),
            C<ComboBox>("WidthScope"), C<TextBox>("WidthInput"), C<ComboBox>("BatchTrack"), C<ComboBox>("BatchType"));
        AttachedToVisualTree += (_, _) => { _text.LanguageChanged += Localize; Localize(); };
        DetachedFromVisualTree += (_, _) => _text.LanguageChanged -= Localize;
        _refreshing = false;
    }

    public void Show(EditorDocument? document, IReadOnlyList<string> ids)
    {
        var (target, notes) = Resolve(document, ids);
        _refreshing = true;
        try
        {
            // Changing the group invalidates a delta; ordinary refreshes of the same group retain it.
            if (target != _target || !ReferenceEquals(_document, document)) { _transform.Clear(); _properties.Clear(); }
            _document = document; _ids = ids; _target = target; _notes = notes;
            if (target is { } owner)
            {
                _transform.Bind(owner, TransformBaseline(notes), new(0, "0", "0"));
                _properties.Bind(owner, PropertiesBaseline(notes), new(0, 0, WidthBaseline(notes, 0, 0), TrackBaseline(notes), TypeBaseline(notes)));
            }
            C<StackPanel>("PathScope").IsVisible = notes.Any(n => n.Nodes.Count > 0);
            C<ComboBox>("BatchType").IsEnabled = notes.Length > 0 && notes.All(n => EditNoteSelectionCommand.CanConvert(n.Type));
            C<ListBox>("SelectedObjects").ItemsSource = notes.Select(n => $"{n.Id} · {ExactBarTimeText.Format(n.Time)}").ToArray();
            Localize();
        }
        finally { _refreshing = false; }
        UpdateLabels();
        _draftsChanged();
    }

    private static (Target? Target, EditableNote[] Notes) Resolve(EditorDocument? doc, IReadOnlyList<string> ids)
    {
        if (doc is null || ids.Count < 2) return (null, []);
        var chart = doc.SelectedChart;
        var notes = chart.Notes.Where(n => ids.Contains(n.Id)).ToArray();
        return notes.Length != ids.Count ? (null, []) : (new(chart.Key, string.Join("/", notes.Select(n => n.Key.Value).Order())), notes);
    }

    private static string TransformBaseline(EditableNote[] notes) => string.Join(";", notes.OrderBy(n => n.Key.Value).Select(n =>
        $"{n.Time}/{Number(n.Center)}:{string.Join(",", n.Nodes.Select(p => $"{p.Key}/{p.Time}/{Number(p.Center)}"))}"));

    private static string PropertiesBaseline(EditableNote[] notes) => string.Join(";", notes.OrderBy(n => n.Key.Value).Select(n =>
        $"{n.Type}/{n.Track}/{Number(n.Width)}:{string.Join(",", n.Nodes.Select(p => $"{p.Key}/{Number(p.Width)}"))}"));

    private void Localize()
    {
        var tracks = _notes.GroupBy(n => n.Track).Select(g => $"{_text[$"Inspector.{g.Key}Stage"]} {g.Count()}");
        var types = _notes.GroupBy(n => n.Type).Select(g => $"{_text[$"Inspector.{g.Key}"]} {g.Count()}");
        C<TextBlock>("Summary").Text = string.Join(" · ", tracks) + "\n" + string.Join(" · ", types);
        C<TextBox>("WidthInput").PlaceholderText = _text["Batch.Mixed"];
        C<TextBlock>("TypeWarning").Text = C<ComboBox>("BatchType").IsEnabled ? "" : _text["Batch.TypeWarning"];
        UpdateLabels();
    }

    private Transform ReadTransform() => new(C<ComboBox>("TimeMode").SelectedIndex, C<TextBox>("TimeInput").Text ?? "", C<TextBox>("PositionInput").Text ?? "");
    private Properties ReadProperties() => new(C<ComboBox>("WidthMode").SelectedIndex, C<ComboBox>("WidthScope").SelectedIndex,
        C<TextBox>("WidthInput").Text ?? "", C<ComboBox>("BatchTrack").SelectedIndex, C<ComboBox>("BatchType").SelectedIndex);

    private void LoadTransform(Transform input)
    {
        var refreshing = _refreshing;
        _refreshing = true;
        try { (C<ComboBox>("TimeMode").SelectedIndex, C<TextBox>("TimeInput").Text, C<TextBox>("PositionInput").Text) = input; }
        finally { _refreshing = refreshing; }
    }

    private void LoadProperties(Properties input)
    {
        var refreshing = _refreshing;
        _refreshing = true;
        try
        {
            (C<ComboBox>("WidthMode").SelectedIndex, C<ComboBox>("WidthScope").SelectedIndex, C<TextBox>("WidthInput").Text,
                C<ComboBox>("BatchTrack").SelectedIndex, C<ComboBox>("BatchType").SelectedIndex) = input;
        }
        finally { _refreshing = refreshing; }
    }

    private static int TrackBaseline(EditableNote[] notes) =>
        notes.Length > 0 && notes.All(n => n.Track == notes[0].Track) ? (int)notes[0].Track + 1 : 0;
    private static int TypeBaseline(EditableNote[] notes) => notes.Length > 0 && EditNoteSelectionCommand.CanConvert(notes[0].Type) &&
        notes.All(n => n.Type == notes[0].Type) ? (int)notes[0].Type + 1 : 0;
    private static IEnumerable<double> Widths(EditableNote note, bool wholePath) => wholePath
        ? new[] { note.Width }.Concat(note.Nodes.Select(p => p.Width)) : [note.Width];
    private static string WidthBaseline(EditableNote[] notes, int mode, int scope)
    {
        if (mode == 1) return "0";
        var widths = notes.SelectMany(n => Widths(n, scope == 1)).Distinct().Take(2).ToArray();
        return widths.Length == 1 ? Number(widths[0]) : "";
    }

    private void UpdateLabels()
    {
        if (_refreshing) return;
        var input = ReadProperties();
        C<TextBlock>("WidthLabel").Text = (input.Width != WidthBaseline(_notes, input.Mode, input.Scope) ? "● " : "") + _text["Inspector.Width"];
        C<TextBlock>("TrackLabel").Text = (input.Track > 0 && input.Track != TrackBaseline(_notes) ? "● " : "") + _text["Inspector.Track"];
        C<TextBlock>("TypeLabel").Text = (input.Type > 0 && input.Type != TypeBaseline(_notes) ? "● " : "") + _text["Inspector.NoteType"];
        C<TextBlock>("WidthWarning").IsVisible = input.Scope == 1;
        C<TextBlock>("WidthWarning").Text = _text[input.Mode == 0 ? "Batch.WidthWarning" : "Batch.WidthAddWarning"];
    }

    private void WidthChanged(object? sender, TextChangedEventArgs e) => UpdateLabels();
    private void TrackChanged(object? sender, SelectionChangedEventArgs e) => UpdateLabels();
    private void TypeChanged(object? sender, SelectionChangedEventArgs e) => UpdateLabels();
    private void TransformModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshing) return;
        C<TextBox>("TimeInput").Text = ReadTransform().Mode == 1 && _notes.Length > 0 ? ExactBarTimeText.Format(_notes.Min(n => n.Time)) : "0";
    }
    private void WidthModeChanged(object? sender, SelectionChangedEventArgs e) => ResetWidth();
    private void ScopeChanged(object? sender, SelectionChangedEventArgs e) => ResetWidth();
    private void ResetWidth()
    {
        if (_refreshing) return;
        var input = ReadProperties();
        C<TextBox>("WidthInput").Text = WidthBaseline(_notes, input.Mode, input.Scope);
        UpdateLabels();
    }

    private void CommitTransform()
    {
        var (target, notes) = Resolve(_document, _ids);
        if (target is not { } owner || !_transform.IsCurrent(owner, TransformBaseline(notes), _text["Edit.Stale"])) return;
        var input = ReadTransform();
        var text = input.Time.Trim();
        var negative = text.StartsWith('-');
        if (text.StartsWith('+') || negative) text = text[1..];
        var moveStart = input.Mode == 1;
        if (!ExactBarTimeText.TryParse(text, out var time) || !TryDouble(input.Position, out var position))
        { _transform.Error(_text["Batch.InvalidTransform"]); return; }
        if (negative) time = -time;
        if (moveStart && time < ExactBarTime.Zero) { _transform.Error(_text["Batch.InvalidTransform"]); return; }
        var timeChange = moveStart ? time != notes.Min(n => n.Time) : time != ExactBarTime.Zero;
        var positionChange = notes.Any(n => EditorSpatialMath.Add(n.Center, position) != n.Center ||
            n.Nodes.Any(p => EditorSpatialMath.Add(p.Center, position) != p.Center));
        var error = !timeChange && !positionChange ? null : Submit(new() { Time = time, MoveStart = moveStart, PositionDelta = position });
        if (error is null) { Show(_document, _ids); _transform.Complete(owner); }
        else _transform.Error(error);
    }

    private void CommitProperties()
    {
        var (target, notes) = Resolve(_document, _ids);
        if (target is not { } owner || !_properties.IsCurrent(owner, PropertiesBaseline(notes), _text["Edit.Stale"])) return;
        var input = ReadProperties();
        double? width = null;
        var add = input.Mode == 1;
        var whole = input.Scope == 1;
        if (input.Width != WidthBaseline(notes, input.Mode, input.Scope))
        {
            if (!TryDouble(input.Width, out var value) || !add && value <= 0) { _properties.Error(_text["Inspector.InvalidWidth"]); return; }
            if (notes.SelectMany(n => Widths(n, whole)).Any(w => (add ? EditorSpatialMath.Add(w, value) : value) != w)) width = value;
        }
        EditorTrack? track = input.Track > 0 && input.Track != TrackBaseline(notes) ? (EditorTrack)(input.Track - 1) : null;
        V2NoteType? type = C<ComboBox>("BatchType").IsEnabled && input.Type > 0 && input.Type != TypeBaseline(notes) ? (V2NoteType)(input.Type - 1) : null;
        var error = width is null && track is null && type is null ? null : Submit(new()
            { Width = width, AddWidth = add, WholePath = whole, Track = track, Type = type });
        if (error is null) { Show(_document, _ids); _properties.Complete(owner); UpdateLabels(); }
        else _properties.Error(error);
    }

    private void ResetTransform() { Show(_document, _ids); _transform.Revert(); }
    private void ResetProperties() { Show(_document, _ids); _properties.Revert(); UpdateLabels(); }
    private string? Submit(EditorBatchEdit edit) => ApplyRequested is { } apply ? apply(edit) : _text["Batch.Unavailable"];
    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static bool TryDouble(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private void ShowError(string name, string? message)
    {
        var error = C<TextBlock>(name);
        error.Text = message ?? "";
        error.IsVisible = message is not null;
    }

    private void LocateSelected(object? sender, SelectionChangedEventArgs e)
    {
        var index = C<ListBox>("SelectedObjects").SelectedIndex;
        if (!_refreshing && index >= 0 && index < _notes.Length) LocateRequested?.Invoke(_notes[index].Id);
    }
}
