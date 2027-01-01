using Godot;
using static DynamiteUniverse.Ui.Ink;

namespace DynamiteUniverse.Ui;

public partial class ResultScreen : TouchPage
{
    internal static readonly string[] Grades = ["PERFECT", "GREAT", "GOOD", "MISS"];
    internal static readonly Color[] Hues = [Cyan, Gold, new("75ebbb"), new("c6bdff")];
    private ResultScreenData _data = null!;
    private ResultRevealTimeline _reveal = null!;
    private ResultGradeArt _grade = null!;
    private readonly Drawer _drawer = new();
    private readonly ResultShutter _shutter = new() { ZIndex = 5, MouseFilter = Control.MouseFilterEnum.Ignore, Size = V(1920, 1080) };
    private Texture2D _cover = null!, _rail = null!;
    private ResultUploadControl? _upload;
    private Action? _coverAction, _retry, _back;
    private float _steady;
    private ulong _unlock;
    private bool _leaving, _saving, _skipped, _presented;
    private bool Rich => _reveal.Mode == UiMotionMode.Full;
    protected override bool Standalone => true;
    protected override bool FitSafeArea => true;
    protected override Vector2 ToastPosition => V(960, 862);
    protected override bool Enabled => base.Enabled && _presented && !_leaving;
    protected override bool Intercept => _upload?.HasLoginDialog == true;
    protected override bool Native(Vector2 point) => _upload is { Visible: true } && _upload.GetRect().HasPoint(point);
    internal bool RevealComplete => _presented && _reveal.IsComplete && _grade.Ready;
    private bool Actions => RevealComplete && !_leaving && !_saving && !ResultInputGuard.Blocks(Time.GetTicksMsec(), _unlock);
    protected override void Setup()
    {
        AddChild(_shutter); SetProcess(false);
    }
    internal void Present(ResultScreenData data, UiMotionMode mode, Action covered, Action back, Action retry)
    {
        _data = data; _coverAction = covered; _back = back; _retry = retry;
        _reveal = new ResultRevealTimeline(mode);
        _grade = new ResultGradeArt(data.Score.Grade, Rich, Video.VideoCaptureInvocation.Active);
        _cover = data.Cover ?? GD.Load<Texture2D>("res://assets/results/cover_placeholder.svg");
        _rail = GD.Load<Texture2D>(Style.File("-rail.png"));
        if (data.Upload is { } upload)
        {
            _upload = new ResultUploadControl(data.Upload, () => Actions) { Position = V(1090, 912), Size = V(190, 144), Visible = false };
            AddChild(_upload);
        }
        _presented = true;
        _unlock = ResultInputGuard.Until(Time.GetTicksMsec());
        Visible = true; SetProcess(true);
        Frame(); QueueRedraw();
    }
    private void Frame()
    {
        if (_reveal.BackgroundVisible && _coverAction != null)
        {
            _coverAction(); _coverAction = null;
        }
        _shutter.Coverage = (float)_reveal.Coverage;
        _shutter.Visible = _shutter.Coverage > 0;
        if (_upload != null) _upload.Visible = RevealComplete;
    }
    protected override void Step(float dt)
    {
        if (!_presented) return;
        if (!RevealComplete)
        {
            _grade.Poll(); _reveal.Advance(dt, _grade.Ready);
            if (RevealComplete) _unlock = ResultInputGuard.Until(Time.GetTicksMsec());
            Frame();
        }
        else _steady += dt;
        _drawer.Step(dt, Motion, Pressed == "analysis");
    }
    private void Skip()
    {
        if (!_presented || RevealComplete || ResultInputGuard.Blocks(Time.GetTicksMsec(), _unlock)) return;
        _skipped = true; _reveal.Skip(_grade.Ready);
        _unlock = ResultInputGuard.Until(Time.GetTicksMsec()); Frame();
        CancelInput(); QueueRedraw();
    }
    public override void _Input(InputEvent ev)
    {
        if (Enabled && IsVisibleInTree() && !Actions && !Intercept)
        {
            if (ev is InputEventScreenTouch { Pressed: true, Canceled: false } or InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } or
                InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape or Key.Enter or Key.Space }) Skip();
            GetViewport().SetInputAsHandled(); return;
        }
        base._Input(ev);
    }
    protected override void Back()
    {
        if (Intercept) return;
        if (!RevealComplete) { Skip(); return; }
        if (!Actions) return;
        if (_drawer.Open) { _drawer.Set(false, Off); return; }
        Command("back");
    }
    protected override void Command(string key)
    {
        if (!Actions) return;
        if (key == "analysis") _drawer.Set(!_drawer.Open, Off);
        if (key == "save") Session.Watch(SaveCard());
        if (key is "back" or "again")
        {
            _leaving = true;
            if (key == "back") _back?.Invoke(); else _retry?.Invoke();
            if (!TransitionDirector.IsBusy) { _leaving = false; Say("页面未能打开，请重试", true); }
        }
    }
    private async Task SaveCard()
    {
        _saving = true;
        try
        {
            byte[] png = await ScoreCard.RenderPng(this, _data, _grade.Still, _cover, Style);
            if (!IsInsideTree()) return;
            var location = await ScoreImageStorage.Save(png);
            if (!IsInsideTree()) return;
            if (location == null) { Say("已取消保存"); return; }
            GD.Print("RESULT CARD ", location);
            Say("成绩图已保存至" + location);
        }
        catch (OperationCanceledException) { }
        catch (UnauthorizedAccessException) { if (IsInsideTree()) Say("没有写入权限，请允许保存图片", true); }
        catch (Exception e)
        {
            GD.PushWarning(e.Message);
            if (IsInsideTree()) Say("保存失败，请检查图片权限和可用空间", true);
        }
        finally { _saving = false; }
    }
    private float Fade(double begin, double end) => (float)_reveal.Opacity(begin, end);
    internal static string ProgressText(ResultScreenData d) => "歌曲进度    " + ResultScreenData.Clock(d.Reached) +
        " / " + (d.Duration > 0 ? ResultScreenData.Clock(d.Duration) : "—");
    protected override void PaintPage()
    {
        if (!_presented || !_reveal.BackgroundVisible) return;
        var p = Pen;
        Background(p); DrawGrade(p); Statistics(p);
        if (_drawer.Value > 0) DrawAnalysis(p);
        float opacity = Fade(2.42, 2.65);
        if (opacity > 0) ActionsBar(p, opacity);
    }
    private void Background(Paint p)
    {
        p.Cut(new(0, 0, 1920, 1080), 0, Style.Ink.Lerp(Navy, .49f), Navy);
        p.Quad(V(1882, 0), V(1920, 0), V(1920, 900), V(1540, 900),
            Style.Body.A(.51f), Style.Body.A(.61f), Style.Body.A(.58f), Style.Body.A(.34f));
        p.Quad(V(0, 0), V(895, 0), V(548, 890), V(0, 890),
            Style.Paper, Style.Paper.Darkened(.22f), Style.Paper.Darkened(.08f), Style.Paper.Darkened(.36f));
        p.Poly(Style.Paper.A(.15f), V(0, 202), V(842, 137), V(588, 789), V(0, 706));
        DrawSetTransform(V(388, 470), .88f);
        p.Image(_rail, new(-346, -386, 692, 772), White.A(.215f));
        DrawSetTransform(V(566, 350), -.21f);
        p.Image(_rail, new(-210, -298, 420, 596));
        DrawSetTransformMatrix(Transform2D.Identity);
        p.Cut(new(-51, 0, 745, 126), 51, Style.Paper.Lightened(.12f), Style.Paper, 3);
        p.Type("结算", 83, 61, 48, Navy);
        p.Type("TRACK RESULT", 233, 69, 20, Shadow, 297, Display);
        p.Line(894, 0, 548, 889, Steel.A(.34f), 1.8f);
    }
    private void DrawGrade(Paint p)
    {
        if (!_reveal.GradeVisible) return;
        var d = _data;
        int frame = RevealComplete ? _grade.AmbientFrameIndex(_steady) : _reveal.GradeFrame;
        var tex = Rich ? _grade.At(frame) : _grade.Still;
        float opacity = Fade(1.4, 1.49);
        if (Rich) opacity = 1;
        p.Image(tex, new(142, 157, 562, 562), Colors.White.A(opacity));
        if (d.Failure)
        {
            float a = Fade(1.96, 2.17);
            p.Fill(new(143, 726, 559, 116), Navy.A(a * .94f));
            p.Type(ProgressText(d), 179, 764, 27, White.A(a), 487);
            p.Line(178, 807, 663, 807, Grey.A(a), 3);
            if (d.Duration > 0) p.Beam(V(178, 807), V(178 + 485 * (float)Math.Clamp(d.Reached / d.Duration, 0, 1), 807), Warning.A(a), 3);
        }
        if (!Rich || d.Auto || _skipped || !RevealComplete) return;
        if (d.Badge == ResultOutcomeKind.AllPerfect && _steady < .85f)
        {
            float k = _steady / .85f;
            float u = Range(k, 0, .18f) * (1 - Range(k, .44f, .98f));
            var at = V(288 + 254 * k, 505 - 217 * k);
            p.Beam(at - V(82, 0) * u, at + V(82, 0) * u, White.A(.91f * u), 3.8f);
            p.Beam(at - V(19, 48) * u, at + V(19, 48) * u, Gold.A(.75f * u), 4.1f);
            for (int j = 6; j > 0; j--) p.Dot(at, (j * 9 + 3) * u, White.A(.045f * u));
        }
        if (d.Badge == ResultOutcomeKind.FullCombo && _steady < 1.42f)
        {
            float u = Range(_steady, 0, 1.42f);
            p.Arc(V(416, 436), 245, -1.6f + Math.Max(0, 2 * u - 1) * Mathf.Tau, -1.6f + u * Mathf.Tau, Cyan.A(.91f), 3);
        }
    }
    private void Statistics(Paint p)
    {
        var d = _data;
        float title = Fade(1.53, 1.83);
        p.Fill(new(844, 61, 147, 147), Style.Paper.A(title));
        p.Image(_cover, new(849, 66, 137, 137), Colors.White.A(title), true);
        p.Type(d.Track.SongTitle, 1017, 118, 51, White.A(title), 808);
        p.Type(d.Track.Artist, 1019, 183, 25, Steel.A(title), 247);
        p.Type(d.Track.DifficultyText, 1290, 183, 24, White.A(title), 210);
        p.Type(d.Mode, 1521, 183, 24, Steel.A(title), 309);
        p.Line(847, 245, 1831, 245, Steel.A(.38f * title), 1.5f);
        float kind = Fade(1.71, 1.99);
        p.Type(d.OutcomeText, 846, 317, 35, d.Accent.A(kind), 734);
        float score = Fade(1.8, 2.11);
        float count = Rich ? Out(((float)_reveal.Elapsed - 1.94f) / .55f) : 1;
        var value = (count >= 1 ? d.Score.Score : Mathf.RoundToInt(d.Score.Score * count)).ToString("N0");
        p.Type(value, 832, 460, 108, White.A(score), 987, Display, 0, .178f);
        float lower = Fade(1.98, 2.28);
        p.Type("CLEAR", 849, 627, 18, Steel.A(lower), 121, Display);
        p.Type($"{d.Score.Acc:F2}%", 952, 616, 40, White.A(lower), 270);
        var bestCombo = d.Score.MaxCombo.ToString("N0");
        float digits = Math.Min(180, Bold.GetStringSize(bestCombo, fontSize: 42).X);
        p.Type("MAX COMBO", 1796 - digits, 627, 18, Steel.A(lower), 151, Display, 1);
        p.Type(bestCombo, 1818, 616, 42, White.A(lower), 180, align: 1);
        if (!d.Auto)
        {
            float a = Fade(2.14, 2.35);
            if (d.NewRecord && !d.Failure && d.Score.Score > 0)
            {
                float punch = Rich ? Math.Max(0, 1 - Math.Abs((float)_reveal.Elapsed - 2.395f) / .095f) : 0;
                float bloom = 1 + punch * .14f;
                Vector2 c = V(1578, 316);
                var size = V(252, 54) * bloom;
                p.Cut(new(c - size * .5f, size), 12, Gold.A(a));
                p.Cut(new(c - size * .5f + V(3, 3), size - V(6, 6)), 10, Night.A(a));
                p.Type("NEW RECORD", c.X, c.Y, Mathf.RoundToInt(21 * bloom), Gold.A(a), 221, Display, .5f, .15f);
                p.Type(d.PreviousBest is { } prev ? $"+{d.Score.Score - prev:N0}" : "首次纪录", 1827, 316, 25, Gold.A(a), 121, align: 1);
            }
            else if (d.PreviousBest is { } best) p.Type($"上次最佳    {best:N0}", 1821, 316, 28, Gold.A(a), 360, align: 1);
        }
        for (int i = 0; i < 4; i++)
        {
            float x = 839 + i * 245;
            double t = 2.11 + .06 * i; float a = Fade(t, t + .25);
            float k = Rich ? Out(((float)_reveal.Elapsed - (float)t - .09f) / .25f) : 1;
            int n = k >= 1 ? d.Count(i) : Mathf.RoundToInt(d.Count(i) * k);
            p.Cut(new(x, 704, 266, 126), 25, Shadow.A(.85f * a), Shadow.A(.32f * a));
            p.Type(Grades[i], x + 46, 743, 20, Hues[i].A(a));
            p.Type(n.ToString("N0"), x + 44, 788, 40, White.A(a), 187);
        }
    }
    private void DrawAnalysis(Paint p)
    {
        float x = 795 * (_drawer.Panel - 1), a = _drawer.Opacity;
        var d = _data;
        p.Cut(new(x, 0, 795, 890), 0, Navy.A(a), Shadow.A(a));
        p.Beam(V(x, 2), V(x + 795, 2), Cyan.A(a), 3);
        a = _drawer.Content;
        p.Type("详细分析", x + 76, 87, 43, White.A(a));
        p.Type("BREAKDOWN", x + 302, 99, 19, Cyan.A(a), 283, Display);
        p.Type("已判定", x + 76, 183, 26, White.A(a));
        p.Type($"{d.Judged:N0} / {d.TotalUnits:N0}", x + 648, 185, 26, White.A(a), 376, align: 1);
        for (int i = 0; i < 4; i++)
        {
            float y = 250 + i * 88;
            int n = d.Count(i); float ratio = d.Judged > 0 ? (float)n / d.Judged : 0;
            p.Type(Grades[i], x + 76, y, 24, Hues[i].A(a));
            p.Type(n.ToString("N0"), x + 507, y, 26, White.A(a), 180, align: 1);
            p.Type(d.Judged > 0 ? $"{ratio * 100:F2}%" : "—", x + 648, y, 25, White.A(a), 132, align: 1);
            p.Line(x + 76, y + 34, x + 648, y + 34, Grey.A(a), 10);
            p.Line(x + 76, y + 34, x + 76 + ratio * 572, y + 34, Hues[i].A(a), 10);
        }
        void Stat(string label, string data, float y, Color tint)
        {
            p.Type(label, x + 76, y, 27, White.A(a));
            p.Type(data, x + 648, y, 28, tint.A(a), 371, align: 1);
        }
        Stat("最大连击", d.Score.MaxCombo.ToString("N0"), 633, White);
        Stat("上次最佳", d.PreviousBest?.ToString("N0") ?? "—", 704, White);
        var gap = d.Score.Score - d.PreviousBest;
        Stat("分数变化", d.Auto ? "不计成绩" : gap?.ToString("+#,0;-#,0;0") ?? "—", 775, gap > 0 ? Gold : White);
        p.Type("谱师    " + d.Track.Charter, x + 76, 842, 22, Steel.A(a), 576);
    }
    private void ActionsBar(Paint p, float a)
    {
        p.Fill(new(0, 889, 1920, 191), Navy.A(a));
        p.Line(905, 889, 1837, 889, Steel.A(.45f * a), 1.6f);
        var home = new Rect2(82, 925, 366, 121);
        p.Cut(home, 25, Shadow.Lerp(Cyan, .26f * Heat("back")).A(a), Style.Alloy.Lerp(Shadow, .67f).A(a), 3);
        p.Arrow(V(183, 984), 14, White.A(a), -1);
        p.Type("返回选曲", 218, 984, 31, White.A(a));
        var at = V(820, 984); var tint = White.Lerp(Cyan, Heat("save")).A(a);
        p.Line(807, 974, 807, 998, tint, 3); p.Line(807, 998, 839, 998, tint, 3); p.Line(839, 998, 839, 974, tint, 3);
        p.Line(823, 963, 823, 986, tint, 3); p.Line(813, 977, 823, 987, tint, 3); p.Line(823, 987, 833, 977, tint, 3);
        p.Type(_saving ? "正在保存" : "保存成绩图", at.X + 38, 984, 29, tint);
        var retry = new Rect2(1348, 915, 484, 136);
        p.Cut(retry, 28, Cyan.Lerp(White, .32f * Heat("again")).A(a), new Color("55cfe9").A(a), 4);
        p.Cut(new(1700, 915, 132, 136), 28, White.A(.14f * a));
        p.Arc(V(1502, 984), 15, -2.32f, 2.92f, Navy.A(a), 3.2f);
        p.Line(1487, 970, 1487, 983, Navy.A(a), 3); p.Line(1487, 983, 1500, 983, Navy.A(a), 3);
        p.Type("再来一次", 1540, 983, 36, Navy.A(a));
        if (a >= .95f) DrawerHandle(_drawer, "analysis", "分析", 0, 668, 437, 125,
            _drawer.Open ? Style.Alloy : Style.Paper);
        if (Actions)
        {
            Zone("back", home, 25); Zone("save", new(724, 910, 359, 150)); Zone("again", retry, 28);
        }
    }
}
