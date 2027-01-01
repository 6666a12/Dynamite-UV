using System.Text.Json;
using DynamiteUniverse.Game;
using Godot;
namespace DynamiteUniverse.Ui;

internal sealed class MenuPreferences
{
    private const string Path = "user://menu.json";
    public string Theme { get; set; } = "glacier";
    public int Quality { get; set; }
    public bool Reflections { get; set; }
    public bool LoopPreview { get; set; }
    public bool SimpleHud { get; set; }
    public bool ShortIntro { get; set; }
    public int ResultStyle { get; set; }
    public bool TimingFeedback { get; set; } = true;
    public bool HitFlash { get; set; } = true;
    public string LastDifficulty { get; set; } = "";
    public Dictionary<string, string> Played { get; set; } = new();
    public Finish Look => Finish.Named(Theme);

    public static MenuPreferences Load()
    {
        if (Godot.FileAccess.FileExists(Path)) try
            {
                var result = JsonSerializer.Deserialize<MenuPreferences>(Godot.FileAccess.GetFileAsString(Path)) ?? new();
                result.Theme = result.Look.Id; result.Quality = Math.Clamp(result.Quality, 0, 2); result.ResultStyle = Math.Clamp(result.ResultStyle, 0, 2);
                result.Played ??= new(); result.LastDifficulty ??= ""; return result;
            }
            catch (Exception ex) { GD.PushWarning(ex.Message); }
        return new();
    }
    public bool Save()
    {
        if (Video.VideoCaptureInvocation.IsDedicatedBuild) return false;
        try
        {
            SettingsFilePersistence.Write(ProjectSettings.GlobalizePath(Path),
                JsonSerializer.Serialize(this, new JsonSerializerOptions { IgnoreReadOnlyProperties = true }));
            return true;
        }
        catch (Exception ex) { GD.PushWarning(ex.Message); return false; }
    }
}
