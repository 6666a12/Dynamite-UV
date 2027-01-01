using Godot;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

internal sealed class Slide
{
    public float Value { get; private set; }
    public bool Open { get; private set; }
    public bool Moving => Value != (Open ? 1 : 0);
    private float _start, _t;
    public void Set(bool open, bool instant = false)
    {
        Open = open; _start = Value; _t = 0;
        if (instant) Value = open ? 1 : 0;
    }
    public void Step(float delta, float duration = .32f)
    {
        if (!Moving) return;
        _t += delta;
        float goal = Open ? 1 : 0;
        var time = duration * Math.Max(.26f, Math.Abs(goal - _start));
        Value = _t >= time ? goal : Mix(_start, goal, Smooth(_t / time));
    }
}

// All three drawers share one clock. Reduced motion changes anchors only when
// the old controls have faded out. The body never crosses the screen.
internal sealed class Drawer
{
    private readonly Slide _slide = new();
    private bool _travel;
    public bool Open => _slide.Open;
    public bool Moving => _slide.Moving;
    public float Value => _slide.Value;
    public float Position => _travel ? Value : Value < .5f ? 0 : 1;
    public float Panel => _travel ? Value : 1;
    public float Opacity => _travel ? 1 : Value;
    public float Content => _travel ? 1 : Range(Value, .32f, 1);
    public float LayoutOpacity => _travel ? 1 : Range(Math.Abs(2 * Value - 1), .1f, .88f);
    public float HandleOpacity => .52f + .48f * LayoutOpacity;

    public void Set(bool open, bool instant) => _slide.Set(open, instant);
    public void Step(float dt, UiMotionMode mode, bool holdingHandle)
    {
        _travel = mode == UiMotionMode.Full;
        // Keep the pressed handle under the finger even across a long press.
        if (!holdingHandle) _slide.Step(dt, _travel ? .32f : mode == UiMotionMode.Off ? 0 : .18f);
    }
}

// Pixel scroll state independent of row selection. A gesture interrupts a pending snap.
internal sealed class Rail
{
    public float Offset { get; private set; }
    public float Limit { get; private set; }
    public float Pull { get; private set; }
    private float _speed, _elapsed, _to, _from;
    private bool _moving, _drag;
    public void Reset(float pos, float limit)
    {
        Limit = Math.Max(0, limit); Offset = Math.Clamp(pos, 0, Limit);
        _speed = Pull = 0; _moving = _drag = false;
    }
    public void Halt() { _moving = false; _speed = 0; Pull = 0; }
    public void To(float target, bool instant = false)
    {
        _to = Math.Clamp(target, 0, Limit);
        if (instant) { Reset(_to, Limit); return; }
        _from = Offset; _moving = true; _elapsed = 0; _speed = 0;
    }
    public void Drag(float movement, float frame, bool end, bool canceled, float snap = 0)
    {
        _drag = !end;
        if (canceled) { Halt(); return; }
        if (!end)
        {
            _moving = false;
            var next = Offset - movement;
            Offset = Math.Clamp(next, 0, Limit);
            Pull = Math.Clamp(Pull * .86f + (next - Offset) * .13f, -28, 28);
            _speed = Math.Clamp(.4f * _speed - .6f * movement / Math.Max(.012f, frame), -2440, 2440);
        }
        else if (snap > 0) To(MathF.Round((Offset + .072f * _speed) / snap) * snap);
    }
    public void Tick(float dt, bool animate)
    {
        if (_drag) return;
        Pull = animate ? Pull * Mathf.Exp(-dt * 19) : 0;
        if (_moving)
        {
            _elapsed += dt;
            if (!animate || _elapsed >= .20f) { Offset = _to; _moving = false; }
            else Offset = Mix(_from, _to, Out(_elapsed / .20f));
        }
        else if (Math.Abs(_speed) > .4f)
        {
            _speed *= Mathf.Exp(-dt * 9);
            Offset = Math.Clamp(Offset + _speed * dt, 0, Limit);
            if (Offset <= 0 || Offset >= Limit) _speed = 0;
        }
    }
}
