using Godot;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

internal sealed partial class ThemeStudio : TouchPage
{
    private readonly CoreLayer _core = new() { ZIndex = -1 };
    private readonly Dial _dial = new() { ZIndex = -2 };
    private readonly Chassis _chassis = new();
    private readonly Texture2D[] _thumbs = Finish.All.Select(t => GD.Load<Texture2D>(t.File("-glyph.webp"))).ToArray();
    private readonly Vector2 _center = V(546, 466);
    private Finish _active = null!, _chosen = null!;
    private Task<OpticalMesh>? _request;
    private bool _reflect;
    private int _sample;
    private float _swap = 1, _open, _light, _lampTime;
    private CoverArt _art = null!;
    private Texture2D? _cover;
    private Color _tint;
    private readonly Slide _deploy = new();
    public Action<bool>? Closed;
    protected override bool Standalone => true;
    internal override Finish Style => _active ?? Pref.Look;
    protected override void Setup()
    {
        _chosen = _active = Pref.Look; _reflect = Pref.Reflections;
        AddChild(_chassis); AddChild(_dial); AddChild(_core); AddChild(_sleeve);
        _cover = GD.Load<Texture2D>("res://assets/ui/cover-sample.png");
        ChangeSample();
        Compose(0);
    }
    private void ChangeSample()
    {
        _art = new(_active);
        _tint = _art.Reflection(_cover);
    }
    protected override void Back() => Closed?.Invoke(false);
    protected override void Command(string key)
    {
        switch (key)
        {
            case "cancel": case "back": Back(); break;
            case "reflect": _reflect = !_reflect; break;
            case "apply":
                if (_request != null) return;
                var old = Pref.Theme; var before = Pref.Reflections;
                Pref.Theme = _active.Id; Pref.Reflections = _reflect;
                if (Pref.Save()) Closed?.Invoke(true);
                else { Pref.Theme = old; Pref.Reflections = before; Say("主题未能保存，请重试", true); }
                break;
            default:
                if (key.StartsWith("pick/"))
                {
                    var theme = Finish.All[int.Parse(key[5..])];
                    if (theme == _chosen) return;
                    _chosen = theme; _swap = 0;
                    _request = Session.Meshes.Request(_chosen);
                }
                if (key.StartsWith("view/"))
                {
                    _sample = int.Parse(key[5..]);
                    _deploy.Set(_sample == 1, !Full);
                }
                break;
        }
    }
    protected override void Step(float dt)
    {
        _swap = Off ? 1 : Math.Min(1, _swap + dt / .16f);
        if (_request != null && _swap >= .46f)
        {
            if (_request.IsCompletedSuccessfully)
            {
                _active = _chosen; _request = null; ChangeSample();
            }
            else if (_request.IsCompleted)
            {
                _chosen = _active; _request = null;
                Say("模型读取失败，保留上一款", true);
            }
            else _swap = .46f;
        }
        _deploy.Step(dt, .60f);
        _open = _deploy.Value;
        if (Ambient) Session.Phase = (Session.Phase + dt * (1 - _open / 3)) % 16;
        if (Ambient && _sample == 2) _lampTime = (_lampTime + dt) % 6;
        Compose(dt);
    }
    private void Compose(float dt)
    {
        float phase = Full ? Session.Phase : 0;
        _light = 1 - .82f * (1 - Math.Abs(2 * _swap - 1));
        _chassis.Set(Style, 0, 1, phase, Full, _center, 2);
        _core.Visible = _dial.Visible = _sample != 2;
        if (!_core.Visible) return;
        _dial.Set(Style, _center, 292, phase, 1, _open, 1 - _light);
        _core.Set(Style, new(phase, _open, 0), _center, 733 + 126 * _open, Pref.Quality);
        _core.Modulate = Colors.White.A(_light);
    }
    internal static void Swatches(Paint p, Finish t, float x, float y, float w, float h)
    {
        var colors = new[] { t.Body, t.Alloy, t.Shell, t.Accent, t.Lamp };
        for (int i = 0; i < 5; i++) p.Cut(new(x + i * w, y, w + 11, h), 14, colors[i]);
    }
    protected override void PaintPage()
    {
        var p = Pen;
        p.Poly(Style.Body.Lerp(Night, .47f), V(1213, 0), V(1920, 0), V(1920, 1080), V(862, 1080));
        p.Poly(Style.Ink.A(.32f), V(1196, 0), V(1213, 0), V(862, 1080), V(845, 1080));
        Banner("界面主题", "THEME", 572);
        if (_sample == 2)
        {
            // The sleeve is the one from track select. Localise the transform to a child draw.
            _sleeve.Set(_art, _cover, Full ? .5f - .5f * Mathf.Cos(_lampTime * Mathf.Tau / 6) : 0, _light, _reflect ? _tint : Style.Lamp);
        }
        _sleeve.Visible = _sample == 2;
        p.Type(Style.Title, 111, 834, 51, Style.Lamp.Lightened(.2f));
        p.Type(Style.Description, 262, 836, 28, White, 638);
        if (_core.Failed) p.Type("静态预览", 933, 836, 23, Warning, 175, align: 1);
        for (int i = 0; i < 3; i++)
        {
            var key = "view/" + i; var r = new Rect2(102 + i * 281, 904, 274, 139);
            p.Cut(r, 26, (i == _sample ? Style.Paper : Night).Lerp(Cyan, .2f * Heat(key)), null, 3);
            p.Type(i == 0 ? "首页" : i == 1 ? "展开" : "曲绘", r.GetCenter().X, r.GetCenter().Y, 31, i == _sample ? Navy : White, align: .5f);
            Zone(key, r, 26);
        }
        for (int i = 0; i < Finish.All.Length; i++)
        {
            var t = Finish.All[i];
            float y = 161 + i * 151;
            string key = "pick/" + i;
            bool selected = _chosen == t;
            var r = new Rect2(1101, y - 75, 721, 150);
            p.Cut(r, 0, t.Accent.A((selected ? .22f : 0) + Heat(key) * .12f), White.A((selected ? .085f : 0) + Heat(key) * .08f));
            if (selected) p.Fill(new(1101, y - 75, 6, 150), t.Accent);
            p.Image(_thumbs[i], new(1126, y - 68, 154, 136));
            p.Type(t.Title, 1290, y - 18, 34, White);
            p.Type(t.Id.ToUpperInvariant(), 1290, y + 26, 17, Steel, 172, Regular);
            Swatches(p, t, 1488, y - 24, 29, 48);
            if (Pref.Theme == t.Id) p.Type("当前", 1663, y, 23, Steel);
            if (selected)
            {
                if (_request != null) p.Type("读取中", 1804, y, 21, Cyan, 74, align: 1);
                else
                {
                    p.Line(1751, y, 1761, y + 10, Cyan, 3);
                    p.Line(1761, y + 10, 1782, y - 14, Cyan, 3);
                }
            }
            p.Line(1101, y + 75, 1822, y + 75, Steel.A(.24f));
            Zone(key, r);
        }
        p.Type("曲绘反光", 1141, 752, 31, White);
        p.Type("仅映在相邻的玻璃内缘", 1141, 795, 23, Steel);
        p.Toggle(V(1724, 770), _reflect, _reflect ? 1 : 0);
        Zone("reflect", new(1100, 697, 731, 137));
        Button("cancel", new(1100, 852, 274, 144), "取消");
        Button("apply", new(1390, 852, 427, 144), "应用主题", true, 26, 32, _request == null);
    }
    private readonly CoverSample _sleeve = new() { Position = V(99, 117), Scale = Vector2.One * .91f };
    private sealed partial class CoverSample : Node2D
    {
        private CoverArt? _art;
        private Texture2D? _cover;
        private float _breath, _alpha;
        private Color _tint;
        public void Set(CoverArt art, Texture2D? cover, float breath, float alpha, Color tint)
        {
            _art = art; _cover = cover; _breath = breath; _alpha = alpha; _tint = tint;
            QueueRedraw();
        }
        public override void _Draw() => _art?.Sleeve(this, _cover, _breath, _alpha, _tint);
    }
}
