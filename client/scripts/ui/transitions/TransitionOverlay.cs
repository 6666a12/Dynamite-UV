using Godot;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

// Old director remains the sole owner of the opaque-frame and game-ready gates.
public partial class TransitionOverlay : Control
{
    public const float DischargeSeconds = .42f;
    private float _coverage, _clock, _reveal;
    private bool _ready, _failed, _quick;
    private TransitionKind _kind;
    private TrackRelayPresentation? _track;
    private Texture2D? _seed, _rail;
    private UiMotionProfile _motion = null!;
    private Finish _theme = Finish.All[0];
    private bool Relay => _kind is TransitionKind.Gameplay or TransitionKind.Restart;
    public float Coverage { get => _coverage; set { _coverage = Math.Clamp(value, 0, 1); QueueRedraw(); } }
    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        MouseFilter = MouseFilterEnum.Stop;
        ProcessMode = ProcessModeEnum.Always;
    }
    public void Configure(TransitionKind kind, string? label, string? detail, UiMotionProfile profile, TrackRelayPresentation? relay = null)
    {
        var prefs = MenuRuntime.Current.Pref;
        _theme = prefs.Look; _track = relay; _kind = kind;
        _seed = Relay ? GD.Load<Texture2D>(_theme.File("-seed.png")) : null;
        _rail = Relay ? GD.Load<Texture2D>(_theme.File("-rail.png")) : null;
        _clock = _reveal = 0; _ready = _failed = false;
        _quick = kind == TransitionKind.Restart || Relay && prefs.ShortIntro;
        _motion = profile;
        if (_quick) Shorten();
    }
    public void ClearPresentation() { _track = null; _clock = _reveal = 0; }
    public void MarkReady() { _ready = true; QueueRedraw(); }
    public void MarkFailed()
    {
        _failed = true;
        if (Relay) MenuRuntime.Current.LoadFailure = $"{_track?.Title}   /   {_track?.Difficulty}";
        QueueRedraw();
    }
    public void AdvanceWaitingScan(double delta) { _clock += (float)delta; QueueRedraw(); }
    public void AdvanceHandoff(double delta) { if (_reveal > 0) _reveal += (float)delta; QueueRedraw(); }
    public void BeginHandoffReveal(bool discharge) { _reveal = .00001f; }
    public bool IsDischargeRunning => _reveal is > 0 and < DischargeSeconds;
    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree() || !TransitionDirector.IsBusy || !Relay || _quick) return;
        if (e is InputEventScreenTouch { Pressed: true, Canceled: false }
            or InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
            or InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
        {
            GetViewport().SetInputAsHandled();
            Shorten();
        }
    }
    private void Shorten()
    {
        _quick = true; TransitionDirector.Instance?.TrimPresentation();
    }
    public override void _Draw()
    {
        if (_coverage <= .00001f) return;
        var p = new Paint(this);
        if (Relay) { DrawRelay(p); return; }
        if (!_motion.AllowDirectionalMotion)
        {
            p.Fill(new(0, 0, 1920, 1080), Navy.A(_coverage)); return;
        }
        DrawShutters(p, _coverage, _theme);
    }
    internal static void DrawShutters(Paint p, float amount, Finish t)
    {
        float x = amount * 962;
        for (int j = 0; j < 2; j++)
        {
            float sign = 1 - 2 * j, limit = j * 1920;
            float X(float v) => limit + sign * (x - v);
            void Edge(float a, float b, float skew, Color col, Color hi)
                => p.Quad(V(X(a), -1), V(X(b), -1), V(X(b + skew), 1081), V(X(a + skew), 1081), col, hi, hi, col);
            Edge(0, 1010, 0, Navy, t.Body);
            Edge(11, 224, 390, t.Ink, Navy);
            Edge(234, 267, 390, t.Paper.Darkened(.46f), t.Paper);
            Edge(276, 305, 390, Shadow, t.Ink);
            Edge(314, 625, 390, t.Body, Navy);
            Edge(639, 646, 390, t.Alloy.A(.52f), t.Accent);
            Edge(651, 799, 390, t.Body, Shadow);
            for (int n = 0; n < 12; n++) Edge(356 + 12 * n, 358 + 12 * n, 390, Steel.A(.14f), White.A(.03f));
            Edge(0, 21, 0, Navy, Shadow);
            p.Line(X(11), 0, X(11), 1080, Steel.A(.41f), 2);
            p.Beam(V(X(2), 0), V(X(2), 1080), t.Lamp.Lerp(Cyan, .4f), 3);
        }
    }
    private void DrawRelay(Paint p)
    {
        bool full = _motion.AllowDirectionalMotion && !_quick;
        float a = full ? Range(_coverage, 0, .64f) : _coverage;
        var ink = _theme.Ink.Darkened(.58f);
        p.Fill(new(0, 0, 1920, 1080), ink.A(a));
        if (!full && _quick)
        {
            p.Line(0, 540, 1920, 540, _theme.Alloy.A(.75f * a), 3);
            if (_seed != null) p.Image(_seed, new(859, 429, 202, 222), Colors.White.A(a));
            if (_failed) p.Type("载入失败，正在返回", 960, 772, 35, Warning, 840, align: .5f);
            return;
        }
        bool departing = _reveal > 0;
        float slide = full ? 1 - _coverage : 0;
        float edge = 694 + slide * (departing ? -459 : 282);
        p.Quad(V(311, 0), V(1920, 0), V(1920, 1080), V(-121, 1080),
            Night.A(a * .53f), _theme.Body.A(a * .87f), Shadow.A(a * .97f), Navy.A(a));
        p.Cut(new(edge, 0, 509, 1080), 414, _theme.Alloy.A(a), _theme.Paper.A(.66f * a));
        p.Cut(new(edge + 96, 0, 1194, 1080), 414, Navy.A(.89f * a), _theme.Body.A(.79f * a));
        if (_rail != null)
        {
            DrawSetTransform(V(1612 + slide * 246, 56 - slide * 193), -.39f);
            p.Image(_rail, new(-225, -410, 450, 820), Colors.White.A(a));
            DrawSetTransformMatrix(Transform2D.Identity);
        }
        float card = full ? Range(_coverage, departing ? .26f : .01f, departing ? .94f : .79f) : a;
        float scale = departing ? 1 : 1 - .54f * slide;
        float cx = 960 + (departing ? -476 : 621) * slide, cy = 540 + (departing ? -344 : 435) * slide;
        float x = cx - 718 * scale, y = cy - 129 * scale;
        var strip = new Rect2(x, y, 1436 * scale, 258 * scale);
        p.Type("TRACK    HANDOFF", x + 62, y - 58, 26, Cyan.A(card), 614, Display);
        p.Cut(strip, 68 * scale, Cyan.A(card), Cyan.Lerp(_theme.Lamp, .26f).A(card), 6);
        p.Cut(new(x + 1037 * scale, y, 399 * scale, 258 * scale), 91 * scale, _theme.Alloy.A(.26f * card), _theme.Paper.A(.42f * card));
        p.Type(_track?.Title ?? "", x + 116 * scale, cy, (int)(64 * scale), Navy.A(card), 895 * scale);
        p.Type(_track?.Difficulty ?? "", x + 1243 * scale, cy, (int)(31 * scale), Navy.A(card), 281 * scale, Display, .5f);
        float rail = y + 302 * scale;
        p.Line(x + 50, rail, x + 1089, rail, Steel.A(.44f * card), 2);
        if (_failed) p.Type("载入失败，正在返回", 960, 790, 35, Warning, 840, align: .5f);
        else if (full)
        {
            float u = _ready ? 1 : Mathf.PosMod(_clock, 1.2f) / 1.2f;
            if (_ready)
            {
                float f = Range(_clock, .03f, .27f);
                p.Beam(V(x + 50, rail), V(x + 50 + 1039 * f, rail), Cyan.A(.85f * card), 3);
                if (departing) p.Beam(V(x + 1088, rail), V(x + 1088 + slide * 895, rail), White.A(card), 4);
            }
            else p.Beam(V(x + 50 + u * 846, rail), V(x + 243 + u * 846, rail), Cyan.A(.56f * card), 3);
            if (!departing) { p.Type("跳过", 1738, 976, 30, White.A(card)); p.Arrow(V(1837, 976), 11, Cyan.A(card)); }
        }
    }
}
