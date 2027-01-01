using Godot;
using static DynamiteUniverse.Ui.Ink;
using Row = DynamiteUniverse.Ui.SettingsBook.Row;
using Kind = DynamiteUniverse.Ui.SettingsBook.Kind;
namespace DynamiteUniverse.Ui;

public partial class SettingsScreen : TouchPage
{
    private readonly Chassis _back = new();
    private readonly Rail _scroll = new();
    private readonly Drawer _preview = new();
    private LiveSamples _notes = null!;
    private readonly SettingsChannelMonitor _monitor = new();
    private readonly Dictionary<int, float> _switches = new();
    private CoreLayer? _core;
    private SettingsBook _book = null!;
    private ThemeStudio? _studio;
    private CodeSheet? _code;
    private float _dt;
    private float _lightTime, _changeAge = 1;
    private int _changedRow = -1;
    private const float Left = 480, Top = 143, Bottom = 1064;
    private int _section, _slider = -1, _oldValue, _confirm = -2;
    private float End => 1641 - 391 * _preview.Position;
    private float DrawerLeft => 1920 - 467 * _preview.Panel;
    private bool Modal => _confirm != -2;
    protected override Vector2 ToastPosition => V(939, 70);
    protected override bool Enabled => base.Enabled && _studio == null && _code == null;
    protected override void Setup()
    {
        _book = new(Config, Pref);
        _notes = new() { Settings = Config, Preferences = Pref };
        bool restore = Session.ReturnToSettings;
        Session.ReturnToSettings = false;
        _scroll.Reset(restore ? Session.SettingsScroll : 0, _book.Begins[^1]);
        _preview.Set(restore && Session.SettingsPreview, true);
        AddChild(_back); AddChild(_notes); AddChild(_monitor);
        UpdateLayout(0);
    }
    private void Save(bool buses = false, int changedRow = -1)
    {
        if (buses) Config.ApplyAudioBuses();
        if (!(Config.TrySave() & Pref.Save())) { Say("无法写入设置，请检查可用空间", true); return; }
        if (changedRow >= 0 && !Off) { _changedRow = changedRow; _changeAge = 0; }
    }
    protected override void Back()
    {
        if (Modal) { _confirm = -2; return; }
        if (_preview.Open) { _preview.Set(false, Off); return; }
        ReturnToSource();
    }
    private void ReturnToSource()
    {
        if (!TransitionDirector.Navigate(Session.SettingsOrigin, TransitionKind.Back))
            Say("无法返回上一页", true);
    }
    private void Navigate(string destination)
    {
        Session.SettingsScroll = _scroll.Offset; Session.SettingsPreview = _preview.Open;
        Session.ReturnToSettings = true;
        if (!TransitionDirector.Navigate(destination)) { Session.ReturnToSettings = false; Say("无法打开，请重试", true); }
    }
    private void Themes()
    {
        _scroll.Halt(); StopCore(); _notes.Visible = false;
        _studio = new ThemeStudio { ZIndex = 30 };
        _studio.Closed = applied =>
        {
            _studio!.Visible = false; _studio.QueueFree(); _studio = null;
            UpdateLayout(0);
            if (applied) Say("已应用" + Style.Title + "主题");
        };
        AddChild(_studio);
    }
    private void StopCore()
    {
        if (_core == null) return;
        _core.Visible = false; _core.QueueFree(); _core = null;
    }
    protected override void Step(float dt)
    {
        if (_studio != null || _code != null) return;
        _dt = dt;
        if (!Modal)
        {
            _scroll.Tick(dt, Full);
            _preview.Step(dt, Motion, Pressed == "handle");
            if (Ambient) _lightTime = (_lightTime + dt) % 16;
            _changeAge = Math.Min(1, _changeAge + dt);
        }
        UpdateLayout(dt);
    }
    private void UpdateLayout(float dt)
    {
        _section = _book.Begins.FindLastIndex(x => x <= _scroll.Offset + 66);
        bool preview = _preview.Value > 0 && !Modal;
        _notes.Visible = preview && _section != 4;
        _notes.Position = V(DrawerLeft + 43, 199);
        _notes.Modulate = Colors.White.A(_preview.Content);
        if (_notes.Visible && (!Full || Ambient)) _notes.UpdatePreview(dt, Full);
        if (preview && _section == 4)
        {
            if (_core == null) { _core = new CoreLayer { ZIndex = 2 }; AddChild(_core); }
            if (Ambient) Session.Phase = (Session.Phase + dt) % 16;
            _core.Modulate = Colors.White.A(_preview.Content);
            _core.Set(Style, new(Full ? Session.Phase : 0, 0, 0), V(DrawerLeft + 232, 428), 397, Pref.Quality);
        }
        else StopCore();
        _back.Set(Style, 0, 1, _lightTime, Full, V(1600, 369), 1);
        foreach (var row in _book.Rows)
        {
            if (row.Kind != Kind.Switch) continue;
            float target = row.Read!();
            _switches[row.Id] = Off ? target : Mathf.MoveToward(_switches.GetValueOrDefault(row.Id, target), target, dt / .1f);
        }
    }
    protected override void Command(string key)
    {
        var parts = key.Split('/');
        int i = parts.Length > 1 ? int.Parse(parts[1]) : 0;
        switch (parts[0])
        {
            case "back": ReturnToSource(); break;
            case "group": _scroll.To(_book.Begins[i], !Full); break;
            case "handle": _preview.Set(!_preview.Open, Off); break;
            case "hit": _notes.Test(); break;
            case "calibrate": Navigate(UiRoutes.Calibration); break;
            case "themes": Themes(); break;
            case "palette": Navigate(UiRoutes.NoteColors); break;
            case "color-code":
            case "game-code":
                _scroll.Halt();
                _code = new CodeSheet
                {
                    ZIndex = 30,
                    Original = SharePayload.From(Config, Pref, key == "game-code"),
                    Apply = data => data.Apply(Config, Pref),
                    Closed = ok =>
                    {
                        _code!.Hide(); _code.QueueFree(); _code = null;
                        if (ok) { _notes.Refresh(); Say("已应用新方案"); }
                    }
                };
                AddChild(_code);
                break;
            case "listen": _monitor.Listen(_book.Rows[i].Route); break;
            case "reset": _confirm = parts.Length > 1 ? i : -1; _scroll.Halt(); break;
            case "no": _confirm = -2; break;
            case "yes":
                _book.Reset(_confirm); _confirm = -2;
                _notes.Refresh(); Say("已恢复默认设置"); Save(true);
                break;
            case "offset":
            case "choice":
            case "switch":
            case "slide":
                Row row = _book.Rows[i];
                int oldValue = row.Read!(), value = oldValue;
                if (parts[0] == "slide") value = SlideValue(row, Finger.X);
                if (parts[0] == "offset") value = Math.Clamp(value + int.Parse(parts[2]), row.Min, row.Max);
                if (parts[0] == "choice") value = int.Parse(parts[2]);
                if (parts[0] == "switch") value = 1 - value;
                row.Write!(value); Save(row.Section == 3, row.Read() != oldValue ? row.Id : -1);
                break;
        }
    }
    private (float Left, float Right) Span(Row row)
    {
        float x = End - (row.Section == 3 ? 303 : 132);
        return (Math.Max(Left + 192, x - 362), x);
    }
    private int SlideValue(Row row, float x)
    {
        var (start, end) = Span(row);
        float u = Math.Clamp((x - start) / (end - start), 0, 1);
        return row.Min + row.Step * Mathf.RoundToInt(u * (row.Max - row.Min) / row.Step);
    }
    protected override void TouchStart(string key, Vector2 at)
    {
        if (at.X > 424 && at.X <= End + 36 && at.Y >= Top) _scroll.Halt();
    }
    protected override void Pan(string container, Vector2 delta, Vector2 at, bool end, bool canceled)
    {
        if (container == "list") { _scroll.Drag(delta.Y, _dt, end, canceled); return; }
        if (!container.StartsWith("slide/")) return;
        var row = _book.Rows[int.Parse(container[6..])];
        if (_slider < 0) { _slider = row.Id; _oldValue = row.Read!(); }
        row.Write!(canceled ? _oldValue : SlideValue(row, at.X));
        if (row.Section == 3) Config.ApplyAudioBuses();
        if (end) { _slider = -1; if (!canceled) Save(changedRow: row.Read!() != _oldValue ? row.Id : -1); }
    }
    protected override void FocusLost() => _changeAge = 1;
    protected override void PaintPage()
    {
        if (_studio != null) return;
        var p = Pen;
        p.Fill(new(0, 0, 1920, 1080), Navy.A(.69f));
        p.Poly(Night.A(.86f), V(417, 0), V(1652, 0), V(1233, 1080), V(355, 1080));
        p.Poly(Style.Alloy.A(.18f), V(1680, 0), V(1920, 0), V(1920, 1080), V(1261, 1080));
        p.Quad(V(0, 150), V(412, 150), V(374, 1080), V(0, 1080),
            Style.Paper, Style.Paper.A(.86f), Style.Paper.A(.72f), Style.Paper.A(.86f));
        for (int j = 0; j < SettingsBook.Labels.Length; j++)
        {
            float y = 238 + j * 118, w = 412 - .041f * (y - 150);
            var key = "group/" + j;
            bool selected = _section == j;
            if (selected)
            {
                p.Cut(new(-4, y - 59, w + 6, 118), 5, Night, Shadow);
                p.Fill(new(0, y - 59, 10, 118), Cyan);
            }
            if (Heat(key) > 0) p.Fill(new(0, y - 59, w, 118), Cyan.A(.24f * Heat(key)));
            p.Type((j + 1).ToString("00"), 72, y + 2, 19, selected ? Cyan : Shadow, 44, Display);
            p.Type(SettingsBook.Labels[j], 130, y, 30, selected ? White : Navy, 226);
            Zone(key, new(0, y - 59, w, 118));
        }
        Zone("list", new(424, Top, End + 58 - 424, 1080 - Top), 0, Axis.Vertical, "list");
        float offset = _scroll.Offset + _scroll.Pull;
        foreach (var row in _book.Rows)
        {
            float y = Top + row.Top - offset + row.Height * .5f;
            if (y < Top - 65 || y > 1143) continue;
            DrawRow(p, row, y);
        }
        p.Fill(new(416, 0, End - 380, Top), Night);
        p.Cut(new(End + 36, 0, 179, Top), 0, Night, Night.A(0));
        p.Line(647, 70, End, 70, Steel.A(.47f), 1.5f);
        p.Vertical(new(422, Top, End - 390, 14), Night, Night.A(0));
        p.Vertical(new(422, 1030, End - 390, 50), Navy.A(0), Navy.A(.71f));
        Banner("设置", "SETTINGS", 570);
        float track = Top + 28, length = 827, thumb = length * (Bottom - Top) / (_book.End + 420);
        float start = track + (length - thumb) * _scroll.Offset / _scroll.Limit;
        p.Line(End + 41, track, End + 41, track + length, White.A(.1f * _preview.LayoutOpacity), 2);
        p.Line(End + 41, start, End + 41, start + thumb, Steel.A(.68f * _preview.LayoutOpacity), 4);
        DrawDrawer(p);
        if (Modal)
        {
            ClearZones();
            p.Panel(new(510, 272, 900, 524), Cyan);
            string title = _confirm < 0 ? "重置全部设置？" : "恢复「" + SettingsBook.Labels[_confirm] + "」默认值？";
            p.Type(title, 592, 385, 43, White, 750);
            p.Type(_confirm < 0 ? "落速、判定偏移、音量和界面偏好将恢复默认。" : "只更改本组设置，其他组保持不变。", 592, 484, 29, Steel, 757);
            p.Type("保留本地成绩、曲库和配色槽。", 592, 535, 29, Steel);
            Button("no", new(770, 632, 276, 121), "取消");
            Button("yes", new(1058, 632, 280, 121), "确认重置", true);
        }
    }
    private void RowZone(string key, Rect2 rect, bool slider = false)
    {
        rect = rect.Intersection(new Rect2(426, Top, End - 378, Bottom - Top));
        if (rect.Size.Y >= 66 && !_preview.Moving)
            Zone(key, rect, 0, slider ? Axis.ListSlider : Axis.Vertical, slider ? key : "list");
    }
    private void DrawRow(Paint p, Row r, float y)
    {
        float x = End; int id = r.Id;
        var value = r.Read?.Invoke() ?? 0;
        if (r.Kind == Kind.Group)
        {
            p.Type((r.Section + 1).ToString("00"), Left, y + 5, 22, Cyan, 47, Display);
            p.Type(r.Name, Left + 54, y, 37, Cyan, 340);
            if (r.Section != 6)
            {
                string key = "reset/" + r.Section;
                var tint = Steel.Lerp(Cyan, Heat(key)).A(_preview.LayoutOpacity);
                p.Arc(V(x - 187, y), 11, -2.2f, 2.94f, tint, 2.6f);
                p.Line(x - 197, y - 2, x - 197, y - 14, tint, 2.6f); p.Line(x - 197, y - 2, x - 184, y - 3, tint, 2.6f);
                p.Type("恢复本组默认", x - 12, y, 24, tint, 156, align: 1);
                RowZone(key, new(x - 261, y - 59, 279, 118));
            }
            return;
        }
        string sub = r.Route switch
        {
            "speed" => "× " + Config.FallSpeedMultiplier.ToString("0.0"),
            "palette" => Config.ActiveNotePalette.Name,
            _ when r.Name == "自动演示" => "开启后不计成绩",
            _ when r.Name == "判定模式" && Config.GameplayMode == Shared.Judge.GameplayMode.Hardcore => "强制开启 BLEED",
            _ => ""
        };
        p.Line(Left, y + 63, x, y + 63, Steel.A(.2f));
        if (id == _changedRow && !Off && _changeAge < (Full ? .24f : .1f))
        {
            float t = Range(_changeAge, 0, Full ? .24f : .1f);
            float head = Full ? Mix(x - 166, x, t) : x;
            p.Beam(V(head - 49, y + 63), V(head, y + 63), Style.Lamp.A(1 - t), 2.7f);
        }
        p.Type(r.Name, Left, y - (sub == "" ? 0 : 13), 29, r.Route == "reset" ? Warning : White, x - Left - 228);
        if (sub != "") p.Type(sub, Left, y + 26, 20, Steel, 235);
        p = p.Fade(_preview.LayoutOpacity);
        switch (r.Kind)
        {
            case Kind.Slider:
                var (a, b) = Span(r); float u = (float)(value - r.Min) / (r.Max - r.Min), t = Mix(a, b, u);
                var active = "slide/" + id;
                p.Line(a, y, b, y, Grey, 6); p.Line(a, y, t, y, Cyan, 6);
                if (_slider == id || Heat(active) > 0) p.Beam(V(t - 11, y), V(t + 11, y), Cyan.A(.43f), 17);
                p.Cut(new(t - 17, y - 23, 34, 46), 9, Cyan, White, 2);
                p.Type(value + (r.Route == "speed" ? "" : "%"), b + 94, y, 29, White, 107, Display, .5f);
                RowZone(active, new(a - 33, y - 57, b - a + 69, 114), true);
                if (r.Section == 3)
                {
                    var listen = "listen/" + id;
                    var col = White.Lerp(Cyan, Heat(listen));
                    p.Poly(col, V(x - 113, y - 12), V(x - 113, y + 12), V(x - 93, y));
                    p.Type("试听", x - 74, y, 25, col);
                    RowZone(listen, new(x - 147, y - 59, 165, 118));
                }
                break;
            case Kind.Offset:
                int[] steps = [-100, -10, 10, 100];
                p.Type((value > 0 ? "+" : "") + value + " ms", x - 317, y, 29, Cyan, 158, align: .5f);
                for (int k = 0; k < 4; k++)
                {
                    float mid = x - 599 + 134 * k + (k >= 2 ? 161 : 0);
                    string key = "offset/" + id + "/" + steps[k];
                    var enabled = steps[k] < 0 ? value > r.Min : value < r.Max;
                    p.Type(steps[k].ToString("+0;-0;0"), mid, y, 27, White.Lerp(Cyan, Heat(key)).A(enabled ? 1 : .35f), 100, Display, .5f);
                    if (enabled) RowZone(key, new(mid - 67, y - 62, 134, 124));
                }
                break;
            case Kind.Switch:
                var sw = "switch/" + id;
                p.Toggle(V(x - 74, y), value != 0, _switches.GetValueOrDefault(id, value), Cyan.Lerp(White, Heat(sw)));
                RowZone(sw, new(x - 238, y - 60, 257, 120)); break;
            case Kind.Options:
                float width = r.Items.Length switch { 4 => 506, 3 when r.Items[1].Length > 3 => 534, _ => 450 };
                var step = width / r.Items.Length;
                for (int n = 0; n < r.Items.Length; n++)
                {
                    float mid = x - width + (n + .5f) * step;
                    var key = "choice/" + id + "/" + n;
                    bool on = value == n;
                    var rect = new Rect2(mid - step * .5f - 3, y - 50, step + 6, 100);
                    p.Cut(rect, 17, (on ? Cyan : Shadow).Lerp(White, .25f * Heat(key)), on ? Cyan.Lightened(.17f) : Style.Alloy.Lerp(Shadow, .72f), 3);
                    p.Type(r.Items[n], mid, y, 26, on ? Navy : White, step - 17, align: .5f);
                    RowZone(key, new(mid - step * .5f, y - 58, step, 116));
                }
                break;
            case Kind.Action:
                var panel = new Rect2(x - 278, y - 51, 278, 102);
                p.Cut(panel, 21, Shadow.Lerp(Cyan, Heat(r.Route) * .32f), Style.Alloy.Lerp(Shadow, .72f), 3);
                if (r.Route == "themes")
                {
                    p.Cut(new(x - 214, y - 17, 40, 34), 9, Style.Lamp);
                    p.Type(Style.Title, x - 155, y, 28, White);
                }
                else p.Type(r.Items[0], x - 158, y, 27, r.Route == "reset" ? Warning : White, 194, align: .5f);
                p.Arrow(V(x - 58, y), 13, White);
                RowZone(r.Route, new(x - 292, y - 60, 310, 120)); break;
        }
    }
    private void DrawDrawer(Paint p)
    {
        float x = DrawerLeft;
        if (_preview.Value > 0)
        {
            Zone("block", new(x, 0, 467, 1080));
            p.Fade(_preview.Opacity).Cut(new(x, 0, 467, 1080), 0, Style.Body.Lerp(Night, .69f), Style.Body);
            p.Line(x, 2, 1920, 2, Cyan.A(_preview.Opacity), 3);
            p = p.Fade(_preview.Content);
            float light = Full ? .5f - .5f * Mathf.Cos(_lightTime * Mathf.Tau / 8) : 0;
            float travel = Full && _changeAge is >= .08f and < .47f ? (_changeAge - .08f) / .39f : -1;
            float arrival = Full ? Range(_changeAge, .35f, .46f) * (1 - Range(_changeAge, .46f, .62f)) :
                Off ? 0 : 1 - Range(_changeAge, 0, .1f);
            p.Corner(Style, V(x + 24, 183), 1, 232, 267, light, travel, arrival);
            p.Corner(Style, V(x + 439, 874), -1, 190, 188, light);
            p.Type("实时预览", x + 41, 100, 37, White);
            p.Type("LIVE PREVIEW", x + 41, 151, 19, Cyan, 272, Display);
            var panel = V(x + 42, 198);
            p.Cut(new(panel, V(378, 662)), 0, Navy, Style.Ink.Lerp(Navy, .73f));
            if (_section == 4)
            {
                p.Arc(V(x + 232, 428), 164, 0, Mathf.Tau, Style.Accent.A(.43f));
                p.Cut(new(x + 153, 651, 43, 33), 10, Style.Accent);
                p.Type(Style.Title, x + 206, 668, 35, White);
                p.Type(Style.Description, x + 231, 722, 24, White, 353, align: .5f);
                ThemeStudio.Swatches(p, Style, x + 75, 780, 60, 34);
            }
            else
            {
                p.Vertical(new(x + 44, 203, 372, 654), Style.Alloy.A(.25f * (1 - Config.BackgroundDimPercent * .01f)), Navy.A(.87f));
                p.Beam(V(x + 43, 734), V(x + 418, 734), Cyan.A(.81f), 2);
                p.Type("轻触测试命中", x + 232, 811, 24, Steel, 326, align: .5f);
                if (!_preview.Moving) Zone("hit", new(x + 30, 196, 411, 674));
            }
            p.Line(x + 45, 900, x + 418, 900, Steel.A(.51f));
            string text = _section == 4 ? $"动效 {SettingsBook.Motions[(int)Motion]}    /    画质 {SettingsBook.Qualities[Pref.Quality]}" :
                $"落速 {Config.FallSpeedLevel}    /    亮度 {Config.NoteBrightnessPercent}%";
            p.Type(text, x + 44, 951, 25, White, 371);
            if (_core?.Failed == true) p.Type("静态预览", x + 44, 1002, 22, Warning);
        }
        DrawerHandle(_preview, "handle", "预览", 1798, 1331, 498, 122, Style.Paper);
    }
}
