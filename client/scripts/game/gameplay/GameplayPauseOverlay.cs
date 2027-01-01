using Godot;
using DynamiteUniverse.Ui;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Game;

// The host controls playback, active pointers and judge state.
internal sealed class GameplayPauseOverlay
{
    private readonly PauseControls _page;
    private readonly Func<bool> _finished;
    private readonly Action _suspend;
    internal bool IsPaused { get; private set; }
    internal GameplayPauseOverlay(Node host, Func<bool> allowPause, Func<bool> finished,
        Action onSuspend, Action onResume, Action onRestart, Action onExitToSelect)
    {
        _finished = finished;
        _suspend = onSuspend;
        _page = new PauseControls
        {
            Visible = false,
            ZIndex = 60,
            Name = "Pause",
            OnBack = () => { if (allowPause()) Toggle(); },
            OnResume = () => { IsPaused = false; onResume(); },
            Restart = onRestart,
            ExitToSelect = onExitToSelect,
            IsFrozen = () => IsPaused && !_finished()
        };
        host.AddChild(_page);
        _page.SetProcess(false);
    }
    internal void Toggle()
    {
        if (_finished() || TransitionDirector.IsBusy) return;
        if (IsPaused) { _page.ReturnOrContinue(); return; }
        IsPaused = true;
        _suspend();
        _page.ShowPanel();
    }
    internal void ResetPausedForNavigation() { IsPaused = false; _page.ClosePanel(); }
    internal void ForceCloseForResult() => _page.ClosePanel();
}

internal sealed partial class PauseControls : TouchPage
{
    internal Action OnBack = null!, OnResume = null!, Restart = null!, ExitToSelect = null!;
    internal Func<bool> IsFrozen = null!;
    private readonly ShaderMaterial _veil = new();
    private readonly ColorRect _frost = new() { Size = V(1920, 1080), MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = -1 };
    private float _entry, _coverage, _time;
    private bool _resuming;
    private readonly HashSet<int> _held = new();
    // Restore the stage while the countdown is still holding the media clock.
    internal override bool WantsMenuSampling => IsVisibleInTree() && (!_resuming || _coverage > 0);
    protected override bool Standalone => true;
    protected override void Setup()
    {
        _veil.Shader = GD.Load<Shader>("res://shaders/ui/frost.gdshader");
        _frost.Material = _veil; AddChild(_frost);
    }
    public void ShowPanel()
    {
        _resuming = false; _entry = Off ? 1 : 0; _time = 0;
        Visible = true; SetProcess(true);
        _veil.SetShaderParameter("softness", Full && Pref.Quality < 2 ? 2.67f : 0f);
        Cover(_entry); QueueRedraw();
    }
    private void Cover(float amount)
    {
        _coverage = amount;
        _frost.Visible = amount > .001f;
        _veil.SetShaderParameter("amount", amount);
    }
    public void ClosePanel()
    {
        CancelInput(); ClearZones();
        Visible = false; SetProcess(false); _resuming = false;
    }
    public void ReturnOrContinue()
    {
        if (!IsFrozen() || _entry < 1) return;
        if (_resuming) { ShowPanel(); return; }
        _resuming = true; _time = 0; ClearZones();
    }
    protected override void Back() => ReturnOrContinue();
    protected override void FocusLost()
    {
        _held.Clear();
        if (Visible && _resuming) ShowPanel();
    }
    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest && !Visible)
        {
            if (IsInsideTree() && !TransitionDirector.IsBusy) OnBack?.Invoke();
            return;
        }
        base._Notification(what);
    }
    public override void _Input(InputEvent ev)
    {
        // Suppress every contact that began during the countdown until its own release.
        if (ev is InputEventScreenTouch touch)
        {
            if (touch.Pressed && !touch.Canceled)
            {
                if (Visible) _held.Add(touch.Index); else _held.Remove(touch.Index);
            }
            else if (_held.Remove(touch.Index) && !Visible) { GetViewport().SetInputAsHandled(); return; }
        }
        if (!Visible && ev is InputEventScreenDrag drag && _held.Contains(drag.Index))
        { GetViewport().SetInputAsHandled(); return; }
        base._Input(ev);
    }
    protected override void Command(string key)
    {
        if (_resuming || _entry < 1 || !IsFrozen()) return;
        if (key == "resume") ReturnOrContinue();
        if (key == "restart") Restart();
        if (key == "library") ExitToSelect();
    }
    protected override void Step(float dt)
    {
        if (!Visible) return;
        if (!_resuming)
        {
            _entry = Off ? 1 : Math.Min(1, _entry + dt / (Full ? .29f : .16f));
            Cover(Out(_entry)); return;
        }
        float reveal = Off ? 0 : Full ? .26f : .16f;
        _time += dt;
        Cover(_time >= reveal ? 0 : 1 - Smooth(_time / reveal));
        if (_time >= reveal + 3 && IsFrozen())
        {
            ClosePanel(); OnResume();
        }
    }
    protected override void PaintPage()
    {
        if (!Visible) return;
        var p = Pen;
        if (_resuming && _coverage <= 0)
        {
            float t = Math.Clamp(_time - (Off ? 0 : Full ? .26f : .16f), 0, 2.99999f);
            int index = (int)t;
            float k = t - index, enter = Range(k, 0, .2f), leave = Range(k, .8f, 1);
            float alpha = Off ? 1 : enter * (1 - leave);
            float y = 497 + (Full ? (enter - 1) * 93 + leave * 97 : 0);
            string digit = (3 - index).ToString();
            p.Type(digit, 960, y + 9, 234, Navy.A(.79f * alpha), 319, Display, .5f, .19f);
            p.Type(digit, 960, y, 234, White.A(alpha), 319, Display, .5f, .19f);
            return;
        }
        float a = _coverage;
        float shift = Full ? 620 * (1 - a) : 0;
        void Edge(int d)
        {
            Vector2 Pt(float x, float y) => V(d == 1 ? x - shift : 1920 - x + shift, d == 1 ? y : 1080 - y);
            p.Quad(Pt(-1, -1), Pt(611, -1), Pt(279, 1081), Pt(-1, 1081),
                Style.Body.A(a), Navy.A(a), Shadow.A(a), Navy.A(a));
            p.Quad(Pt(-1, -1), Pt(562, -1), Pt(38, 1081), Pt(-1, 1081),
                Style.Paper.A(a), Style.Alloy.A(a), Style.Alloy.A(a), Style.Paper.A(a));
            p.Beam(Pt(611, 0), Pt(279, 1080), Style.Lamp.A(.31f * a), 2);
        }
        if (a > .001f) { Edge(1); Edge(-1); }
        p.Type("P A U S E", 960, 274, 22, Cyan.A(a), 245, Display, .5f);
        p.Type("已暂停", 960, 344, 61, White.A(a), 415, align: .5f);
        PauseButton("resume", new(664, 439, 592, 166), "继续", true, a);
        PauseButton("library", new(600, 687, 278, 123), "返回选曲", false, a);
        PauseButton("restart", new(1059, 687, 256, 123), "重开", false, a);
    }
    private void PauseButton(string key, Rect2 r, string text, bool main, float a)
    {
        var p = Pen;
        float h = Heat(key);
        if (Full) r.Position += V(0, (1 - a) * 47);
        var c = main ? Cyan : Shadow;
        p.Cut(r, 25, c.Lerp(White, h * .33f).A(a), c.Lerp(Style.Alloy, .25f + h * .32f).A(a), 4);
        var at = r.GetCenter(); var tint = (main ? Navy : White).A(a);
        if (main)
        {
            p.Cut(new(r.End.X - 161, r.Position.Y, 161, r.Size.Y), 25, Navy.A(.11f * a));
            p.Poly(tint, at + V(-60, -21), at + V(-60, 21), at + V(-28, 0));
        }
        else if (key == "library") p.Arrow(at - V(85, 0), 13, tint, -1);
        else
        {
            p.Arc(at - V(51, 0), 14, -2.4f, 2.78f, tint, 3);
            p.Line(at.X - 65, at.Y - 15, at.X - 65, at.Y - 1, tint, 3);
            p.Line(at.X - 65, at.Y - 1, at.X - 52, at.Y - 1, tint, 3);
        }
        p.Type(text, at.X + 21, at.Y, main ? 43 : 31, tint, r.Size.X - 80, align: .5f);
        p.Focus(r, 25, Finger, h * a, Cyan);
        if (!_resuming && _entry >= 1) Zone(key, r, 25);
    }
}
