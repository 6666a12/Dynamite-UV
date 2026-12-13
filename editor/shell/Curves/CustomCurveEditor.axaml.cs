using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>One editor per panel, with unapplied formulas retained by chart and outgoing point.
/// A selection change, stage update, or document refresh is not consent to apply/discard a draft.</summary>
public sealed partial class CustomCurveEditor : UserControl
{
    private const string Custom = "Custom";
    private readonly record struct Target(EditorEntityKey Chart, EditorEntityKey Point);
    private sealed record Draft(string Choice, string Expr, string ChartId, string PointLabel,
        (string Choice, string Expr) Baseline, bool Dirty, bool ProtectFormula, string? ApplyError = null);
    private readonly Dictionary<Target, Draft> _drafts = [];
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private readonly TextBox _input;
    private readonly CurvePlot _plot;
    private readonly TextBlock _notice;
    private readonly Button _discard;
    private ComboBox? _choice;
    private EditorDocument? _document;
    private Target? _target;
    private string _pointLabel = "";
    private string _originalChoice = "", _originalExpr = "", _expr = "", _chosen = "";
    private string? _previewExpr, _error;
    private bool _binding;
    internal bool Locked { get; set; }
    internal event Action? DraftsChanged;
    internal TextBox Input => _input;
    internal bool HasDraft => _drafts.Values.Any(draft => draft.ProtectFormula);
    internal bool HasSubmissionDraft => _drafts.Values.Any(draft => draft.Dirty);
    internal void DiscardSubmissionDrafts()
    {
        if (_drafts.Count == 0) return;
        _drafts.Clear(); Notify(); Restore();
    }
    internal string? PendingLocation
    {
        get
        {
            foreach (var (target, draft) in _drafts)
            {
                if (!draft.ProtectFormula) continue;
                // Resolve the current chart ID even when the draft is hidden during a rename.
                var chart = _document?.Charts.FirstOrDefault(c => c.Key == target.Chart);
                return $"{chart?.Id ?? draft.ChartId} / {draft.PointLabel}";
            }
            return null;
        }
    }
    internal long Revision { get; private set; }

    public CustomCurveEditor()
    {
        AvaloniaXamlLoader.Load(this);
        _input = this.FindControl<TextBox>("ExpressionInput")!;
        _plot = this.FindControl<CurvePlot>("PreviewPlot")!;
        _notice = this.FindControl<TextBlock>("FormulaNotice")!;
        _discard = this.FindControl<Button>("DiscardFormula")!;
        _input.PropertyChanged += (_, e) => { if (!_binding && e.Property == TextBox.TextProperty && _target.HasValue && _chosen == Custom) Change(_chosen, _input.Text ?? ""); };
        _discard.Click += (_, _) => Revert();
        AttachedToVisualTree += (_, _) => { _text.LanguageChanged += RenderState; RenderState(); };
        DetachedFromVisualTree += (_, _) => _text.LanguageChanged -= RenderState;
        IsVisible = false;
    }

    internal void AttachChoice(ComboBox choice)
    {
        _choice = choice;
        choice.SelectionChanged += (_, _) =>
        {
            if (_binding || _target is null || choice.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
            Change(tag, _expr);
        };
    }

    internal void ShowTarget(EditorDocument? doc, EditorEntityKey? key, string? point, string originalChoice, string? originalExpr)
    {
        var documentChanged = !ReferenceEquals(doc, _document);
        var dropped = documentChanged && _drafts.Count != 0;
        if (documentChanged) { _drafts.Clear(); _document = doc; }
        Target? target = doc is not null && key is { } id ? new(doc.SelectedChart.Key, id) : null;
        if (documentChanged || target != _target) _previewExpr = null;
        _target = target;
        _pointLabel = point ?? "";
        _originalChoice = originalChoice; _originalExpr = originalExpr ?? "t";
        Restore();
        if (dropped) Notify();
    }

    private void Restore()
    {
        var draft = _target is { } t ? _drafts.GetValueOrDefault(t) : null;
        _chosen = draft?.Choice ?? _originalChoice;
        _expr = draft?.Expr ?? _originalExpr;
        _binding = true;
        try
        {
            if (_choice is not null) _choice.SelectedItem = _choice.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, _chosen));
            if (_input.Text != _expr) _input.Text = _expr;
        }
        finally { _binding = false; }
        RenderState();
    }

    private void Change(string choice, string expr)
    {
        if (Locked) { Restore(); return; }
        var target = _target!.Value;
        _chosen = choice; _expr = expr;
        var draft = _drafts.GetValueOrDefault(target);
        if (_chosen == _originalChoice && _expr == _originalExpr) _drafts.Remove(target);
        else _drafts[target] = Capture(draft, null);
        Notify(); RenderState();
    }

    private Draft Capture(Draft? previous, string? error)
    {
        var dirty = previous?.Dirty == true || (_chosen, _expr) != (_originalChoice, _originalExpr);
        return new(_chosen, _expr, _document!.SelectedChartId, _pointLabel, previous?.Baseline ?? (_originalChoice, _originalExpr), dirty,
            dirty && (previous?.ProtectFormula == true || _chosen == Custom || _originalChoice == Custom), error);
    }

    private void RenderState()
    {
        var custom = _target.HasValue && _chosen == Custom;
        var draft = _target is { } t ? _drafts.GetValueOrDefault(t) : null;
        _discard.IsVisible = draft?.ProtectFormula == true;
        this.FindControl<StackPanel>("FormulaFields")!.IsVisible = custom;
        if (custom && _previewExpr != _expr)
        {
            _previewExpr = _expr;
            // Reopening an existing formula uses its chart's verified table; new text is a draft.
            try { _plot.Show(_document!.SelectedChart.CurveCache.Resolve(_expr)); _error = null; }
            catch (FormatException ex) { _plot.Show(null); _error = ex.Message; }
        }
        var curve = custom ? _plot.Curve : null;
        _notice.Text = custom && _error is { } parseError ? _text.Format("Curve.Invalid", parseError) : draft?.ApplyError ??
            (curve is not null && (curve.Minimum < 0 || curve.Maximum > 1) ? _text.Format("Curve.Overshoot", curve.Minimum, curve.Maximum) : "");
        _notice.IsVisible = !string.IsNullOrEmpty(_notice.Text);
        IsVisible = custom || _discard.IsVisible || _notice.IsVisible;
    }

    // Add can copy the current inputs but does not own this target's draft or diagnostics.
    internal bool TryReadInput(out string? expression)
    {
        expression = _target.HasValue && _chosen == Custom ? _expr : null;
        if (expression is null || _error is null) return true;
        _input.Focus(); return false;
    }

    internal void Submit(Func<string?, string?> apply)
    {
        if (Locked || !TryReadInput(out var expression)) return;
        var target = _target;
        // The callback may refresh/reselect synchronously. Capture the submitting owner first.
        var draft = target is { } t ? _drafts.GetValueOrDefault(t) : null;
        var submitted = target.HasValue ? Capture(draft, null) : null;
        if (draft is not null && draft.Baseline != (_originalChoice, _originalExpr))
        {
            StoreError(target, submitted, _text["Edit.Stale"]);
            return;
        }
        if (apply(expression) is { } error) { StoreError(target, submitted, error); return; }
        if (target is { } owner && _drafts.Remove(owner)) { Notify(); Restore(); }
    }

    private void StoreError(Target? target, Draft? submitted, string error)
    {
        if (submitted is null || target is not { } owner) return;
        _drafts[owner] = submitted with { ApplyError = error };
        Notify(); RenderState();
    }

    internal void Revert()
    {
        if (_target is { } target && _drafts.Remove(target)) { Notify(); Restore(); }
    }

    internal void DiscardAll()
    {
        if (!HasDraft) return;
        foreach (var key in _drafts.Where(pair => pair.Value.ProtectFormula).Select(pair => pair.Key).ToArray()) _drafts.Remove(key);
        Notify(); Restore();
    }

    private void Notify() { Revision++; DraftsChanged?.Invoke(); }
}
