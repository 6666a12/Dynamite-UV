using System.Globalization;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

/// <summary>Defines a row-major grid in source PNG pixels, without an outer trailing gap.</summary>
public readonly record struct GridSheet(int X, int Y, int CellWidth, int CellHeight,
    int Columns, int Rows, int GapX = 0, int GapY = 0);

public enum SequencePlayback { Loop, OnceHold }

internal static class GridSequenceBuilder
{
    // Per author call, not a UVSB limit. Repeated indices still occupy frame slots.
    internal const int MaxGridFrames = 262_144;

    internal static Sequence Create(SceneBuilder scene, string idPrefix, AssetRef image, GridSheet grid,
        ReadOnlySpan<int> indices, SequenceMs frameDuration, SequencePlayback playback, SequenceMs phase)
    {
        scene.Assets.State.AssertAuthoring();
        var call = AuthorErrors.Capture();
        if (string.IsNullOrEmpty(idPrefix)) throw SceneChecks.Error("GridSequence requires a nonempty ID prefix.", call);
        if (!scene.Assets.Owns(image))
            throw SceneChecks.Error("A grid sheet must crop a whole image registered in this build.", call, id: idPrefix);
        if (grid.X < 0 || grid.Y < 0 || grid.CellWidth <= 0 || grid.CellHeight <= 0 ||
            grid.Columns <= 0 || grid.Rows <= 0 || grid.GapX < 0 || grid.GapY < 0)
            throw SceneChecks.Error("Grid sheet requires nonnegative origin and gaps, and positive cell size and grid dimensions.", call, id: idPrefix);
        var strideX = (long)grid.CellWidth + grid.GapX;
        var strideY = (long)grid.CellHeight + grid.GapY;
        if (grid.X + (grid.Columns - 1L) * strideX + grid.CellWidth > image.Info.Width ||
            grid.Y + (grid.Rows - 1L) * strideY + grid.CellHeight > image.Info.Height)
            throw SceneChecks.Error("Grid sheet does not fit inside the source image.", call, image.Call, idPrefix);
        if (indices.IsEmpty) throw SceneChecks.Error("Grid sequence needs at least one cell index.", call, id: idPrefix);
        if (indices.Length > MaxGridFrames)
            throw SceneChecks.Error($"A grid sequence may contain at most {MaxGridFrames} frame entries.", call, id: idPrefix);
        if (frameDuration.Numerator == 0) throw SceneChecks.Error("Frame duration must be positive.", call, id: idPrefix);
        if (playback is not (SequencePlayback.Loop or SequencePlayback.OnceHold))
            throw SceneChecks.Error("Unknown grid sequence playback mode.", call, id: idPrefix);
        if (StoryboardSequenceTiming.DurationError(frameDuration.Exact * indices.Length) is { } error)
            throw SceneChecks.Error(error, call, id: idPrefix);
        var count = (long)grid.Columns * grid.Rows;
        var cancellation = scene.Assets.State.Cancellation;
        // Only allocate a distinct-index set if this grid AND this selection could exceed the limit.
        HashSet<int>? distinct = count > StoryboardLimits.MaxCompiledTextureUses && indices.Length > StoryboardLimits.MaxCompiledTextureUses ? [] : null;
        for (var i = 0; i < indices.Length; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var index = indices[i];
            if (index < 0 || index >= count)
                throw SceneChecks.Error($"Grid cell index {index.ToString(CultureInfo.InvariantCulture)} is out of range.", call, id: idPrefix);
            if (distinct is not null && distinct.Add(index) && distinct.Count > StoryboardLimits.MaxCompiledTextureUses)
                throw SceneChecks.Error($"A grid sequence may use at most {StoryboardLimits.MaxCompiledTextureUses} distinct cells.", call, id: idPrefix);
        }

        var cells = new Dictionary<int, Frame>();
        var frames = new Frame[indices.Length];
        for (var i = 0; i < frames.Length; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var index = indices[i];
            if (!cells.TryGetValue(index, out var frame))
            {
                var id = $"{idPrefix}:{index.ToString(CultureInfo.InvariantCulture)}";
                var x = (int)(grid.X + index % grid.Columns * strideX);
                var y = (int)(grid.Y + index / grid.Columns * strideY);
                frame = Frame.Of(scene.Region(id, image, x, y, grid.CellWidth, grid.CellHeight), frameDuration);
                cells.Add(index, frame);
            }
            frames[i] = frame;
        }
        return Sequence.FromValidatedGrid(playback == SequencePlayback.Loop, phase, frames);
    }
}
