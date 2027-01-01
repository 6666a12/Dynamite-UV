using Godot;
using DynamiteUniverse.Game;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

// Continuations keep preset changes and leaving the editor subject to the same dirty check.
internal sealed partial class PaletteSheet : TouchPage
{
    internal PaletteState State = null!;
    internal Action<bool> Close = null!;
    internal string Initial = "";
    private string _view = "", _error = "";
    private int _slot = -1;
    private readonly List<LineEdit> _fields = new();
    private bool Numeric => _view is "hex" or "rgb";
    protected override bool Native(Vector2 pt) => _fields.Any(f => f.Visible && f.GetRect().HasPoint(pt));
    protected override bool Standalone => true;
    protected override void Setup()
    {
        for (int i = 0; i < 3; i++)
        {
            var box = new LineEdit { Name = "Entry" + i, SelectAllOnFocus = true, Visible = false };
            box.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            box.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            box.AddThemeFontOverride("font", Bold); box.AddThemeFontSizeOverride("font_size", 36);
            box.AddThemeColorOverride("font_color", White);
            box.TextChanged += _ => _error = "";
            int j = i;
            box.TextSubmitted += _ =>
            {
                if (_view == "rgb" && j < 2) _fields[j + 1].GrabFocus();
                else { box.ReleaseFocus(); Command("accept"); }
            };
            TextFieldTouch.Attach(box);
            _fields.Add(box); AddChild(box);
        }
        Change(Initial);
    }
    private void Change(string view)
    {
        foreach (var f in _fields) { f.ReleaseFocus(); f.Visible = false; }
        _view = view; _error = "";
        if (view is "hex" or "rgb" or "name")
        {
            var c = State.Selected;
            int[] rgb = [c.R8, c.G8, c.B8];
            for (int i = 0; i < (view == "rgb" ? 3 : 1); i++)
            {
                var f = _fields[i]; bool component = view == "rgb";
                f.Position = V(563 + i * 281, 444);
                f.Size = V(component ? 218 : 795, 95);
                f.VirtualKeyboardType = component ? LineEdit.VirtualKeyboardTypeEnum.Number : LineEdit.VirtualKeyboardTypeEnum.Default;
                f.MaxLength = 64;
                f.Text = view switch
                {
                    "hex" => "#" + State.Hex,
                    "name" => State.Draft.Current.Slots[_slot].IsEmpty ? "" : State.Draft.Current.Slots[_slot].Name,
                    _ => rgb[i].ToString()
                };
                f.PlaceholderText = view == "name" ? "输入配色名称" : "";
                f.Visible = true;
            }
        }
        CancelInput(); ClearZones(); QueueRedraw();
    }
    protected override void Back()
    {
        if (_fields.FirstOrDefault(f => f.HasFocus()) is { } edit) { edit.ReleaseFocus(); return; }
        if (_view is "clear" or "name" or "switch") { Change("slots"); return; }
        Close(false);
    }
    protected override void TouchStart(string key, Vector2 at)
    {
        foreach (var box in _fields) box.ReleaseFocus();
    }
    private void SelectSlot()
    {
        if (State.Draft.Current.Slots[_slot].IsEmpty)
        {
            Change("slots"); _error = "该槽位随草稿放弃，未切换。"; return;
        }
        State.Draft.SelectSlot(_slot); State.Refresh(); Close(false);
    }
    protected override void Command(string key)
    {
        var d = State.Draft;
        if (key.StartsWith("slot/"))
        {
            _slot = int.Parse(key.AsSpan(5));
            if (d.Current.Slots[_slot].IsEmpty) { Change("name"); return; }
            if (_slot == State.Active) { Close(false); return; }
            if (d.IsDirty) { Change("switch"); return; }
            SelectSlot(); return;
        }
        switch (key)
        {
            case "back": Back(); break;
            case "clear": _slot = State.Active; Change("clear"); break;
            case "rename": _slot = State.Active; Change("name"); break;
            case "discard":
            case "save":
                if (key == "save" && !State.Apply()) { _error = "无法保存，请检查可用空间。"; return; }
                if (key == "discard") d.DiscardChanges();
                if (_view == "leave") { Close(true); return; }
                SelectSlot(); break;
            case "accept":
                switch (_view)
                {
                    case "hex":
                        if (!NotePalette.TryParseHex(_fields[0].Text.Trim(), out var c)) { _error = "请输入六位十六进制颜色。"; return; }
                        State.Set(NotePalette.ToHex(c)); Close(false); return;
                    case "rgb":
                        string hex = "";
                        foreach (var f in _fields)
                        {
                            string t = f.Text.Trim();
                            if (t.Length is 0 or > 3 || !t.All(char.IsAsciiDigit) || !byte.TryParse(t, out byte b))
                            {
                                _error = "每个分量请输入 0 到 255 的整数。"; return;
                            }
                            hex += b.ToString("X2");
                        }
                        State.Set(hex); Close(false); return;
                    case "name":
                        string name = _fields[0].Text.Trim().ToUpperInvariant();
                        var slot = d.Current.Slots[_slot];
                        if (!slot.IsEmpty && slot.Name == name) { Change("slots"); return; }
                        bool ok = slot.IsEmpty ? d.CreatePreset(_slot, name) : d.RenamePreset(_slot, name);
                        if (!ok) { _error = "名称无效或已被使用，请换一个名称。"; return; }
                        State.Refresh(); Change("slots"); return;
                    case "clear": d.ClearSlot(_slot); State.Refresh(); Change("slots"); return;
                    case "reset": d.ResetSlot(State.Active); Close(false); return;
                }
                break;
        }
    }
    protected override void PaintPage()
    {
        var p = Pen;
        Zone("blur", new(0, 0, 1920, 1080));
        if (_view == "slots") { Slots(p); return; }
        p.Panel(new(473, 265, 976, 521), Cyan);
        if (Numeric || _view == "name")
        {
            bool create = _view == "name" && State.Draft.Current.Slots[_slot].IsEmpty;
            string text = Numeric ? (_view == "hex" ? "HEX 颜色" : "RGB 颜色") : create ? "新建配色" : "重命名";
            p.Type(text, 550, 345, 42, White);
            p.Type(Numeric ? (_view == "hex" ? "六位十六进制颜色" : "红、绿、蓝，每项 0–255") :
                "1–12 位，支持英文字母、数字、空格和连字符。", 550, 406, 24, Steel, 839);
            foreach (var f in _fields.Where(f => f.Visible))
            {
                var r = f.GetRect().Grow(9);
                p.Fill(r, Navy);
                p.Line(r.Position.X, r.End.Y, r.End.X, r.End.Y, f.HasFocus() ? Cyan : Grey, 3);
            }
            p.Type(_error, 551, 590, 24, Warning, 836);
            Button("back", new(824, 630, 258, 112), "取消");
            Button("accept", new(1095, 630, 270, 112), create ? "复制当前配色" : "确定", true, 23, 28);
            return;
        }
        bool dirty = _view is "leave" or "switch";
        string title = dirty ? "有尚未应用的配色修改" : _view == "clear" ? "清空当前配色槽？" : "恢复六种音符颜色？";
        p.Type(title, 550, 372, 40, White, 844);
        string info = dirty ? "此次操作涉及整个配色库草稿。" : _view == "clear" ? "草稿将切回第一槽，清空操作可以撤销。" : "仅恢复当前槽的出厂色，名称和爆发颜色偏好保留。";
        p.Type(info, 550, 471, 28, Steel, 821);
        p.Type(_error, 550, 552, 24, Warning, 821);
        Button("back", new(dirty ? 552 : 840, 610, 259, 117), "取消");
        if (dirty) Button("discard", new(835, 610, 259, 117), "放弃修改");
        Button(dirty ? "save" : "accept", new(1110, 610, 260, 117), dirty ? "全部应用" : "确定", true);
    }
    private void Slots(Paint p)
    {
        var d = State.Draft;
        p.Panel(new(414, 102, 1092, 883), Cyan);
        p.Type("配色槽", 493, 196, 43, White);
        p.Type(d.Current.Slots.Count(s => !s.IsEmpty) + " / 10", 683, 204, 22, Steel, 181, Display);
        for (int i = 0; i < 10; i++)
        {
            int n = i % 2;
            float x = 488 + n * 475, y = 258 + 106 * (i / 2);
            string key = "slot/" + i; var slot = d.Current.Slots[i]; bool on = i == State.Active;
            var r = new Rect2(x, y, 460, 94);
            p.Cut(r, 23, (on ? Cyan : Shadow).Lerp(White, .21f * Heat(key)), on ? Cyan.Lightened(.06f) : Grey.A(.72f), 4);
            p.Type((i + 1).ToString("00"), x + 43, y + 48, 21, on ? Navy : Steel, 64, Display);
            p.Type(slot.IsEmpty ? "新建" : slot.Name, x + 121, y + 46, 27, on ? Navy : White, 289);
            Zone(key, r.Grow(5));
        }
        p.Type(_error, 500, 793, 22, Warning, 875);
        Button("rename", new(574, 825, 258, 113), "重命名");
        Button("clear", new(853, 825, 261, 113), "清空", false, 25, 30, State.Active != 0);
        Button("back", new(1131, 825, 280, 113), "完成", true);
    }
}
