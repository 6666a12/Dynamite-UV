using DynamiteUniverse.Game;
using Godot;
namespace DynamiteUniverse.Ui;

// Import and export only the explicit, local visual fields of the DU42C / DU42G format.
// Neither the profile file nor the library/settings objects are serialized into a code.
internal sealed record SharePayload(string[] Hex, bool Follow, int[]? Values)
{
    internal static readonly int[] Trails = [0, 200, 300, 450];
    private static readonly (int min, int max, int step)[] Bounds = [
        (1,20,1),(80,140,5),(0,2,1),(60,150,5),(0,1,1),
        (0,3,1),(0,1,1),(0,1,1),(0,1,1),(0,100,5)
    ];
    private static int Bit(bool value) => value ? 1 : 0;
    public static SharePayload From(PaletteLibrarySnapshot state)
        => new(state.Slots[state.ActiveIndex].Colors.ToArray(), state.BurstFollowsNote, null);
    public static SharePayload From(GameSettings s, MenuPreferences p, bool gameplay)
    {
        return new(Enum.GetValues<NoteColorChannel>().Select(ch => NotePalette.ToHex(s.ActiveNotePalette.Get(ch))).ToArray(),
            s.BurstColorFollowsNote, gameplay ? [
                s.FallSpeedLevel,s.NoteBrightnessPercent,(int)s.HitEffectLevel,s.FlashIntensityPercent,
                Bit(p.HitFlash),Array.IndexOf(Trails,s.HitResidualMs),Bit(s.JudgeTextEnabled),Bit(p.TimingFeedback),
                Bit(p.SimpleHud),s.BackgroundDimPercent
            ] : null);
    }
    public string Encode() => (Values == null ? "DU42C-" : "DU42G-") + string.Join("-", Hex) + "-" + Bit(Follow) +
        (Values == null ? "" : "-" + string.Join("-", Values));
    public static SharePayload? Parse(string input, bool gameplay)
    {
        if (input.Length > 256) return null;
        var items = input.Trim().Split('-');
        if (items.Length != (gameplay ? 18 : 8) || items[0] != (gameplay ? "DU42G" : "DU42C")) return null;
        var hex = new string[6];
        for (int i = 0; i < 6; i++)
        {
            var color = items[i + 1];
            if (color.Length != 6 || !color.All(char.IsAsciiHexDigit)) return null;
            hex[i] = color.ToUpperInvariant();
        }
        static int Value(string s) => s.Length is >= 1 and <= 3 && s.All(char.IsAsciiDigit) ? int.Parse(s) : -1;
        int follow = Value(items[7]);
        if (follow is < 0 or > 1) return null;
        if (!gameplay) return new(hex, follow == 1, null);
        var options = new int[10];
        for (int j = 0; j < options.Length; j++)
        {
            var (min, max, step) = Bounds[j]; var num = Value(items[j + 8]);
            if (num < min || num > max || num % step != 0) return null;
            options[j] = num;
        }
        return new(hex, follow == 1, options);
    }
    internal void IntoDraft(NotePaletteDraft draft)
    {
        draft.BeginGesture();
        for (int i = 0; i < 6; i++) draft.SetColor(i, Hex[i]);
        draft.SetBurst(Follow); draft.EndGesture();
    }
    private void Write(GameSettings settings, MenuPreferences p)
    {
        for (int i = 0; i < 6; i++) settings.ActiveNotePalette.Set((NoteColorChannel)i, Color.FromHtml("#" + Hex[i]));
        settings.BurstColorFollowsNote = Follow;
        if (Values is not { } v) return;
        settings.FallSpeedLevel = v[0]; settings.NoteBrightnessPercent = v[1];
        settings.HitEffectLevel = (HitEffectLevel)v[2]; settings.FlashIntensityPercent = v[3];
        p.HitFlash = v[4] == 1; settings.HitResidualMs = Trails[v[5]];
        settings.JudgeTextEnabled = v[6] == 1; p.TimingFeedback = v[7] == 1;
        p.SimpleHud = v[8] == 1; settings.BackgroundDimPercent = v[9];
    }
    public bool Apply(GameSettings settings, MenuPreferences p)
    {
        var before = From(settings, p, Values != null);
        Write(settings, p);
        if (Values != null && !p.Save()) { before.Write(settings, p); return false; }
        if (settings.TrySave()) return true;
        before.Write(settings, p);
        if (Values != null) p.Save();
        return false;
    }
}

internal static class PaletteAdapter
{
    public static PaletteLibrarySnapshot Snapshot(GameSettings s) => new(
        s.NotePalettes.Select(p => new PaletteSlotSnapshot(p.Name, p.IsEmpty,
            Enum.GetValues<NoteColorChannel>().Select(ch => NotePalette.ToHex(p.Get(ch))).ToArray())).ToArray(),
        s.ActiveNotePaletteIndex, s.BurstColorFollowsNote);
    public static NotePalette Convert(PaletteSlotSnapshot slot)
    {
        var p = NotePalette.CreateFactory(slot.Name);
        p.IsEmpty = slot.IsEmpty;
        for (int i = 0; i < 6; i++) p.Set((NoteColorChannel)i, Color.FromHtml("#" + slot.Colors[i]));
        return p;
    }
    private static void Restore(GameSettings s, PaletteLibrarySnapshot data)
    {
        s.RestoreNotePaletteState(data.Slots.Select(Convert).ToList(), data.ActiveIndex);
        s.BurstColorFollowsNote = data.BurstFollowsNote;
    }
    public static bool Apply(GameSettings s, NotePaletteDraft draft)
    {
        var original = Snapshot(s);
        Restore(s, draft.Current);
        if (s.TrySave()) { draft.AcceptApplied(); return true; }
        Restore(s, original); return false;
    }
}
