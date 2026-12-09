using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

public enum V3EditorMotionTrack { Speed, Position, HeadPosition, NodePosition }

/// <summary>An entire track is one edit. The document validates the resulting v3 graph before publishing history.</summary>
public sealed class SetV3MotionTrackCommand(EditorEntityKey noteKey, V3EditorMotionTrack track,
    IReadOnlyList<V3MotionKey> keys, EditorEntityKey? nodeKey = null) : IEditorCommand
{
    private readonly V3MotionKey[] _keys = keys.ToArray();
    private IReadOnlyList<V3MotionKey>? _before;

    public void Execute(EditorDocument document)
    {
        var (current, assign) = Bind(document);
        _before ??= current.ToArray();
        assign(_keys.ToArray());
    }

    public void Undo(EditorDocument document)
    {
        var (_, assign) = Bind(document);
        assign((_before ?? throw new InvalidOperationException("Motion track has not been edited.")).ToArray());
    }

    private (IReadOnlyList<V3MotionKey>, Action<IReadOnlyList<V3MotionKey>>) Bind(EditorDocument document)
    {
        if (document.FormatVersion != 3) throw new InvalidOperationException("Motion keyframes require a v3 project.");
        var note = document.SelectedChart.Notes.SingleOrDefault(note => note.Key == noteKey)
            ?? throw new InvalidOperationException("The note for this motion track is no longer in the chart.");
        return track switch
        {
            V3EditorMotionTrack.Speed => (note.SpeedKeys, keys => note.SpeedKeys = keys),
            V3EditorMotionTrack.Position => (note.PositionKeys, keys => note.PositionKeys = keys),
            V3EditorMotionTrack.HeadPosition when note.Type is V2NoteType.Hold or V2NoteType.Mixer =>
                (note.HeadPositionKeys, keys => note.HeadPositionKeys = keys),
            V3EditorMotionTrack.NodePosition when note.Nodes.SingleOrDefault(node => node.Key == nodeKey) is { } node =>
                (node.PositionKeys, keys => node.PositionKeys = keys),
            _ => throw new InvalidOperationException("The position track no longer has an authored head or path node."),
        };
    }
}
