using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Native input surface for the currently selected rail event. Enter submits the resolved draft;
/// text, invalid state, and ownership live in the timeline draft, not in a second editor model.</summary>
public sealed partial class TimelineEventEditor : UserControl
{
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private TimelineView? _timeline;
    private TimelineEventDraft? _bound;
    private bool _refreshing;
    private T C<T>(string name) where T : Control => this.FindControl<T>(name)!;

    public TimelineEventEditor()
    {
        AvaloniaXamlLoader.Load(this);
        AttachField("EventTime"); AttachField("EventValue"); AttachField("EventExpression");
        C<ComboBox>("EventCurve").SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, C<ComboBox>("EventCurve"))) UpdateDraft(curveChanged: true); };
        RegularEditKeys.Bind(() => _timeline?.SubmitForm(), () => _timeline?.CancelInteraction(),
            C<TextBox>("EventTime"), C<TextBox>("EventValue"), C<TextBox>("EventExpression"), C<ComboBox>("EventCurve"));
        AttachedToVisualTree += (_, _) => { _text.LanguageChanged += Refresh; Refresh(); };
        DetachedFromVisualTree += (_, _) => _text.LanguageChanged -= Refresh;
    }

    internal void Attach(TimelineView view)
    {
        if (ReferenceEquals(_timeline, view)) return;
        if (_timeline is not null) _timeline.EventFormChanged -= Refresh;
        _timeline = view;
        view.EventFormChanged += Refresh;
        Refresh();
    }

    private void AttachField(string name) => C<TextBox>(name).PropertyChanged += (_, e) =>
    {
        if (e.Property == TextBox.TextProperty) UpdateDraft();
    };

    private void Refresh()
    {
        var form = _timeline?.EventForm;
        IsVisible = form is not null;
        if (form is null) { _bound = null; return; }
        var changed = !ReferenceEquals(form, _bound);
        _bound = form;
        var target = form.Target;
        var title = target.MotionTrack switch
        {
            V3EditorMotionTrack.Speed => _text["Timeline.LocalSpeed"],
            V3EditorMotionTrack.Position => _text["Timeline.LocalPosition"],
            V3EditorMotionTrack.HeadPosition => _text["Timeline.HeadPosition"],
            V3EditorMotionTrack.NodePosition => _text["Timeline.NodePosition"],
            _ => _text["Timeline.GlobalScroll"],
        };
        C<TextBlock>("Title").Text = form.IsNew ? _text.Format("Timeline.NewEvent", title) : title;
        C<TextBlock>("Anchor").Text = form.Lane.IsMotion
            ? _text.Format("V3.Motion.Anchor", ExactBarTimeText.Format(form.Lane.Anchor), target.NodeId ?? target.NoteId ?? "")
            : _text["Timeline.ScrollAnchor"];
        var timeLabel = _text[form.Lane.IsMotion ? "V3.Motion.Offset" : "Timing.TimeLabel"];
        C<TextBlock>("TimeLabel").Text = timeLabel;
        AutomationProperties.SetName(C<TextBox>("EventTime"), timeLabel);
        _refreshing = true;
        try
        {
            if (changed)
            {
                C<TextBox>("EventTime").Text = form.Time;
                C<TextBox>("EventValue").Text = form.Value;
                C<TextBox>("EventExpression").Text = form.Expression;
            }
            var choices = new List<Choice> { new(null, _text["V3.Motion.NoCurve"]) };
            choices.AddRange(Enum.GetValues<V2ScrollCurve>().Where(curve => curve != V2ScrollCurve.Linear).Select(curve =>
                new Choice(curve, _text[curve == V2ScrollCurve.Custom ? "Curve.Custom" : $"Inspector.{curve}"])));
            var curveChoice = C<ComboBox>("EventCurve");
            curveChoice.ItemsSource = choices;
            curveChoice.SelectedItem = choices.FirstOrDefault(choice => choice.Curve == (form.Curve == V2ScrollCurve.Linear ? null : form.Curve));
        }
        finally { _refreshing = false; }
        UpdateVisuals(form);
        if (changed && form.IsNew)
            Dispatcher.UIThread.Post(() => { if (ReferenceEquals(_bound, form)) { C<TextBox>("EventTime").Focus(); C<TextBox>("EventTime").SelectAll(); } });
    }

    private void UpdateDraft(bool curveChanged = false)
    {
        if (_refreshing || _timeline is null || _bound is not { } form) return;
        form.Time = C<TextBox>("EventTime").Text ?? "";
        form.Value = C<TextBox>("EventValue").Text ?? "";
        form.Expression = C<TextBox>("EventExpression").Text ?? "";
        if (curveChanged) form.Curve = (C<ComboBox>("EventCurve").SelectedItem as Choice)?.Curve;
        _timeline.ChangeForm(form);
        UpdateVisuals(form);
    }

    private void UpdateVisuals(TimelineEventDraft form)
    {
        var error = C<TextBlock>("EventError");
        error.Text = form.Error ?? "";
        error.IsVisible = form.Error is not null;
        C<TextBox>("EventExpression").IsVisible = form.Curve == V2ScrollCurve.Custom;
        C<Button>("DeleteEvent").IsVisible = !form.IsNew;
        C<Button>("ResetEvent").IsEnabled = form.IsDirty;
    }

    private void Close(object? _, RoutedEventArgs e) { _timeline?.ClearEventSelection(); _timeline?.Focus(); }
    private void Reset(object? _, RoutedEventArgs e) => _timeline?.CancelInteraction();
    private void Delete(object? _, RoutedEventArgs e) { if (_timeline?.DeleteSelectedEvent() == true && !IsVisible) _timeline.Focus(); }
    private sealed record Choice(V2ScrollCurve? Curve, string Text) { public override string ToString() => Text; }
}
