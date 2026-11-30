using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Shared.Score;

namespace DynamiteUniverse;

/// <summary>
/// Godot persistence wrapper around the shared score codec. Legacy packId:diff records remain
/// historical and never answer current four-part identity queries.
/// </summary>
public sealed class ScoreStore
{
    private const string SavePath = "user://scores.json";
    private readonly ModeScoreStore _core = new();
    private readonly DeferredScoreSave _save;
    private ModeScoreFile? _persistence;
    private ModeScoreFile Persistence => _persistence ??= new(
        ProjectSettings.GlobalizePath(SavePath), _core);

    public ScoreStore() => _save = new(() => Persistence.Save(), DeferSave, WarnSaveFailure);

    /// <summary>Whether the in-memory BEST scores still need a successful file commit.</summary>
    public bool HasPendingSave => _save.IsDirty;

    public static string KeyOf(string packId, string diff) => ScoreStoreCore.KeyOf(packId, diff);
    public static string GradeOf(double clearPercent) => ScoreStoreCore.GradeOf(clearPercent);

    public static string CurrentMode => GameSession.Settings.GameplayMode == GameplayMode.Hardcore ? "hardcore" : "standard";
    public ScoreRecord? Get(ScoreIdentity identity, string? mode = null) => _core.For(mode ?? CurrentMode).Get(identity);

    public bool TryUpdate(ScoreIdentity identity, ScoreRecord candidate, string? mode = null) =>
        _save.AfterScoreAttempt(_core.For(mode ?? CurrentMode).TryUpdate(identity, candidate));

    public ScoreRecord? Get(string packId, string diff, string? mode = null) => _core.For(mode ?? CurrentMode).GetLegacy(packId, diff);

    public bool TryUpdate(string packId, string diff, ScoreRecord candidate, string? mode = null) =>
        _save.AfterScoreAttempt(_core.For(mode ?? CurrentMode).TryUpdateLegacy(packId, diff, candidate));

    public void Load()
    {
        try
        {
            Persistence.Load();
        }
        catch (Exception e)
        {
            GD.PushWarning($"ScoreStore: 读取 {SavePath} 失败，保留当前成绩；下次保存前备份原文件。{e.Message}");
        }
    }

    public void LoadJson(string json) => _core.LoadJson(json);
    public string SaveJson() => _core.SaveJson();

    public void SaveDeferred() => _save.Request();

    private static void DeferSave(double seconds, Action save)
    {
        if (seconds == 0)
        {
            Callable.From(save).CallDeferred();
            return;
        }

        // The timer belongs to the process scene tree, not the results/gameplay node.
        if (Engine.GetMainLoop() is not SceneTree tree)
            throw new InvalidOperationException("No scene tree for score save retry.");
        tree.CreateTimer(seconds, ignoreTimeScale: true).Timeout += () => save();
    }

    private static void WarnSaveFailure(Exception error, bool retry) => GD.PushWarning(
        $"ScoreStore: {SavePath} 尚未保存，" + (retry ? "将自动重试。" : "将在后续结算时重试。") + error.Message);
}
