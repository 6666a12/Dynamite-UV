using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

// Reuses the gameplay notes and effects. Does not invoke the judge or change the global palette.
internal sealed partial class LiveSamples : Control
{
    private readonly NotePaletteSpecimen[] _notes = [new(), new(), new()];
    private readonly float[] _holds = new float[3];
    private const float Cycle = 930, StrikeLine = 535;
    private readonly float[] _initial = [77, 387, 697];
    private float _distance;
    private int _brightness = -1;
    private bool _showFlash;
    internal GameSettings Settings { private get; init; } = null!;
    internal MenuPreferences Preferences { private get; init; } = null!;
    public override void _Ready()
    {
        Size = V(370, 654); ClipContents = true; MouseFilter = MouseFilterEnum.Ignore;
        foreach (var n in _notes) { n.ChildEnteredTree += GameplayHudFeedback.AdaptFlash; AddChild(n); }
        Refresh();
    }
    public void Refresh()
    {
        var palette = Settings.ActiveNotePalette; var light = Settings.NoteBrightnessScale;
        _brightness = Settings.NoteBrightnessPercent;
        _showFlash = Preferences.HitFlash;
        foreach (var n in _notes) foreach (var child in n.GetChildren())
            if (child is GameplayHitBloom bloom) bloom.SelfModulate = _showFlash ? Colors.White : Colors.Transparent;
        _notes[0].Configure(NoteType.Tap, palette.Tap, 224, light);
        _notes[1].Configure(NoteType.HoldHead, palette.Hold, 202, light, true, 204, 127);
        _notes[2].Configure(NoteType.Drag, palette.Drag, 169, light);
        Array.Clear(_holds);
    }
    private void Hit(int i)
    {
        _notes[i].Position = V(185 + (i - 1) * 53, 535);
        _notes[i].Visible = true;
        _notes[i].PlayHit(Settings.ActiveNotePalette, Settings.BurstColorFollowsNote, Settings);
        _holds[i] = .68f;
    }
    public void Test()
    {
        for (int i = 0; i < _notes.Length; i++) { _notes[i].StopHit(); _holds[i] = 0; }
        _distance = StrikeLine - _initial[0];
        Hit(0);
    }
    public void UpdatePreview(float dt, bool animate)
    {
        if (_brightness != Settings.NoteBrightnessPercent || _showFlash != Preferences.HitFlash) Refresh();
        float speed = 361 * (float)Settings.FallSpeedMultiplier;
        float advance = animate ? dt * speed : 0;
        _distance = (_distance + advance) % Cycle;
        for (int i = 0; i < 3; i++)
        {
            var n = _notes[i];
            float y = animate ? (_distance + _initial[i]) % Cycle : i == 0 ? 87 : i == 1 ? 321 : 461;
            if (_holds[i] > 0)
            {
                _holds[i] = Math.Max(0, _holds[i] - dt);
                if (_holds[i] > 0) continue;
                n.StopHit();
            }
            if (animate && y >= StrikeLine && y - advance < StrikeLine)
            {
                Hit(i);
                _holds[i] = Math.Min(_holds[i], 229 / speed);
                continue;
            }
            n.Position = V(185 + (i - 1) * 53, y);
            n.Visible = y <= StrikeLine;
        }
    }
}
