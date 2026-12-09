namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Time displacement of one PAN gesture. Clamp the displayed time, never the accumulated
/// pointer travel, so returning to the press point also returns to the original time.</summary>
public sealed class EditorPanClock(double second, double pixelsPerSecond)
{
    private double _origin = second;
    private double _pixelsPerSecond = pixelsPerSecond;
    private double _travel;
    public double Origin => _origin;

    public double Move(double designDelta, double? end)
    {
        _travel += designDelta;
        var target = _pixelsPerSecond > 0 ? _origin + _travel / _pixelsPerSecond : _origin;
        // Retain a bar-zero pre-roll anchor even though normal PAN browse stops at 0 seconds.
        return Math.Clamp(target, Math.Min(0, _origin), Math.Max(end ?? double.PositiveInfinity, _origin));
    }

    public void Rebase(double second, double pixelsPerSecond)
    {
        _origin = second;
        _pixelsPerSecond = pixelsPerSecond;
        _travel = 0;
    }
}
