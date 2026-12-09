namespace DynamiteUniverse.Shared.Chart.V3;

/// <summary>Hold-only visual projection, in unscaled integral units. The remaining author path
/// is distributed across one nonnegative length, so it cannot fold behind its origin.</summary>
public readonly record struct V3HoldProjection(double SourceStart, double SourceEnd, double Origin, double Length)
{
    public double DistanceAt(double source) => SourceEnd <= SourceStart ? Origin :
        Origin + Length * Math.Clamp((source - SourceStart) / (SourceEnd - SourceStart), 0, 1);
}
