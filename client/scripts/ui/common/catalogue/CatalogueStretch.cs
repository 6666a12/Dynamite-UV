namespace DynamiteUniverse.Ui;

/// <summary>Visual-only edge pull. Distances are in material pixels, measured inward from
/// the clamped edge; native scroll position, page size and row rectangles never change.</summary>
internal sealed class CatalogueStretch
{
    internal const int GapLimit = 12; // Covers the densest supported deck's visible rows.

    private float _releaseStart;
    private double _releaseAge;
    public float Pull { get; private set; } // Negative at the top, positive at the bottom.
    public bool Active => Pull != 0f;

    public void Drag(float overflow, float limit)
    {
        var distance = Math.Abs(overflow);
        Pull = Math.Sign(overflow) * (limit * (distance / (distance + 64f)));
        _releaseStart = 0f;
    }

    public void Nudge(float direction, float limit)
    {
        // Repeated wheel ticks can refresh the pulse, but never stack into a drag-sized pull.
        if (limit <= 0f) { Reset(); return; }
        var amount = limit * .42f;
        if (Math.Sign(Pull) != Math.Sign(direction) || Math.Abs(Pull) < amount)
            Pull = Math.Sign(direction) * amount;
        Release();
    }

    public void Release()
    {
        _releaseStart = Pull;
        _releaseAge = 0d;
    }

    public void Step(double delta)
    {
        if (_releaseStart == 0f) return;
        _releaseAge += delta;
        double t = _releaseAge * 26d;
        Pull = (float)(_releaseStart * ((1d + t) * Math.Exp(-t)));
        if (Math.Abs(Pull) < .2f) Reset();
    }

    public void Reset() => Pull = _releaseStart = 0f;

    public float PerGap(int count) => Math.Abs(Pull) / Math.Max(2, count);

    public static float Project(float distance, ReadOnlySpan<CatalogueGap> gaps, float extra)
    {
        float offset = 0f;
        foreach (var gap in gaps)
        {
            if (distance <= gap.Start) break;
            offset += extra * Math.Clamp((distance - gap.Start) / (gap.End - gap.Start), 0f, 1f);
        }
        return distance + offset;
    }

    // Keep in step with unstretch_y in catalogue_drum.gdshader. Linear inside the gap,
    // translation elsewhere, so rows never change their material height.
    public static float MaterialAt(float distance, ReadOnlySpan<CatalogueGap> gaps, float extra)
    {
        float offset = 0f;
        foreach (var gap in gaps)
        {
            float start = gap.Start + offset;
            if (distance <= start) break;
            float length = gap.End - gap.Start;
            if (distance < start + length + extra)
                return gap.Start + (distance - start) * (length / (length + extra));
            offset += extra;
        }
        return distance - offset;
    }
}

internal readonly record struct CatalogueGap(float Start, float End);
