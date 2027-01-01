using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Game;
using static DynamiteUniverse.Ui.Ink;

namespace DynamiteUniverse.Ui;

internal sealed partial class SpecimenBoard : Node2D
{
    internal GameSettings Settings { private get; init; } = null!;
    private readonly NotePaletteSpecimen[] _views = new NotePaletteSpecimen[12];
    private static readonly NoteType[] Types = [NoteType.Tap, NoteType.ExTap, NoteType.Drag, NoteType.HoldHead, NoteType.MixerHead, NoteType.Mine];
    public override void _Ready()
    {
        for (int i = 0; i < _views.Length; i++)
        {
            var item = _views[i] = new NotePaletteSpecimen();
            item.ChildEnteredTree += GameplayHudFeedback.AdaptFlash;
            AddChild(item);
        }
    }
    internal void Configure(PaletteState s, bool observing, int compare)
    {
        int current = s.Channel;
        float bright = Settings.NoteBrightnessScale;
        for (int i = 0; i < 12; i++)
        {
            var n = _views[i];
            n.StopHit();
            n.Visible = !observing || i < 8;
            if (!n.Visible) continue;
            int ch = observing ? (i == 7 ? compare : current) : i / 2;
            bool baseline = i % 2 == 0 && (!observing || i < 6);
            var palette = baseline ? s.Original : s.Shown;
            var color = palette.Get((NoteColorChannel)ch);
            float size = observing ? (i < 6 ? 322 : 228) : 143;
            if (observing) n.Position = i < 6 ? V(343 + (i % 2) * 519, 305 + 276 * (i / 2)) : V(i == 6 ? 1360 : 1618, 514);
            else n.Position = V(195 + (ch % 3) * 335 + 163 * (i % 2), 373 + 218 * (ch / 3));
            if (ch == 3) n.Position += V(0, 37);
            n.Configure(Types[ch], color, size, bright, ch == 3, size, 78);
        }
    }
    public void Test(PaletteState s)
    {
        int i = 2 * s.Channel;
        _views[i].PlayHit(s.Original, s.Draft.Original.BurstFollowsNote, Settings);
        _views[i + 1].PlayHit(s.Shown, s.Draft.Current.BurstFollowsNote, Settings);
    }
}
