using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DynamiteUniverse.Editor.Shell;

/// <summary>Handles only the explicit, unmodified editing keystroke on a group's inputs.</summary>
internal static class RegularEditKeys
{
    private static readonly ConditionalWeakTable<TopLevel, Presses> TopLevelPresses = new();

    internal static void Bind(Action submit, Action reset, params Control[] fields)
    {
        foreach (var field in fields)
        {
            var detached = new Presses(null);
            Presses State() => TopLevel.GetTopLevel(field) is { } root ? TopLevelPresses.GetValue(root, owner => new(owner)) : detached;
            // Install the top-level key monitor before the first key reaches an attached field.
            field.AttachedToVisualTree += (_, _) => { State(); };
            field.AddHandler(InputElement.KeyUpEvent, (_, e) => State().Release(e), RoutingStrategies.Tunnel, handledEventsToo: true);
            field.AddHandler(InputElement.KeyDownEvent, (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Escape)) return;
                var first = State().Observe(e);
                if (e.KeyModifiers != KeyModifiers.None || !field.IsEffectivelyEnabled || !field.IsEffectivelyVisible ||
                    field is ComboBox { IsDropDownOpen: true } ||
                    field is TextBox text && text.GetVisualDescendants().OfType<TextPresenter>()
                        .Any(presenter => !string.IsNullOrEmpty(presenter.PreeditText))) return;
                e.Handled = true;
                if (!first) return;
                if (e.Key == Key.Enter) submit();
                else reset();
            }, RoutingStrategies.Tunnel);
            if (field is ComboBox choice)
            {
                // A native popup can be its own visual root. Keep the physical press latched
                // when Enter picks an item and focus returns to the now-closed ComboBox.
                Control? child = null;
                void Down(object? _, KeyEventArgs e) => State().Observe(e);
                void Up(object? _, KeyEventArgs e) => State().Release(e);
                choice.TemplateApplied += (_, e) =>
                {
                    child?.RemoveHandler(InputElement.KeyDownEvent, Down);
                    child?.RemoveHandler(InputElement.KeyUpEvent, Up);
                    child = e.NameScope.Find<Popup>("PART_Popup")?.Child;
                    child?.AddHandler(InputElement.KeyDownEvent, Down, RoutingStrategies.Tunnel, handledEventsToo: true);
                    child?.AddHandler(InputElement.KeyUpEvent, Up, RoutingStrategies.Tunnel, handledEventsToo: true);
                };
            }
        }
    }

    private sealed class Presses
    {
        private readonly HashSet<Key> _held = [];
        private KeyEventArgs? _event;
        private bool _first;

        internal Presses(TopLevel? owner)
        {
            owner?.AddHandler(InputElement.KeyDownEvent, (_, e) => Observe(e), RoutingStrategies.Tunnel, handledEventsToo: true);
            owner?.AddHandler(InputElement.KeyUpEvent, (_, e) => Release(e), RoutingStrategies.Tunnel, handledEventsToo: true);
            if (owner is Window window) window.Deactivated += (_, _) => { _held.Clear(); _event = null; };
        }

        internal bool Observe(KeyEventArgs e)
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return false;
            if (!ReferenceEquals(_event, e))
            {
                _event = e;
                _first = _held.Add(e.Key);
            }
            return _first;
        }

        internal void Release(KeyEventArgs e)
        {
            _held.Remove(e.Key);
            _event = null;
        }
    }
}

/// <summary>Publish once after synchronous field loads/refreshes, rather than during a partial rebind.</summary>
internal static class RegularEditDraftSignal
{
    internal static Action Observe(Action notify, params Control[] fields)
    {
        var queued = false;
        void Queue()
        {
            if (queued) return;
            queued = true;
            Dispatcher.UIThread.Post(() => { queued = false; notify(); });
        }
        foreach (var field in fields)
            field.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBox.TextProperty || e.Property == SelectingItemsControl.SelectedIndexProperty ||
                    e.Property == ToggleButton.IsCheckedProperty) Queue();
            };
        return Queue;
    }
}

/// <summary>Owns draft fields and diagnostics by stable target, independent of focus and refresh.</summary>
internal sealed class RegularEditDraft<TKey, TBaseline, TFields>(
    Func<TFields> read, Action<TFields> load, Action<string?> showError) where TKey : notnull
{
    private sealed record Binding(TKey Key, TBaseline Baseline, TFields Fields);
    private sealed record Pending(TBaseline Baseline, TFields Fields, bool Dirty, string? Error);
    private readonly Dictionary<TKey, Pending> _pending = [];
    private Binding? _current;
    private string? _error;

    internal void Bind(TKey key, TBaseline baseline, TFields fields)
    {
        Capture();
        _current = new(key, baseline, fields);
        Restore();
    }

    internal void Unbind()
    {
        Capture();
        _current = null;
        Error(null);
    }

    internal void Clear()
    {
        _current = null;
        _pending.Clear();
        Error(null);
    }

    internal bool HasDraft(Func<TKey, bool>? include = null)
    {
        if (_current is { } current && (include is null || include(current.Key)) &&
            !EqualityComparer<TFields>.Default.Equals(read(), current.Fields)) return true;
        return _pending.Any(pair => pair.Value.Dirty && (include is null || include(pair.Key)) &&
            (_current is null || !EqualityComparer<TKey>.Default.Equals(pair.Key, _current.Key)));
    }

    internal void DiscardAll()
    {
        _pending.Clear();
        if (_current is not null) Restore();
        else Error(null);
    }

    internal bool IsCurrent(TKey key, TBaseline baseline, string staleError)
    {
        Capture();
        if (_current is { } current && EqualityComparer<TKey>.Default.Equals(current.Key, key) &&
            EqualityComparer<TBaseline>.Default.Equals(_pending.TryGetValue(key, out var draft) ? draft.Baseline : current.Baseline, baseline))
            return true;
        Error(staleError);
        return false;
    }

    internal void Complete(TKey key)
    {
        _pending.Remove(key);
        if (_current is { } current && EqualityComparer<TKey>.Default.Equals(current.Key, key)) Restore();
    }

    internal void Revert()
    {
        if (_current is { } current) Complete(current.Key);
        else Error(null);
    }

    internal void Error(string? error)
    {
        _error = error;
        showError(error);
    }

    private void Capture()
    {
        if (_current is not { } current) return;
        var fields = read();
        var dirty = !EqualityComparer<TFields>.Default.Equals(fields, current.Fields);
        if (!dirty && _error is null)
            _pending.Remove(current.Key);
        else
            _pending[current.Key] = new(_pending.TryGetValue(current.Key, out var draft) ? draft.Baseline : current.Baseline, fields, dirty, _error);
    }

    private void Restore()
    {
        if (_current is not { } current) return;
        if (_pending.TryGetValue(current.Key, out var draft))
        {
            if (!EqualityComparer<TFields>.Default.Equals(read(), draft.Fields)) load(draft.Fields);
            Error(draft.Error);
        }
        else
        {
            if (!EqualityComparer<TFields>.Default.Equals(read(), current.Fields)) load(current.Fields);
            Error(null);
        }
    }
}
