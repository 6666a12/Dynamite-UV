using Godot;
using DynamiteUniverse.Game;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

public abstract partial class TouchPage : Node2D
{
    protected enum Axis { None, Horizontal, Vertical, Slider, Pad, ListSlider }
    private readonly record struct Area(string Id, Rect2 Rect, float Slant, Axis Axis, string Scroll)
    {
        public bool Contains(Vector2 v)
        {
            if (!Rect.HasPoint(v)) return false;
            float k = (v.Y - Rect.Position.Y) / Rect.Size.Y;
            return v.X >= Rect.Position.X + Slant * (1 - k) && v.X < Rect.End.X - Slant * k;
        }
    }
    private readonly List<Area> _zones = new();
    private readonly HashSet<int> _nativeTouches = new();
    private bool _nativeMouse;
    private const int Idle = int.MinValue;
    private int _pointer = Idle;
    private Area _area;
    private Vector2 _origin;
    private bool _drag, _cancel;
    private float _pressure, _peak, _touchSize;
    private string _glow = "";
    protected Vector2 Finger { get; private set; }
    protected bool Tracking => _pointer != Idle;
    protected bool Dragging => _drag;
    protected string Pressed => Tracking && !_cancel && !_drag ? _area.Id : "";
    protected float Age { get; private set; }
    protected float Enter { get; private set; }
    protected float ToastTime { get; private set; }
    protected string ToastText { get; private set; } = "";
    protected bool ToastError { get; private set; }
    protected virtual Vector2 ToastPosition => V(960, 187);
    protected virtual float ToastMax => 1570;
    private bool _ready;
    private float _enterTime;
    internal MenuRuntime Session => MenuRuntime.Current;
    internal MenuPreferences Pref => Session.Pref;
    internal GameSettings Config => GameSession.Settings;
    internal virtual Finish Style => Pref.Look;
    protected UiMotionMode Motion => Config.MotionMode;
    protected bool Full => Motion == UiMotionMode.Full;
    protected bool Off => Motion == UiMotionMode.Off;
    private bool _unfocused;
    protected bool Ambient => Full && !_unfocused && IsVisibleInTree();
    internal Paint Pen => new(this);
    internal virtual bool WantsMenuSampling => IsVisibleInTree();
    protected virtual bool Enabled => _ready && !TransitionDirector.IsBusy;
    protected virtual bool Intercept => false;
    protected virtual bool Native(Vector2 point) => false;
    protected virtual void Setup() { }
    protected virtual void Arrived() { }
    protected virtual void Step(float dt) { }
    protected abstract void PaintPage();
    protected abstract void Command(string key);
    protected virtual void Back() { }
    protected virtual void Pan(string container, Vector2 delta, Vector2 position, bool end, bool canceled) { }
    protected virtual void TouchStart(string key, Vector2 at) { }
    protected virtual void FocusLost() { }
    protected virtual void TouchEnd(string key, bool accepted) { }
    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        Session.Track(this);
        if (FitSafeArea) MenuFrame.Follow(this, CancelInput);
        Setup();
        if (Standalone) Start();
        else TransitionDirector.ReportSceneReady(t => { Enter = t; QueueRedraw(); }, Start);
    }
    protected virtual bool Standalone => false;
    protected virtual bool FitSafeArea => !Standalone;
    private void Start()
    {
        _ready = true;
        _enterTime = Enter >= 1 ? 1 : 0;
        if (Off) Enter = 1;
        Arrived(); QueueRedraw();
    }
    protected void Zone(string id, Rect2 rect, float slope = 0, Axis axis = Axis.None, string scroll = "")
        => _zones.Add(new(id, rect, slope, axis, scroll));
    protected void ClearZones() => _zones.Clear();
    protected void Say(string message, bool error = false, float seconds = 2.2f)
    {
        ToastTime = seconds; ToastError = error; ToastText = message;
        QueueRedraw();
    }
    protected float Heat(string key) => _glow == key ? Math.Max(_pressure, _peak) : 0;
    public override void _Process(double delta)
    {
        if (!_ready) return;
        var dt = (float)Math.Min(.1, delta);
        Age += dt; _enterTime += dt;
        Enter = Off ? 1 : Out(_enterTime / (Full ? .42f : .18f));
        ToastTime = Math.Max(0, ToastTime - dt);
        _pressure = Off ? (Pressed != "" ? 1 : 0) : Mathf.MoveToward(_pressure, Pressed != "" ? 1 : 0, dt / .09f);
        _peak = Math.Max(0, _peak - dt / (Full ? .27f : .1f));
        Step(dt);
        QueueRedraw();
    }
    public override void _Draw()
    {
        _zones.Clear(); PaintPage();
        if (ToastTime > 0)
        {
            float a = Off ? 1 : Range(ToastTime, 0, .15f);
            var p = Pen; float w = Math.Clamp(Bold.GetStringSize(ToastText, fontSize: 31).X + 118, 340, ToastMax);
            var at = ToastPosition;
            p.Cut(new(at.X - w * .5f, at.Y - 42, w, 87), 27, Navy.A(.97f * a), Shadow.A(.98f * a), 4);
            p.Cut(new(at.X - w * .5f, at.Y - 42, 36, 87), 27, (ToastError ? Warning : Cyan).A(a));
            p.Type(ToastText, at.X, at.Y, 31, White.A(a), w - 82, align: .5f);
        }
    }
    private Area? At(Vector2 pos)
    {
        if (pos.X < 0 || pos.Y < 0 || pos.X >= 1920 || pos.Y >= 1080) return null;
        Area? baseHit = null, nearby = null;
        float nearest = float.PositiveInfinity;
        for (int j = _zones.Count - 1; j >= 0; j--)
        {
            var area = _zones[j];
            bool direct = area.Contains(pos);
            if (area.Id is "list" or "shelf" or "block" or "blur" or "field-blur" or "diff-rail")
            {
                if (direct) { baseHit = area; break; }
                continue;
            }
            // The visible control always wins. Only use the free space between controls
            // for padding. A wider hit target must not steal a neighbouring value.
            float dx = Math.Max(0, (_touchSize - area.Rect.Size.X + area.Slant) * .5f);
            float dy = Math.Max(0, (_touchSize - area.Rect.Size.Y) * .5f);
            if ((dx <= 0 && dy <= 0) || area.Axis is Axis.Slider or Axis.Pad)
            {
                if (direct) return area;
                continue;
            }
            var padded = area with { Rect = area.Rect.GrowIndividual(dx, dy, dx, dy) };
            if (direct) return padded;
            if (!padded.Contains(pos)) continue;
            float dist = area.Rect.GetCenter().DistanceSquaredTo(pos);
            if (dist < nearest) { nearest = dist; nearby = padded; }
        }
        return nearby ?? baseHit;
    }
    public override void _Input(InputEvent ev)
    {
        if (!IsVisibleInTree() || !Enabled || Intercept) return;
        if (ev is InputEventScreenTouch nativeTouch)
        {
            if (nativeTouch.Pressed && !nativeTouch.Canceled)
            {
                if (!Tracking && Native(ToLocal(nativeTouch.Position))) { _nativeTouches.Add(nativeTouch.Index); return; }
            }
            else if (_nativeTouches.Remove(nativeTouch.Index)) return;
        }
        if (ev is InputEventScreenDrag nativeDrag && _nativeTouches.Contains(nativeDrag.Index)) return;
        if (ev is InputEventMouseButton nativeButton)
        {
            if (nativeButton.Pressed && !Tracking && Native(ToLocal(nativeButton.Position)))
            {
                _nativeMouse = nativeButton.ButtonIndex == MouseButton.Left; return;
            }
            if (!nativeButton.Pressed && _nativeMouse) { _nativeMouse = false; return; }
        }
        bool consumed = true;
        switch (ev)
        {
            case InputEventScreenTouch t: Handle(t.Index, t.Position, t.Pressed ? 1 : 0, t.Canceled); break;
            case InputEventScreenDrag t: Handle(t.Index, t.Position, 2, false); break;
            case InputEventMouseButton m when m.ButtonIndex == MouseButton.Left:
                Handle(-1, m.Position, m.Pressed ? 1 : 0, m.Canceled); break;
            case InputEventMouseMotion m when _pointer == -1: Handle(-1, m.Position, 2, false); break;
            case InputEventMouseButton m when m.Pressed && m.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp:
                if (At(ToLocal(m.Position)) is Area area && area.Scroll != "" && !Tracking)
                {
                    var y = m.ButtonIndex == MouseButton.WheelDown ? -108 : 108;
                    var target = area.Axis == Axis.ListSlider ? "list" : area.Scroll;
                    if (area.Axis is Axis.Slider or Axis.Pad) break;
                    Pan(target, area.Axis == Axis.Horizontal ? V(y, 0) : V(0, y), ToLocal(m.Position), false, false);
                    Pan(target, Vector2.Zero, ToLocal(m.Position), true, false);
                }
                break;
            case InputEventKey k when k.Pressed && !k.Echo && k.Keycode == Key.Escape: CancelInput(); Back(); break;
            default: consumed = false; break;
        }
        if (consumed) GetViewport().SetInputAsHandled();
    }
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut || what == NotificationApplicationPaused)
        {
            _unfocused = true;
            CancelInput();
            if (_ready) FocusLost();
        }
        if (what == NotificationApplicationFocusIn || what == NotificationWMWindowFocusIn || what == NotificationApplicationResumed)
            _unfocused = false;
        if (what == NotificationWMGoBackRequest && Enabled && !Intercept && IsVisibleInTree()) { CancelInput(); Back(); }
    }
    private void Handle(int index, Vector2 global, int state, bool canceled)
    {
        var pt = ToLocal(global);
        if (state == 1 && !canceled)
        {
            if (Tracking || _nativeTouches.Count > 0 || _nativeMouse) return;
            _touchSize = index >= 0 ? MenuFrame.TargetSize(this) : 0;
            if (At(pt) is not Area area) return;
            _pointer = index; _area = area; _origin = Finger = pt;
            _glow = area.Id; _pressure = Off ? 1 : .32f; _peak = 0; _cancel = false; _drag = false;
            TouchStart(area.Id, pt); return;
        }
        if (index != _pointer) return;
        if (canceled) { CancelInput(); return; }
        var delta = pt - Finger; Finger = pt;
        var total = pt - _origin;
        float threshold = Math.Max(14, _touchSize * .137f);
        if (!_drag && !_cancel && total.LengthSquared() > threshold * threshold)
        {
            if (_area.Axis is Axis.Horizontal or Axis.Vertical)
            {
                bool horizontal = Mathf.Abs(total.X) > Mathf.Abs(total.Y);
                if (horizontal == (_area.Axis == Axis.Horizontal)) { _drag = true; delta = total; } else _cancel = true;
            }
            else if (_area.Axis == Axis.ListSlider)
            {
                _drag = true; delta = total;
                if (MathF.Abs(total.Y) > MathF.Abs(total.X)) _area = _area with { Scroll = "list" };
            }
            else if (_area.Axis is Axis.Slider or Axis.Pad) { _drag = true; delta = total; }
            else if (!_area.Contains(pt) || total.Length() > 48) _cancel = true;
        }
        if (!_area.Contains(pt) && _area.Axis == Axis.None) _cancel = true;
        if (_drag && delta.LengthSquared() > 0) Pan(_area.Scroll, delta, pt, false, false);
        if (state == 2) return;
        var tapped = !_drag && !_cancel && _area.Contains(pt) && At(pt)?.Id == _area.Id;
        _pointer = Idle;
        if (_drag) Pan(_area.Scroll, Vector2.Zero, pt, true, false);
        _drag = false;
        TouchEnd(_area.Id, tapped);
        if (tapped && Enabled)
        {
            _peak = Off ? 0 : 1; Command(_area.Id);
        }
        QueueRedraw();
    }
    protected void CancelInput()
    {
        _nativeTouches.Clear(); _nativeMouse = false;
        if (!Tracking) return;
        _pointer = Idle;
        if (_drag) Pan(_area.Scroll, Vector2.Zero, Finger, true, true);
        TouchEnd(_area.Id, false);
        _drag = _cancel = false; _peak = _pressure = 0;
    }
    private protected void DrawerHandle(Drawer drawer, string key, string label, float start, float end,
        float center, float width, Color face)
    {
        float x = Mix(start, end, drawer.Position);
        int direction = drawer.Open == (start < end) ? -1 : 1;
        Pen.Fade(drawer.HandleOpacity).Handle(x, center, drawer.Open, label, direction, face, Heat(key), width);
        Zone(key, new(Math.Clamp(x - 8, 8, 1920 - width - 24), center - 159, width + 16, 318));
    }
    protected void Button(string key, Rect2 r, string title, bool primary = false, float slant = 26, int size = 32,
        bool accepted = true, float opacity = 1, bool interactive = true)
    {
        float k = Heat(key); var p = Pen.Fade(opacity);
        var a = primary && accepted ? Cyan : Night; var b = primary && accepted ? new Color("4ed0ee") : Shadow;
        p.Cut(r, slant, a.Lerp(White, k * .32f), b.Lerp(Cyan, k * .52f), 4);
        p.Type(title, r.GetCenter().X, r.GetCenter().Y, size, (primary && accepted ? Navy : White).A(accepted ? 1 : .47f), r.Size.X - slant - 20, align: .5f);
        if (accepted && interactive) Zone(key, r, slant);
    }
    protected void Banner(string title, string subtitle, float width = 605)
    {
        var p = Pen;
        p.Cut(new(0, 0, width, 126), 0, Style.Paper.A(.98f), Style.Paper.Lightened(.26f));
        p.Poly(Style.Paper.Lightened(.26f), V(width, 0), V(width + 47, 0), V(width, 126));
        p.Arrow(V(78, 63), 21, Navy, -1, 4);
        p.Type(title, 138, 61, 48, Navy, 306);
        var nameWidth = Math.Min(Bold.GetStringSize(title, fontSize: 48).X, 306);
        p.Type(subtitle, 168 + nameWidth, 73, 19, Shadow, width - 193 - nameWidth, Display);
        Zone("back", new(0, 0, Math.Max(240, 138 + nameWidth), 132));
        if (Heat("back") > 0) p.Beam(V(34, 120), V(243, 120), Cyan.A(Heat("back")), 5);
    }
}
