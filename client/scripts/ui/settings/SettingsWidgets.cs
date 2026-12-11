using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;

namespace DynamiteUniverse.Ui;


// ---- 设计稿专用控件 ----

/// <summary>状态文本与小型轨道共用正式动画进度，值立即生效。</summary>
internal partial class SettingsToggle : Control
{
    public required Color Accent { get; init; }
    public required Func<UiMotionProfile> MotionProfileProvider { private get; init; }

    private bool _on;
    private float _knob;
    private Tween? _tween;

    [Signal]
    public delegate void PressedEventHandler();

    public override void _Ready() =>
        MouseDefaultCursorShape = CursorShape.PointingHand;

    public void SetOn(bool on, bool animate)
    {
        if (_on == on)
            return;
        _on = on;
        _tween?.Kill();
        _tween = null;
        var motion = MotionProfile;
        if (!animate || !motion.IsAnimated)
        {
            _knob = on ? 1f : 0f;
            QueueRedraw();
            return;
        }

        _tween = CreateTween();
        _tween.TweenMethod(Callable.From<float>(value =>
            {
                _knob = value;
                QueueRedraw();
            }), _knob, on ? 1f : 0f, motion.ValueDuration)
            .SetTrans(Tween.TransitionType.Linear);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } or
            InputEventScreenTouch { Pressed: true })
        {
            SetOn(!_on, animate: true);
            EmitSignal(SignalName.Pressed);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        DrawColoredPolygon(UiGeometry.CutCorners(Size, 7), _on ? new Color("244550") : MenuStyle.Idle);
        var font = UiFonts.TechBold;
        DrawString(font, new(16, MenuStyle.Baseline(font,22,Size.Y)), _on ? "ON" : "OFF", HorizontalAlignment.Left,76,22,_on ? Accent : MenuStyle.Secondary);
        var track = new Rect2(Size.X-81, Size.Y/2-14, 64,28);
        DrawRect(track,new Color("0d1925"));
        DrawRect(new Rect2(track.Position.X+3+_knob*31,track.Position.Y+3,27,22),_on ? Accent : MenuStyle.Secondary);

    }

    private UiMotionProfile MotionProfile => MotionProfileProvider();
}

/// <summary>480×6 轨 + 36px 切角手柄；点按/拖动直接改值（按 5 取整）。</summary>
internal partial class SettingsSlider : Control
{
    internal const float TrackWidth = 480f, TrackHandle = 36f;
    internal const int VolumeStepPercent = 5;

    private int _value;
    private bool _dragging;

    [Signal]
    public delegate void ChangedEventHandler(int value);

    public required Color Accent { get; init; }

    /// <summary>滑块两端对应的实际数值（默认 0–100，即音量百分比）。</summary>
    public int Min { get; set; }

    public int Max { get; set; } = 100;

    public void SetValue(int value)
    {
        if (_value == value)
            return;
        _value = value;
        QueueRedraw();
    }

    public override void _Ready() =>
        MouseDefaultCursorShape = CursorShape.PointingHand;

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _dragging = button.Pressed;
                if (button.Pressed)
                    ApplyAt(button.Position.X);
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _dragging:
                ApplyAt(motion.Position.X);
                AcceptEvent();
                break;
            case InputEventScreenTouch touch:
                _dragging = touch.Pressed;
                if (touch.Pressed)
                    ApplyAt(touch.Position.X);
                AcceptEvent();
                break;
            case InputEventScreenDrag drag:
                ApplyAt(drag.Position.X);
                AcceptEvent();
                break;
        }
    }

    private float Ratio => Max > Min ? (_value - Min) / (float)(Max - Min) : 0f;

    private void ApplyAt(float localX)
    {
        var ratio = Mathf.Clamp((localX - TrackHandle * 0.5f) / TrackWidth, 0f, 1f);
        var raw = Min + Mathf.RoundToInt(ratio * (Max - Min));
        var stepped = Mathf.RoundToInt((float)raw / VolumeStepPercent) * VolumeStepPercent;
        var value = Mathf.Clamp(stepped, Min, Max);
        if (value == _value)
            return;
        _value = value;
        QueueRedraw();
        EmitSignal(SignalName.Changed, value);
    }

    public override void _Draw()
    {
        var trackLeft = TrackHandle * 0.5f;
        var centerY = Size.Y * 0.5f;
        DrawRect(new Rect2(trackLeft, centerY - 3f, TrackWidth, 6f),
            new Color(MenuStyle.Text, 0.14f));
        var fill = TrackWidth * Ratio;
        DrawRect(new Rect2(trackLeft, centerY - 3f, fill, 6f), Accent);
        var handle = UiGeometry.CutCorners(
            trackLeft + fill - TrackHandle * 0.5f, centerY - TrackHandle * 0.5f,
            TrackHandle, TrackHandle, 12f);
        DrawColoredPolygon(handle, MenuStyle.Secondary);
    }
}

/// <summary>168×72 分段选择（FULL / REDUCED / OFF）。</summary>
internal partial class SettingsSegments : Control
{
    private const float SegmentGap = 9f;
    public required Color Accent { get; init; }
    public float CellWidth { get; init; } = 162f;

    private string[] _labels = [];
    private int _selected;
    private int _hover = -1;

    [Signal]
    public delegate void ChosenEventHandler(int index);

    public void Configure(string[] labels, int selected)
    {
        _labels = labels;
        _selected = selected;
        QueueRedraw();
    }

    public void SetSelected(int selected)
    {
        if (_selected == selected)
            return;
        _selected = selected;
        QueueRedraw();
    }

    public override void _Ready()
    {
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseExited += () =>
        {
            if (_hover < 0)
                return;
            _hover = -1;
            QueueRedraw();
        };
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion motion)
        {
            var index = IndexAt(motion.Position.X);
            if (index != _hover)
            {
                _hover = index;
                QueueRedraw();
            }
            return;
        }

        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button)
        {
            EmitSignal(SignalName.Chosen, IndexAt(button.Position.X));
            AcceptEvent();
        }
        else if (e is InputEventScreenTouch { Pressed: true } touch)
        {
            EmitSignal(SignalName.Chosen, IndexAt(touch.Position.X));
            AcceptEvent();
        }
    }

    private int IndexAt(float x) =>
        Mathf.Clamp((int)(x / (CellWidth + SegmentGap)), 0, _labels.Length - 1);

    public override void _Draw()
    {
        for (var i = 0; i < _labels.Length; i++)
        {
            var origin = new Vector2(i * (CellWidth + SegmentGap), 0f);
            var points = UiGeometry.CutCorners(origin.X, origin.Y, CellWidth, Size.Y, 7f);

            var selected = i == _selected;
            DrawColoredPolygon(points, selected || i == _hover ? MenuStyle.Active : MenuStyle.Idle);
            if(selected) DrawRect(new Rect2(origin.X+2,10,3,Size.Y-20),Accent);
            var font = _labels[i].Any(ch => ch > 127) ? UiFonts.Cjk : UiFonts.TechBold;
            DrawString(font, origin + new Vector2(0f, MenuStyle.Baseline(font,23,Size.Y)), _labels[i],
                HorizontalAlignment.Center, CellWidth, 23, selected ? MenuStyle.Text : MenuStyle.Secondary);
        }
    }
}

/// <summary>样式稿的无边框文字动作（RESET DEFAULTS）。</summary>
internal partial class FlatTextButton : Control
{
    private bool _hover;

    [Signal]
    public delegate void PressedEventHandler();

    public required Color Accent { get; init; }
    public string Text { get; set; } = "";

    public override void _Ready()
    {
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () =>
        {
            _hover = true;
            QueueRedraw();
        };
        MouseExited += () =>
        {
            _hover = false;
            QueueRedraw();
        };
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } or
            InputEventScreenTouch { Pressed: true })
        {
            EmitSignal(SignalName.Pressed);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        if (_hover) DrawColoredPolygon(UiGeometry.CutCorners(Size, 6),MenuStyle.Idle);
        DrawString(UiFonts.Cjk, new Vector2(3f, MenuStyle.Baseline(UiFonts.Cjk, 20, Size.Y)), Text,
            HorizontalAlignment.Left, Size.X-4, 20, _hover ? Accent : MenuStyle.Muted);
    }
}
