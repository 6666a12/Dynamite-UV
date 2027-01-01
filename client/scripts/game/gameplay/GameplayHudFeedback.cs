using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Judge;
using static DynamiteUniverse.Ui.Ink;

namespace DynamiteUniverse.Ui;

// Leave gameplay plate inputs and the HUD's statistics, storyboard bindings, state
// clocks and progress untouched. Replace the visual surface of the optional rail.
internal sealed partial class GameplayHudFeedback : Node2D
{
    public GameplayMain Stage = null!;
    private Label? _flash, _status, _combo;
    private bool _initialized;
    private int _lastCombo;
    private float _glint, _lastAlpha;
    private string _word = "", _timing = "", _text = "";
    private bool _paused;
    private GameSettings S => GameSession.Settings;
    private MenuPreferences P => MenuRuntime.Current.Pref;
    public override void _Ready()
    {
        var root = GetParent();
        foreach (var child in root.GetNode<Node2D>("TopHud").GetChildren())
        {
            if (child is GameplayHudPlate plate)
            {
                if (plate.Activated == null && P.SimpleHud) plate.Visible = false;
                var label = plate.GetChildren().OfType<Label>().FirstOrDefault();
                label?.AddThemeFontOverride("font", Bold);
            }
            if (P.SimpleHud && child is GameplayBleedBar bar && bar.Material is ShaderMaterial mat)
                mat.Shader = GD.Load<Shader>("res://shaders/ui/straight.gdshader");
        }
        var stage = root.GetNode<Node2D>("StageHud");
        _status = stage.GetNode<Label>("DifficultyLabel");
        var title = stage.GetNode<Label>("SongTitle");
        title.AddThemeFontOverride("font", Bold); title.AddThemeFontSizeOverride("font_size", 30);
        _status.AddThemeFontSizeOverride("font_size", 19);
        _combo = stage.GetNode<Label>("ComboValue");
        _flash = stage.GetNode<Label>("JudgmentFlash");
        _flash.Visible = false;
        var state = root.GetNode<GameplayProgressBar>("SongProgress").GetChildren().OfType<Label>().FirstOrDefault();
        if (state != null)
        {
            state.Position = V(1740, 1000); state.Size = V(100, 32);
            state.AddThemeFontOverride("font", Bold); state.AddThemeFontSizeOverride("font_size", 20);
        }
    }
    public static void AdaptFlash(Node node)
    {
        if (node is GameplayHitBloom bloom && !MenuRuntime.Current.Pref.HitFlash)
            bloom.SelfModulate = Colors.Transparent;
    }
    private void RememberDifficulty()
    {
        if (Video.VideoCaptureInvocation.IsDedicatedBuild || GameSession.CurrentSelection is not { } selection) return;
        var id = selection.Pack.LibraryId;
        if (P.Played.GetValueOrDefault(id) == selection.Diff.ChartId && P.LastDifficulty == selection.Diff.Display) return;
        P.Played[id] = selection.Diff.ChartId; P.LastDifficulty = selection.Diff.Display;
        P.Save();
    }
    public override void _Process(double delta)
    {
        if (!_initialized && Stage.PlayingStage)
        {
            _initialized = true;
            RememberDifficulty();
            if (_status != null && !Stage.Demonstration)
            {
                string mode = S.GameplayMode == GameplayMode.Hardcore ? "Hardcore" : "Standard";
                _status.Text += "   /   " + mode + (S.BleedEffective ? " · BLEED" : "") + (S.MirrorEnabled ? " · Mirror" : "");
            }
        }
        if (Stage.FrozenStage) { _paused = true; return; }
        if (_paused) { _paused = false; QueueRedraw(); }
        float a = _flash?.Modulate.A ?? 0;
        if (a > 0 && _text != _flash!.Text)
        {
            _text = _flash.Text; int split = _text.IndexOf('\n');
            _word = split < 0 ? _text : _text[..split];
            _timing = split < 0 ? "" : _text[(split + 1)..];
        }
        int count = Stage.ActiveCombo;
        bool hit = _lastCombo < count && ((_lastCombo < 100 && count >= 100) || (_lastCombo < 500 && count >= 500) ||
            (_lastCombo < 1000 && count >= 1000) || (_lastCombo < 2000 && count >= 2000) || (_lastCombo < 5000 && count >= 5000));
        _lastCombo = count;
        if (hit && S.MotionMode != UiMotionMode.Off) _glint = 1;
        if (_glint > 0 || a > 0 || _lastAlpha > 0)
        {
            if (_glint > 0)
            {
                _glint = Math.Max(0, _glint - (float)delta / .43f);
                if (_combo != null)
                {
                    float u = S.MotionMode == UiMotionMode.Full ? _glint : _glint * .4f;
                    _combo.AddThemeColorOverride("font_color", UiFonts.Text.Lerp(Colors.White, u));
                    _combo.AddThemeConstantOverride("outline_size", Mathf.CeilToInt(8 * u));
                    _combo.AddThemeColorOverride("font_outline_color", Cyan.A(.23f * u));
                }
            }
            _lastAlpha = a; QueueRedraw();
        }
    }
    public override void _Draw()
    {
        var p = new Paint(this);
        if (_lastAlpha > 0)
        {
            var c = _word switch { "PERFECT" => Cyan, "GREAT" => Gold, "GOOD" => new Color("87ffc4"), _ => Warning };
            float alpha = S.MotionMode == UiMotionMode.Off ? 1 : _lastAlpha;
            p.Type(_word, 960, 677, 49, Navy.A(alpha * .85f), 425, Display, .5f, .16f);
            p.Type(_word, 960, 674, 49, c.A(alpha), 425, Display, .5f, .16f);
            p.Type(_timing, 960, 724, 22, White.A(alpha), 335, align: .5f);
        }
        if (_glint > 0)
        {
            var tint = Cyan.A(_glint * (S.MotionMode == UiMotionMode.Full ? 1 : .34f));
            for (int i = 0; i < 6; i++) p.Beam(V(882 + i * 4, 967), V(1038 - i * 4, 967), tint.A(.026f), 23 + i * 4);
            for (int sign = -1; sign < 2; sign += 2)
            {
                float mid = 960 + sign * (114 + 21 * (1 - _glint));
                p.Beam(V(mid - 5, 954), V(mid + 5, 938), tint, 3);
            }
        }
    }
}
