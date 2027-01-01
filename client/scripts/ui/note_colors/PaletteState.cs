using Godot;
using DynamiteUniverse.Game;
namespace DynamiteUniverse.Ui;

// Exactly one draft per visit. Saved values, the entry snapshot and undo history are independent.
internal sealed class PaletteState
{
    public NotePaletteDraft Draft { get; }
    private readonly List<string> _recent;
    private readonly GameSettings _settings;
    public int Channel { get; private set; }
    public bool Comparing { get; private set; }
    public int Active => Draft.Current.ActiveIndex;
    public PaletteSlotSnapshot Slot => Draft.Current.Slots[Active];
    public string Hex => Slot.Colors[Channel];
    public NotePalette Shown { get; private set; } = null!;
    public NotePalette Original { get; private set; } = null!;
    public int Nearest { get; private set; }
    public float Hue { get; private set; }
    public IReadOnlyList<string> Recent => _recent;
    public Color Selected => Shown.Get((NoteColorChannel)Channel);
    private string? _gesture;
    private float _lastHue;
    internal PaletteState(GameSettings settings, List<string> recent)
    {
        _settings = settings; _recent = recent;
        Draft = new(PaletteAdapter.Snapshot(settings), NotePalette.FactoryColors.Select(NotePalette.ToHex).ToArray());
        Refresh();
    }
    public void Refresh(bool syncHue = true)
    {
        var entry = Draft.Original;
        var prior = entry.Slots[Active].IsEmpty ? entry.Slots[entry.ActiveIndex] : entry.Slots[Active];
        Original = PaletteAdapter.Convert(prior);
        Shown = Comparing ? Original : PaletteAdapter.Convert(Slot);
        if (syncHue && Selected.S > 0 && Selected.V > 0) Hue = Selected.H;
        Nearest = Enumerable.Range(0, 6).Where(i => i != Channel)
            .MinBy(i => NotePaletteMetrics.DeltaE(Selected, Shown.Get((NoteColorChannel)i)));
    }
    public void Select(int channel) { Channel = channel; Refresh(); }
    public void Compare(bool held) { Comparing = held; Refresh(false); }
    public void Begin()
    {
        if (_gesture != null) return;
        _gesture = Hex; _lastHue = Hue; Draft.BeginGesture();
    }
    public void Pick(bool strip, float x, float y)
    {
        if (_gesture == null) return;
        x = Math.Clamp(x, 0, 1); y = Math.Clamp(y, 0, 1);
        if (strip) Hue = x;
        var col = strip ? Color.FromHsv(Hue, Selected.S, Selected.V) : Color.FromHsv(Hue, x, 1 - y);
        Draft.SetColor(Channel, NotePalette.ToHex(col));
        Refresh(false);
    }
    public void End(bool cancel)
    {
        if (_gesture == null) return;
        if (cancel) { Draft.SetColor(Channel, _gesture); Hue = _lastHue; Refresh(false); }
        if (Draft.EndGesture()) Remember();
        _gesture = null;
    }
    private void Remember()
    {
        _recent.Remove(Hex); _recent.Insert(0, Hex);
        if (_recent.Count > 5) _recent.RemoveAt(5);
    }
    public void Set(string hex)
    {
        if (Draft.SetColor(Channel, hex)) { Remember(); Refresh(); }
    }
    public bool Apply() => PaletteAdapter.Apply(_settings, Draft);
}
