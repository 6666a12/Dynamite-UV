using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Ui;

// Layout, hit targets and reset actions are derived from this single ordered list.
internal sealed class SettingsBook
{
    internal enum Kind { Group, Slider, Switch, Options, Offset, Action }
    internal sealed record Row(int Id, int Section, float Top, float Height, Kind Kind, string Name,
        Func<int>? Read, Action<int>? Write, int Default, int Min, int Max, int Step, string[] Items, string Route);
    internal static readonly string[] Labels = ["游玩设置", "游玩界面", "音符与特效", "声音设置", "界面与动效", "操作偏好", "配置管理"];
    internal static readonly string[] Motions = ["完整", "减弱", "关闭"], Qualities = ["高", "标准", "节能"];
    private static readonly int[] Residual = [0, 200, 300, 450];
    internal List<Row> Rows { get; } = new();
    internal List<float> Begins { get; } = new();
    internal float End { get; private set; }
    private readonly GameSettings _config;
    private readonly MenuPreferences _pref;
    public SettingsBook(GameSettings c, MenuPreferences p)
    {
        _config = c; _pref = p;
        var init = new GameSettings();
        int group = -1;
        void Add(Kind kind, string label, Func<int>? read = null, Action<int>? write = null, int standard = 0,
            int min = 0, int max = 1, int step = 1, string[]? items = null, string route = "")
        {
            float h = kind == Kind.Group ? 127 : 126;
            Rows.Add(new(Rows.Count, group, End, h, kind, label, read, write, standard, min, max, step, items ?? [], route));
            End += h;
        }
        void Group() { if (group >= 0) End += 40; Begins.Add(End); Add(Kind.Group, Labels[++group]); }
        void Switch(string label, Func<bool> get, Action<bool> set, bool initial)
            => Add(Kind.Switch, label, () => get() ? 1 : 0, n => set(n != 0), initial ? 1 : 0);
        void Choice(string label, string[] names, Func<int> get, Action<int> set, int initial = 0)
            => Add(Kind.Options, label, get, set, initial, items: names);
        void Link(string label, string route, string button)
            => Add(Kind.Action, label, items: [button], route: route);

        Group();
        Add(Kind.Slider, "落速", () => c.FallSpeedLevel, v => c.FallSpeedLevel = v, GameplayFallSpeed.DefaultLevel,
            GameplayFallSpeed.MinimumLevel, GameplayFallSpeed.MaximumLevel, route: "speed");
        Add(Kind.Offset, "判定偏移", () => c.TimingOffsetMs, v => c.TimingOffsetMs = v, 0, -300, 300);
        Link("节拍校准", "calibrate", "开始校准");
        Choice("判定模式", ["Standard", "Hardcore"], () => c.GameplayMode == GameplayMode.Hardcore ? 1 : 0,
            v => c.GameplayMode = v == 1 ? GameplayMode.Hardcore : GameplayMode.Standard);

        Group();
        Choice("HUD 模式", ["完整", "极简"], () => p.SimpleHud ? 1 : 0, v => p.SimpleHud = v == 1);
        Switch("判定浮字", () => c.JudgeTextEnabled, v => c.JudgeTextEnabled = v, true);
        Switch("早晚提示", () => p.TimingFeedback, v => p.TimingFeedback = v, true);
        Add(Kind.Slider, "背景压暗", () => c.BackgroundDimPercent, v => c.BackgroundDimPercent = v, init.BackgroundDimPercent, 0, 100, 5);
        if (ChartPack.IsEditorOrInternal)
        {
            Switch("谱面演出", () => c.StoryboardEnabled, v => c.StoryboardEnabled = v, true);
            Switch("允许演出改变游玩界面", () => c.StoryboardHudEnabled, v => c.StoryboardHudEnabled = v, true);
            Choice("演出内存预算", ["128 MiB", "256 MiB"], () => c.EffectiveStoryboardMemoryMiB == 128 ? 0 : 1,
                v => c.StoryboardMemoryMiB = v < 0 ? 0 : v == 0 ? 128 : 256, -1);
            Choice("演出 3D 画质", ["节能", "标准", "高"], () => (int)c.StoryboardQuality, v => c.StoryboardQuality = (StoryboardRenderQuality)v, 1);
        }

        Group();
        Add(Kind.Slider, "音符亮度", () => c.NoteBrightnessPercent, v => c.NoteBrightnessPercent = v, 130, 80, 140, 5);
        Choice("命中效果", Motions, () => (int)c.HitEffectLevel, v => c.HitEffectLevel = (HitEffectLevel)v);
        Add(Kind.Slider, "爆发尺度", () => c.FlashIntensityPercent, v => c.FlashIntensityPercent = v, 100, 60, 150, 5);
        Switch("闪光", () => p.HitFlash, v => p.HitFlash = v, true);
        Choice("命中残影", ["关闭", "0.20 s", "0.30 s", "0.45 s"], () => Array.IndexOf(Residual, c.HitResidualMs), v => c.HitResidualMs = Residual[v], 2);
        Link("音符配色", "palette", "编辑配色");

        Group();
        Add(Kind.Slider, "音乐", () => c.MusicVolume, v => c.MusicVolume = v, 80, 0, 100, route: "Music");
        Add(Kind.Slider, "打击音", () => c.HitVolume, v => c.HitVolume = v, 80, 0, 100, route: "Hit");
        Add(Kind.Slider, "界面音", () => c.UiVolume, v => c.UiVolume = v, 80, 0, 100, route: "UI");

        Group();
        Link("界面主题", "themes", "选择主题");
        Choice("界面动效", Motions, () => (int)c.MotionMode, v => c.MotionMode = (UiMotionMode)v);
        Choice("菜单画质", Qualities, () => p.Quality, v => p.Quality = v);
        Choice("进歌展示", ["完整", "精简"], () => p.ShortIntro ? 1 : 0, v => p.ShortIntro = v == 1);
        Choice("结算展示", ["完整", "仅特殊成绩", "精简"], () => p.ResultStyle, v => p.ResultStyle = v);

        Group();
        Switch("循环试听", () => p.LoopPreview, v => p.LoopPreview = v, false);
        Switch("自动演示", () => c.AutoEnabled, v => c.AutoEnabled = v, false);
        Switch("左右镜像", () => c.MirrorEnabled, v => c.MirrorEnabled = v, false);

        Group();
        Link("游玩配置码", "game-code", "导入 / 导出");
        Link("配色码", "color-code", "导入 / 导出");
        Link("重置全部设置", "reset", "恢复默认");
    }
    public void Reset(int section)
    {
        if (section < 0) _config.ResetToDefaults();
        foreach (var row in Rows)
        {
            if (section < 0 || row.Section == section) row.Write?.Invoke(row.Default);
        }
        if (section is 0 or -1) _config.CalibrationTargetSamples = CalibrationStats.DefaultTargetSamples;
        if (section is 4 or -1) { _pref.Theme = Finish.All[0].Id; _pref.Reflections = false; }
    }
}
