using Godot;
using DynamiteUniverse.Game;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

public partial class NoteColorsScreen : TouchPage
{
    private readonly Chassis _chassis = new();
    private SpecimenBoard _samples = null!;
    private static readonly Color[] Backdrops = [new("05070F"), new("18212D"), new("35424F")];
    private static readonly Rect2 SV = new(1200, 386, 552, 221), Hue = new(1200, 640, 552, 61);
    private PaletteState _s = null!;
    private Node? _dialog;
    private bool _observer;
    private float _lightTime;
    private int _second = -1;
    private int CompareTo => _second < 0 ? _s.Nearest : _second;
    private NotePaletteDraft Draft => _s.Draft;
    protected override bool Enabled => base.Enabled && _dialog == null;
    protected override Vector2 ToastPosition => V(947, 151);
    private static string Label(int i) => NotePaletteMetrics.ChannelLabel((NoteColorChannel)i);
    protected override void Setup()
    {
        _s = new PaletteState(Config, Session.RecentColors);
        _samples = new() { Settings = Config };
        AddChild(_chassis); AddChild(_samples);
        _chassis.Set(Style, 0, 1, 0, false, V(810, 420), 1);
        Sync();
    }
    private void Sync()
    {
        _samples.Configure(_s, _observer, CompareTo);
        QueueRedraw();
    }
    private void MainPage()
    {
        CancelInput(); _observer = false; _second = -1; _s.Compare(false); Sync();
    }
    protected override void Back()
    {
        if (_observer) { MainPage(); return; }
        if (Draft.IsDirty) Dialog("leave");
        else Leave();
    }
    private void Leave()
    {
        if (!TransitionDirector.Navigate(UiRoutes.Settings, TransitionKind.Back)) Say("无法返回设置", true);
    }
    private void CloseSheet()
    {
        if (_dialog is CanvasItem item) item.Hide();
        _dialog?.QueueFree(); _dialog = null;
        _s.Refresh(); Sync();
    }
    private void Dialog(string action)
    {
        _dialog = new PaletteSheet
        {
            ZIndex = 24,
            State = _s,
            Initial = action,
            Close = leave => { CloseSheet(); if (leave) Leave(); }
        };
        AddChild(_dialog);
    }
    private void Code()
    {
        _dialog = new CodeSheet
        {
            ZIndex = 24,
            Original = SharePayload.From(Draft.Current),
            ToDraft = true,
            Apply = data => { data.IntoDraft(Draft); return true; },
            Closed = applied => { CloseSheet(); if (applied) Say("已写入配色草稿"); }
        };
        AddChild(_dialog);
    }
    private void Compare(bool held)
    {
        if (_s.Comparing == held) return;
        _s.Compare(held); Sync();
    }
    protected override void Step(float dt)
    {
        if (_s.Comparing && Pressed != "compare") Compare(false);
        if (Ambient && !_observer && !Tracking && _dialog == null)
            _lightTime = (_lightTime + dt) % 6;
    }
    protected override void TouchStart(string key, Vector2 at)
    {
        if (key == "compare") Compare(true);
        if (key is "sv" or "hue") { _s.Begin(); Pick(key, at); }
    }
    private void Pick(string key, Vector2 pos)
    {
        var rect = key == "hue" ? Hue : SV;
        var uv = (pos - rect.Position) / rect.Size;
        _s.Pick(key == "hue", uv.X, uv.Y); Sync();
    }
    protected override void TouchEnd(string key, bool accepted)
    {
        if (key == "compare") Compare(false);
        if (key is "sv" or "hue") { _s.End(!accepted); Sync(); }
    }
    protected override void Pan(string id, Vector2 delta, Vector2 at, bool end, bool canceled)
    {
        if (id is not ("sv" or "hue")) return;
        if (!canceled) Pick(id, at);
        if (end) _s.End(canceled);
    }
    protected override void FocusLost() { Compare(false); _s.End(true); }
    public override void _Input(InputEvent e)
    {
        if (Enabled && !Tracking && e is InputEventKey key && key.Pressed && !key.Echo &&
            (key.CtrlPressed || key.MetaPressed) && key.Keycode is Key.Z or Key.Y or Key.S)
        {
            Command(key.Keycode == Key.S ? "apply" : key.Keycode == Key.Y || key.ShiftPressed ? "redo" : "undo");
            GetViewport().SetInputAsHandled(); return;
        }
        base._Input(e);
    }
    protected override void Command(string key)
    {
        var parts = key.Split('/');
        int i = parts.Length == 1 ? 0 : int.Parse(parts[1]);
        switch (parts[0])
        {
            case "back": Back(); return;
            case "observe": _observer = true; _second = -1; Sync(); return;
            case "channel": _s.Select(i); _second = -1; Sync(); return;
            case "sample": _s.Select(i); Sync(); _samples.Test(_s); return;
            case "second": _second = i == _s.Channel ? -1 : i; Sync(); return;
            case "nearest": _second = -1; Sync(); return;
            case "recent": if (i < _s.Recent.Count) _s.Set(_s.Recent[i]); Sync(); return;
            case "test": _samples.Test(_s); return;
            case "burst": Draft.SetBurst(!Draft.Current.BurstFollowsNote); break;
            case "undo": Draft.Undo(); break;
            case "redo": Draft.Redo(); break;
            case "factory": Draft.ResetColor(_s.Channel); break;
            case "reset": case "slots": case "hex": case "rgb": Dialog(key); return;
            case "apply":
                if (!Draft.IsDirty) return;
                bool saved = _s.Apply(); Say(saved ? "已应用配色" : "写入失败，已保留草稿", !saved);
                break;
            case "code": Code(); return;
            default: return;
        }
        _s.Refresh(); Sync();
    }
    protected override void PaintPage()
    {
        var p = Pen;
        p.Fill(new(0, 0, 1920, 1080), Navy.A(.81f));
        p.Quad(V(1515, 0), V(1920, 0), V(1920, 1080), V(1110, 1080), Style.Body, Style.Body, Shadow, Shadow.A(.83f));
        p.Poly(Style.Paper.A(.09f), V(0, 0), V(509, 0), V(135, 901), V(0, 901));
        if (_observer) Observe(p);
        else Desk(p);
    }
    private void Desk(Paint p)
    {
        Banner("音符配色", "NOTE COLOR", 577);
        var slot = new Rect2(696, 10, 391, 112);
        p.Cut(slot, 23, Shadow.Lerp(Cyan, Heat("slots") * .31f), Style.Body, 4);
        p.Type(_s.Slot.Name, 885, 64, 30, White, 263, align: .5f);
        p.Arrow(V(1034, 65), 13, Cyan);
        Zone("slots", slot, 23);
        p.Type("配色码", 1324, 68, 27, White.Lerp(Cyan, Heat("code")));
        p.Fill(new(1275, 54, 19, 24), Steel);
        p.Fill(new(1282, 47, 20, 25), Night);
        DrawRect(new(1282, 47, 20, 25), White, false, 2);
        Zone("code", new(1211, 5, 258, 123));
        bool warn = NotePaletteMetrics.Warnings(_s.Shown).Count > 0;
        p.Type("可读性观察", 1627, 68, 28, White.Lerp(Cyan, Heat("observe")), 216);
        p.Dot(V(1590, 65), 6, warn ? Gold : Cyan);
        p.Arc(V(1590, 73), 22, -2.71f, -.43f, Steel, 2.6f);
        p.Arc(V(1590, 57), 22, .43f, 2.71f, Steel, 2.6f);
        Zone("observe", new(1500, 5, 389, 123));
        float light = Full ? .5f - .5f * Mathf.Cos(_lightTime * Mathf.Tau / 6) : 0;
        p.Corner(Style, V(48, 150), 1, 246, 173, light);
        p.Corner(Style, V(1159, 759), -1, 197, 146, light);
        p.Fill(new(69, 168, 1071, 583), Backdrops[0]);
        p.Type(_s.Comparing ? "原方案    /    原方案" : "原方案    /    草稿", 124, 222, 25, White);
        p.Type(_s.Comparing ? "松开恢复草稿" : Draft.IsDirty ? "有未应用修改" : "已应用", 607, 224, 22, Draft.IsDirty ? Gold : Steel, 330, align: .5f);
        p.Type("SPECIMEN   01 – 06", 1088, 220, 17, Steel, 263, Regular, 1);
        for (int j = 0; j < 6; j++)
        {
            float x = 118 + (j % 3) * 335, y = 272 + 218 * (j / 3); bool on = _s.Channel == j;
            string key = "sample/" + j;
            var rect = new Rect2(x, y, 314, 200);
            p.Fill(rect, Shadow.A((on ? .36f : 0) + Heat(key) * .15f));
            p.Line(x, y + 200, x + 314, y + 200, on ? Cyan : Grey.A(.47f), on ? 4 : 1);
            p.Type(Label(j), x + 157, y + 171, 20, on ? Cyan : Steel, 260, Display, .5f);
            Zone(key, rect);
        }
        p.Type("爆发颜色", 80, 812, 25, Steel);
        Button("burst", new(230, 766, 238, 104), Draft.Current.BurstFollowsNote ? "跟随音符" : "固定颜色", false, 21, 26);
        Button("test", new(493, 766, 227, 104), "测试命中", false, 21, 26);
        Button("compare", new(738, 766, 379, 104), _s.Comparing ? "松开恢复草稿" : "按住对比原方案", _s.Comparing, 21, 26);
        Selector(p, 1200, 158, false); Picker(p);
        p.Fill(new(0, 890, 1920, 190), Navy);
        p.Line(0, 891, 1920, 891, Grey.A(.38f), 1);
        Button("undo", new(74, 928, 189, 110), "撤销", false, 23, 29, Draft.CanUndo);
        Button("redo", new(270, 928, 189, 110), "重做", false, 23, 29, Draft.CanRedo);
        Button("factory", new(537, 928, 260, 110), "恢复此颜色", false, 23, 29);
        Button("reset", new(815, 928, 249, 110), "恢复六色", false, 23, 29);
        Button("apply", new(1495, 918, 332, 132), "应用配色", true, 25, 33, Draft.IsDirty);
    }
    private void Picker(Paint p)
    {
        var color = _s.Selected;
        var edge = Color.FromHsv(_s.Hue, 1, 1);
        p.Cut(SV, 0, Colors.White, edge);
        p.Vertical(SV, Colors.Black.A(0), Colors.Black);
        for (int j = 0; j < 6; j++)
        {
            float h = Hue.Size.X / 6;
            p.Cut(new(Hue.Position.X + h * j, Hue.Position.Y, h, Hue.Size.Y), 0,
                Color.FromHsv(j / 6f, 1, 1), Color.FromHsv((j + 1) / 6f, 1, 1));
        }
        var pt = SV.Position + V(color.S, 1 - color.V) * SV.Size;
        void Cursor(Vector2 at)
        {
            p.Arc(at, 16, 0, Mathf.Tau, Navy, 8); p.Arc(at, 16, 0, Mathf.Tau, White, 4);
        }
        Cursor(pt); Cursor(V(Hue.Position.X + _s.Hue * Hue.Size.X, Hue.GetCenter().Y));
        p.Line(SV.Position.X - 15, pt.Y, SV.Position.X - 3, pt.Y, White, 4);
        p.Line(pt.X, SV.Position.Y - 16, pt.X, SV.Position.Y - 3, White, 4);
        Zone("sv", SV.Grow(12), 0, Axis.Pad, "sv");
        Zone("hue", Hue.GrowIndividual(16, 17, 16, 17), 0, Axis.Slider, "hue");
        p.Fill(new(1201, 727, 218, 77), Night.Lerp(Cyan, Heat("hex") * .34f));
        p.Type("#" + NotePalette.ToHex(color), 1310, 764, 27, White, 197, align: .5f);
        p.Line(1201, 805, 1419, 805, Cyan, 2.2f); Zone("hex", new(1191, 719, 239, 100));
        p.Type($"RGB    {color.R8} / {color.G8} / {color.B8}", 1452, 763, 24, White.Lerp(Cyan, Heat("rgb")), 357);
        Zone("rgb", new(1433, 719, 402, 100));
        p.Type("最近", 1201, 850, 22, Steel);
        for (int i = 0; i < 5; i++)
        {
            float x = 1286 + 99 * i;
            var col = i < _s.Recent.Count ? new Color(_s.Recent[i]) : Grey.A(.38f);
            p.Cut(new(x, 825, 69, 48), 14, col, null, 2);
            if (i < _s.Recent.Count) Zone("recent/" + i, new(x - 14, 813, 98, 76));
        }
        if (Dragging)
        {
            p.Cut(new(1778, 390, 100, 311), 0, color);
            p.Line(1778, 392, 1878, 392, White, 2);
        }
    }
    private void Selector(Paint p, float x, float y, bool second)
    {
        for (int j = 0; j < 6; j++)
        {
            float left = x + 187 * (j % 3), top = y + 101 * (j / 3); bool on = (second ? CompareTo : _s.Channel) == j;
            string key = (second ? "second/" : "channel/") + j;
            var rect = new Rect2(left, top, 177, 91);
            var col = _s.Shown.Get((NoteColorChannel)j);
            p.Cut(rect, 0, Shadow.Lightened(on ? .15f : Heat(key) * .2f), Shadow);
            p.Cut(new(left + 23, top + 32, 30, 26), 8, col);
            p.Type(Label(j), left + 61, top + 45, 19, White, 105, Display);
            if (on) p.Line(left, top + 91, left + 177, top + 91, Cyan, 4);
            Zone(key, rect.Grow(4));
        }
    }
    private void Observe(Paint p)
    {
        Banner("可读性观察", "CONTRAST", 609);
        Button("compare", new(787, 11, 349, 109), _s.Comparing ? "松开恢复草稿" : "按住对比原方案", _s.Comparing, 22, 26);
        for (int j = 0; j < 3; j++)
        {
            float y = 171 + 276 * j;
            var bg = Backdrops[j];
            var ratio = NotePaletteMetrics.Contrast(_s.Selected, bg);
            p.Fill(new(88, y, 1052, 242), bg);
            p.Type("#" + NotePalette.ToHex(bg), 138, y + 47, 25, White);
            p.Type($"基础色对比度    {ratio:F2}  /  1", 1084, y + 47, 24, ratio < 3 ? Gold : White, 468, align: 1);
            p.Type("原方案", 343, y + 202, 23, White, align: .5f);
            p.Type(_s.Comparing ? "原方案" : "草稿", 862, y + 202, 23, White, align: .5f);
        }
        var other = _s.Shown.Get((NoteColorChannel)CompareTo);
        float diff = NotePaletteMetrics.DeltaE(_s.Selected, other);
        p.Type("CIE 76", 1226, 196, 20, Cyan, 225, Display);
        p.Type(Label(_s.Channel) + "     /     " + Label(CompareTo), 1224, 279, 37, White, 532);
        p.Type("ΔE    " + diff.ToString("F2"), 1220, 369, 55, diff < 15 ? Gold : White, 568, Display);
        p.Fill(new(1215, 436, 556, 164), Backdrops[0]);
        Selector(p, 1216, 627, true);
        Button("nearest", new(1214, 876, 556, 117), "最近类型   ·   " + Label(_s.Nearest), _second < 0, 23, 30);
        p.Type("固定背景样张，数值仅比较基础色。", 1225, 1031, 21, Steel, 581);
    }
}
