using DynamiteUniverse.Game;
using static DynamiteUniverse.Ui.Ink;

namespace DynamiteUniverse.Ui;

// Only the two strings fade. Neither the score lookup nor START can consume
// the outgoing chart. Multiple taps replace the destination of the same fade.
internal sealed class DifficultyReadout
{
    private readonly record struct Label(string Name, string Charter);
    private Label _previous, _next;
    private float _start, _split, _from, _to;
    private const float Exit = .08f, Enter = .12f;

    internal static string ChartName(ChartDiff d) => d.Display.ToUpperInvariant() + "   " + (d.Level?.ToString() ?? "—");

    internal void Set(ChartDiff? chart, float now, bool full, bool changedSong)
    {
        var next = chart == null ? default : new Label(ChartName(chart), "谱师    " + chart.CharterDisplay);
        var (seen, opacity) = At(now);
        _next = next;
        if (!full || chart == null || changedSong)
        {
            _start = _split = now;
            _to = full ? 0 : 1;
            return;
        }
        if (next == seen)
        {
            // Reversing before the first label has vanished must not flash it.
            _split = now;
            _to = opacity;
            return;
        }
        if (now < _split) return;
        _previous = seen; _from = opacity; _to = 0;
        _start = now; _split = now + Exit * opacity;
    }

    private (Label, float) At(float now) => now < _split
        ? (_previous, _from * (1 - Range(now, _start, _split)))
        : (_next, Mix(_to, 1, Range(now - _split, 0, Enter)));

    internal void Draw(Paint p, float now)
    {
        var (label, opacity) = At(now);
        p.Type(label.Name, 562, 961, 25, Violet.A(opacity), 294, Display);
        p.Type(label.Charter, 563, 1016, 23, Steel.A(opacity), 290);
    }
}
