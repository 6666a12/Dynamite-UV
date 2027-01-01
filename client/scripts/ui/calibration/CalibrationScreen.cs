using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

public partial class CalibrationScreen : TouchPage
{
    private readonly CalibrationBeatSource _beat = new();
    private CalibrationSampling _sampling = null!;
    private readonly List<NotePaletteSpecimen> _notes = new();
    private readonly Chassis _chassis = new();
    private const float LineY = 898, LaneTop = 157, LaneX = 895;
    private const double Period = CalibrationBeatSource.BarSeconds;
    private float _pulse, _sampleLight;
    private double _now;
    private HitResult? _last;
    private bool _live;
    private SamplingPhase Phase => _sampling.Phase;
    private bool ReadyPhase => Phase == SamplingPhase.Ready;
    private bool Done => Phase == SamplingPhase.Complete;
    private double Speed => GameplayStageGeometry.BaseFallSpeedPx * Config.FallSpeedMultiplier;
    partial void SampleTaken(double time, HitResult hit);
    internal int Accepted => _sampling.Count;
    protected override void Setup()
    {
        AddChild(_chassis); _chassis.Set(Style, 0, 1, 0, false, V(880, 450), 1);
        _sampling = new(Period, Config.CalibrationTargetSamples);
        int count = (int)Math.Ceiling((LineY - LaneTop) / (Speed * Period)) + 1;
        for (int i = 0; i < count; i++)
        {
            var note = new NotePaletteSpecimen { Visible = false };
            AddChild(note);
            note.Configure(NoteType.Tap, Config.ActiveNotePalette.Tap, 333, Config.NoteBrightnessScale);
            _notes.Add(note);
        }
    }
    protected override void Arrived() { _beat.Start(this); _live = true; }
    public override void _ExitTree() { if (_live) _beat.Pause(); }
    protected override void Back()
    {
        if (!TransitionDirector.Navigate(UiRoutes.Settings, TransitionKind.Back)) Say("无法返回设置", true);
    }
    private void Strike()
    {
        if (!_live || Done) return;
        double now = _beat.SongPositionSeconds();
        var result = _sampling.Hit(now);
        _last = result;
        if (result.Outcome == HitOutcome.Accepted) _sampleLight = 1;
        SampleTaken(now, result);
    }
    protected override void TouchStart(string key, Vector2 at)
    {
        // Timestamp on contact, without waiting for touch-up or a visual transition.
        if (key == "hit") Strike();
    }
    protected override void Command(string key)
    {
        switch (key)
        {
            case "back": Back(); break;
            case "less":
            case "more":
                int goal = _sampling.TargetSamples;
                if (_sampling.TrySetTargetSamples(goal + (key == "less" ? -4 : 4)))
                {
                    Config.CalibrationTargetSamples = _sampling.TargetSamples;
                    if (!Config.TrySave())
                    {
                        _sampling.TrySetTargetSamples(goal); Config.CalibrationTargetSamples = goal;
                        Say("目标样本数未能保存", true);
                    }
                }
                break;
            case "start": if (ReadyPhase) Strike(); break;
            case "restart": _sampling.Restart(); _last = null; _sampleLight = 0; break;
            case "apply":
                int original = Config.TimingOffsetMs;
                if (Done && _sampling.Stats.SuggestedOffset(original) is { } target)
                {
                    Config.TimingOffsetMs = target;
                    if (Config.TrySave()) Back();
                    else { Config.TimingOffsetMs = original; Say("无法保存偏移，样本已保留", true); }
                }
                break;
        }
    }
    protected override void Step(float dt)
    {
        _now = _beat.SongPositionSeconds();
        _sampleLight = Off ? 0 : Math.Max(0, _sampleLight - dt / .23f);
        _pulse = Done ? 0 : 1 - Range((float)(_now % Period), 0, .135f);
        double next = Math.Max(0, Math.Ceiling(_now / Period)) * Period;
        for (int i = 0; i < _notes.Count; i++)
        {
            var n = _notes[i];
            var y = LineY - (float)((next + Period * i - _now) * Speed);
            n.Visible = Done ? i == 0 : y >= LaneTop + 15;
            n.Position = V(LaneX, Done ? LineY : y);
            n.Modulate = White.A(Done ? .32f : 1);
        }
        if (Done && Pressed == "hit") CancelInput();
    }
    private static string Signed(double? v)
        => v is { } ms ? Math.Round(ms, MidpointRounding.AwayFromZero).ToString("+0;-0;0") + " ms" : "— ms";
    protected override void PaintPage()
    {
        var p = Pen;
        p.Fill(new(0, 0, 1920, 1080), Night.A(.19f));
        p.Quad(V(455, 0), V(1919, 0), V(1919, 1080), V(50, 1080), Night, Night, Shadow, Night);
        p.Poly(Style.Alloy.A(.17f), V(1626, 0), V(1920, 0), V(1920, 1080), V(1207, 1080));
        Banner("节拍校准", "CALIBRATION", 593);
        p.Cut(new(69, 253, 419, 519), 0, Style.Ink.Lerp(Night, .75f), Night.A(.88f), 3);
        p.Type("120  BPM", 117, 323, 20, Steel, 280, Display);
        p.Type(ReadyPhase ? "准备" : Done ? "已完成" : "采样中", 117, 397, 50, White);
        p.Type(ReadyPhase ? "目标样本" : "有效样本", 117, 500, 24, Steel);
        if (ReadyPhase)
        {
            int target = _sampling.TargetSamples;
            p.Stepper(282, 593, target.ToString(), Heat("less"), Heat("more"), target > 8, target < 32, 117);
            if (target > 8) Zone("less", new(94, 526, 138, 138));
            if (target < 32) Zone("more", new(335, 526, 138, 138));
            p.Type("小节第一拍，压线时轻触", 113, 698, 24, Steel, 314);
        }
        else
        {
            p.Type($"{Accepted} / {_sampling.TargetSamples}", 119, 579, 45, White, 330, Display);
            for (int j = 0; j < _sampling.TargetSamples; j++)
            {
                float w = 323f / _sampling.TargetSamples;
                p.Fill(new(117 + j * w, 638, Math.Max(4, w - 4), 17), j < Accepted ? Cyan : Grey);
            }
            if (!Done && _last is { } last && last.AttributedNote < _sampling.WarmupBaseNote + CalibrationSampling.WarmupNotes)
                p.Type("热身", 117, 706, 24, Steel);
        }
        p.Cut(new(540, 141, 710, 834), 0, Navy, Navy.Lightened(.012f));
        p.Vertical(new(540, LineY, 710, 77), Cyan.A(.04f + _pulse * .16f), Cyan.A(.14f));
        p.Beam(V(540, LineY), V(1250, LineY), Cyan.A(.67f + .31f * _pulse), 2.7f);
        if (!Done)
        {
            int beat = (int)Math.Clamp(_now % Period * 2, 0, 3);
            for (int i = 0; i < 4; i++) p.Cut(new(757 + i * 72, 943, 62, 7), 4, i == beat ? Cyan : Grey);
            Zone("hit", new(519, 140, 750, 897));
        }
        Readings(p);
        if (Done)
        {
            Button("restart", new(1292, 857, 255, 140), "重测");
            Button("apply", new(1551, 857, 285, 140), "应用", true);
        }
        else Button(ReadyPhase ? "start" : "restart", new(1293, 857, 546, 140), ReadyPhase ? "开始采样" : "放弃采样", ReadyPhase);
    }
    private void Readings(Paint p)
    {
        float mid = 1566;
        p.Cut(new(1292, 132, 555, 651), 0, Shadow.A(.86f), Navy.A(.94f), 3);
        p.Type("当前偏移", 1340, 200, 23, Steel);
        p.Type(Signed(Config.TimingOffsetMs), 1339, 259, 40, White);
        p.Type(Done ? "建议偏移" : "本次偏差", 1340, 354, 23, Steel);
        string readout = Done ? Signed(_sampling.Stats.SuggestedOffset(Config.TimingOffsetMs)) :
            _last is { Outcome: HitOutcome.Accepted or HitOutcome.Warmup or HitOutcome.Duplicate } hit ? Signed(hit.DeviationMs) : "— ms";
        p.Type(readout, 1335, 427, 58, !Done && _last?.Outcome == HitOutcome.Warmup ? Steel : Cyan, 436);
        p.Line(mid - 224, 583, mid + 224, 583, Steel, 1.6f);
        p.Line(mid, 515, mid, 646, White, 2);
        for (int j = 0; j < _sampling.Count; j++)
        {
            float x = mid + 224 * (float)_sampling.Stats.Samples[j] / 150;
            float y = 583 + (j % 2 == 0 ? 1 : -1) * (7 + 10 * (j / 2 % 6));
            p.Fill(new(x - 4, y - 3, 9, 7), Cyan);
            if (j == _sampling.Count - 1 && _sampleLight > 0) p.Dot(V(x, y), 8 + 13 * (1 - _sampleLight), Cyan.A(.36f * _sampleLight));
        }
        p.Type("−150", mid - 225, 680, 18, Steel, 93, Regular);
        p.Type("0", mid, 680, 18, Steel, 43, Regular, .5f);
        p.Type("+150 ms", mid + 225, 680, 18, Steel, 135, Regular, 1);
        if (_sampling.Stats.MedianMs is { } median)
        {
            p.Type("中位数  " + Signed(median), 1341, 735, 22, White, 224);
            if (_sampling.Stats.SpreadMs is { } spread) p.Type($"标准差  {spread:F1} ms", 1796, 735, 22, Steel, 228, align: 1);
        }
    }
}
