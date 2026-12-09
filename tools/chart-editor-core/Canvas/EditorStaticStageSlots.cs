namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Ordered slots of ONE compatible visual family (e.g. BarLine vs material note).
/// Demand is never capped. The spare allowance only bounds already-idle slots after a seek.</summary>
public sealed class EditorStaticStageSlots<T>
{
    private const int IdleAllowance = 4;
    private readonly List<T> _slots = [];
    private int _used, _lastUsed;

    /// <summary>Read the slots published by the most recent Finish in painter order.</summary>
    public T ActiveAt(int index) => (uint)index < (uint)_lastUsed ? _slots[index]
        : throw new ArgumentOutOfRangeException(nameof(index));

    public T Take<TInput>(TInput input, Func<TInput, T> create)
    {
        if (_used == _slots.Count) _slots.Add(create(input));
        return _slots[_used++];
    }

    public void Finish(Action<T> hide, Action<T> release)
    {
        int keep = Math.Min(_slots.Count, _used + IdleAllowance);
        for (int i = _used; i < Math.Min(_lastUsed, keep); i++) hide(_slots[i]);
        for (int i = _slots.Count - 1; i >= keep; i--) release(_slots[i]);
        if (_slots.Count > keep) _slots.RemoveRange(keep, _slots.Count - keep);
        _lastUsed = _used;
        _used = 0;
    }
}
