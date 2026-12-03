namespace DynamiteUniverse.Storyboard.Sdk;

/// <summary>A stable, case-sensitive key and its position on the selected clock.</summary>
public readonly record struct PlacementAnchor<T>(string Key, T Time);

public static class PlacementAnchor
{
    /// <summary>Keys a beat by its canonical exact bar position.</summary>
    public static PlacementAnchor<BarTime> Beat(BarTime at) => new(at.ToString(), at);

    /// <summary>Keys a planned note by its original ID and anchors at its head time.</summary>
    public static PlacementAnchor<BarTime> Note(PlannedNote note)
    {
        if (note is null) throw SceneChecks.Error("A note anchor needs a planned note.", AuthorErrors.Capture());
        return new(note.Id, note.Time);
    }
}

/// <summary>The fragment and independent draw order chosen for one anchor.</summary>
public readonly record struct AnchoredPlacement<T>(PlacementAnchor<T> Anchor, FragmentRef<T> Fragment, int Order = 0);
