using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Game;

/// <summary>Applies the game's channel and pack-origin rules before handing off local preflight.</summary>
internal static class GameplayStoryboardLoader
{
    internal static LoadedStoryboard? Load(ChartPack pack, LoadedChart chart, double audioDuration, bool verifyVideoMedia = false)
    {
        if (!ChartPack.IsEditorOrInternal || !pack.IsV2 || pack.Installation is not null ||
            pack.DirPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
            return null;
        var local = pack.DirPath.StartsWith("user://", StringComparison.Ordinal)
            ? ProjectSettings.GlobalizePath(pack.DirPath) : pack.DirPath;
        var packRoot = Path.GetFullPath(local);
        var installedRoot = Path.GetFullPath(ProjectSettings.GlobalizePath("user://online/installed"));
        if (StoryboardLocalFiles.Within(installedRoot, packRoot)) return null;
        var bindings = StoryboardAttachmentIndex.Read(packRoot);
        if (!bindings.TryGetValue(chart.ChartId, out var script)) return null;
        return StoryboardAttachment.Prepare(packRoot, script, skipVideoMedia: !verifyVideoMedia)
            .Compile(chart.V2Timeline, audioDuration);
    }
}
