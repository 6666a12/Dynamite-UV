using Godot;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

// The same sheet can write into the palette editor's undoable draft or apply a settings import.
internal sealed partial class CodeSheet : TouchPage
{
    private readonly TextEdit _text = new() { Name = "ShareText" };
    internal SharePayload Original = null!;
    internal bool ToDraft;
    internal Func<SharePayload, bool> Apply = null!;
    internal Action<bool> Closed = null!;
    private SharePayload? _pending;
    private string _error = "";
    private bool Gameplay => Original.Values != null;
    protected override bool Standalone => true;
    protected override bool Native(Vector2 pt) => _pending == null && _text.GetRect().HasPoint(pt);
    protected override void Setup()
    {
        AddChild(_text);
        _text.Position = V(509, 448); _text.Size = V(906, 141);
        _text.WrapMode = TextEdit.LineWrappingMode.Boundary;
        TextFieldTouch.Attach(_text);
        _text.AddThemeFontOverride("font", Bold); _text.AddThemeFontSizeOverride("font_size", 27);
        _text.AddThemeColorOverride("font_color", White);
        _text.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        _text.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _text.Text = Original.Encode();
        _text.TextChanged += () => { _error = ""; };
    }
    protected override void Back()
    {
        if (_text.HasFocus()) { _text.ReleaseFocus(); return; }
        if (_pending != null) { _pending = null; _text.Visible = true; _error = ""; return; }
        Closed(false);
    }
    protected override void TouchStart(string key, Vector2 point) => _text.ReleaseFocus();
    protected override void Command(string key)
    {
        switch (key)
        {
            case "back": Back(); return;
            case "copy":
                string raw = Original.Encode();
                DisplayServer.ClipboardSet(raw);
                if (DisplayServer.ClipboardGet() == raw) Say("已复制当前方案");
                else { _text.Text = raw; _text.GrabFocus(); _text.SelectAll(); _error = "复制未完成，请从输入框复制。"; }
                return;
            case "paste":
                string paste = DisplayServer.ClipboardGet();
                if (string.IsNullOrWhiteSpace(paste) || paste.Length > 256) { _error = "请粘贴有效的短码。"; return; }
                _text.Text = paste; _error = ""; return;
            case "preview":
                _pending = SharePayload.Parse(_text.Text, Gameplay);
                if (_pending == null) { _error = "代码类型或数值不正确，原设置已保留。"; return; }
                _text.Visible = false; _error = ""; return;
            case "accept":
                if (_pending == null) return;
                if (Apply(_pending)) Closed(true); else _error = "写入失败，原设置已恢复。";
                break;
        }
    }
    protected override void PaintPage()
    {
        var p = Pen;
        Zone("field-blur", new(0, 0, 1920, 1080));
        if (_pending is not { } data)
        {
            p.Panel(new(412, 205, 1096, 668), Cyan);
            p.Type(Gameplay ? "游玩配置码" : "配色码", 495, 303, 42, White);
            p.Type("复制当前方案，或粘贴新代码后预览。", 496, 388, 28, Steel);
            p.Fill(new(494, 433, 936, 160), Navy);
            p.Line(494, 593, 1430, 593, _error != "" ? Warning : Cyan, 3);
            p.Type(_error, 494, 654, 25, Warning, 921);
            Button("back", new(479, 706, 213, 118), "取消");
            Button("copy", new(700, 706, 283, 118), "复制当前方案", false, 23, 29);
            Button("paste", new(990, 706, 196, 118), "粘贴");
            Button("preview", new(1193, 706, 247, 118), "预览", true);
        }
        else
        {
            p.Panel(new(412, 151, 1096, 790), Cyan);
            p.Type("预览导入结果", 495, 240, 42, White);
            for (int j = 0; j < 6; j++)
            {
                float x = 495 + j * 158;
                p.Cut(new(x, 314, 156, 83), 17, Color.FromHtml("#" + data.Hex[j]));
                p.Type("#" + data.Hex[j], x + 70, 425, 20, Steel, 141, align: .5f);
            }
            p.Type("爆发颜色   " + (data.Follow ? "跟随音符" : "固定颜色"), 496, 494, 28, White);
            if (data.Values is { } v)
            {
                static string On(int b) => b == 1 ? "开" : "关";
                p.Type($"落速 {v[0]}       亮度 {v[1]}%       HUD {(v[8] == 0 ? "完整" : "极简")}       压暗 {v[9]}%", 496, 556, 27, White);
                p.Type($"命中 {SettingsBook.Motions[v[2]]}       尺度 {v[3]}%       残影 {SharePayload.Trails[v[5]]} ms", 496, 603, 27, White);
                p.Type($"闪光 {On(v[4])}       判定浮字 {On(v[6])}       早晚提示 {On(v[7])}", 496, 650, 27, White);
            }
            p.Type(_error != "" ? _error : ToDraft ? "写入当前草稿后，可撤销或继续修改。" : "保留其他配色槽、判定偏移和音量。", 496, 723, 26, _error != "" ? Warning : Steel);
            Button("back", new(900, 776, 240, 117), "返回");
            Button("accept", new(1146, 776, 286, 117), ToDraft ? "写入草稿" : "应用", true);
        }
    }
}
