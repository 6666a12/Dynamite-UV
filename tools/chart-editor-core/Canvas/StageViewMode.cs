namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Editor viewport only. These modes never change a chart's authored track or runtime geometry.</summary>
public enum StageViewMode { Left, Center, Right, Unfolded, Effects }

public static class StageViewModes
{
    public static StageViewMode Next(this StageViewMode mode) => mode switch
    {
        StageViewMode.Left => StageViewMode.Center,
        StageViewMode.Center => StageViewMode.Right,
        StageViewMode.Right => StageViewMode.Unfolded,
        StageViewMode.Unfolded => StageViewMode.Effects,
        _ => StageViewMode.Left,
    };

    public static EditorTrack? SingleTrack(this StageViewMode mode) => mode switch
    {
        StageViewMode.Left => EditorTrack.Left,
        StageViewMode.Center => EditorTrack.Center,
        StageViewMode.Right => EditorTrack.Right,
        _ => null,
    };

    public static bool AcceptsNativeMutation(this StageViewMode mode, string action) => mode switch
    {
        StageViewMode.Effects => false,
        StageViewMode.Unfolded => action is "noteMove" or "pathMove",
        _ => action is "place" or "pathAdd" or "pathMove" or "noteMove" or "noteResize",
    };
}
