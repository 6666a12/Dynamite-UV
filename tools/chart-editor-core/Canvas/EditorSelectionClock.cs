namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Two independent origins of selection intent on the same loaded chart.
/// The workbench increments Shell when it explicitly chooses a new target; an ordinary graph
/// snapshot only acknowledges Stage events already consumed by the Shell.</summary>
public readonly record struct EditorSelectionClock(long Shell, long Stage)
{
    public EditorSelectionClock ShellChanged() => new(checked(Shell + 1), Stage);
    public EditorSelectionClock StageChanged() => new(Shell, checked(Stage + 1));
    public bool AcceptStage(EditorSelectionClock choice) => choice.Shell == Shell && choice.Stage > Stage;
    public bool AcceptShell(EditorSelectionClock projection) => projection.Shell > Shell ||
        projection.Shell == Shell && projection.Stage >= Stage;
    public EditorSelectionClock Acknowledge(EditorSelectionClock other) => new(Math.Max(Shell, other.Shell), Math.Max(Stage, other.Stage));
}
