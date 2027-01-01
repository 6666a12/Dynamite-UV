using Godot;

namespace DynamiteUniverse.Ui;

// With mouse emulation disabled for gameplay, Godot 4.7 handles real taps on
// buttons but its text fields only start editing on mouse or keyboard focus.
internal sealed partial class TextFieldTouch : Node
{
    private int? _finger;
    private Vector2 _start;
    private Control _field = null!;

    internal static void Attach(LineEdit field)
    {
        field.VirtualKeyboardEnabled = field.VirtualKeyboardShowOnFocus = true;
        if (field.Secret) field.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Password;
        field.AddChild(new TextFieldTouch());
    }

    internal static void Attach(TextEdit field)
    {
        field.VirtualKeyboardEnabled = field.VirtualKeyboardShowOnFocus = true;
        field.AddChild(new TextFieldTouch());
    }

    public override void _Ready()
    {
        _field = (Control)GetParent();
        _field.GuiInput += Handle;
        _field.VisibilityChanged += Cancel;
    }

    public override void _ExitTree()
    {
        _field.GuiInput -= Handle;
        _field.VisibilityChanged -= Cancel;
    }

    private void Cancel() => _finger = null;

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut || what == NotificationApplicationPaused)
            Cancel();
    }

    private bool Inside(Vector2 point) => new Rect2(Vector2.Zero, _field.Size).HasPoint(point)
        && point.DistanceTo(_start) <= Math.Max(14, MenuFrame.TargetSize(_field) * .14f);

    private void Handle(InputEvent input)
    {
        if (TransitionDirector.IsBusy) { Cancel(); return; }
        if (input is InputEventScreenDrag drag && drag.Index == _finger && !Inside(drag.Position)) Cancel();
        if (input is not InputEventScreenTouch touch) return;
        if (touch.Pressed && !touch.Canceled)
        {
            if (_finger != null) return;
            _finger = touch.Index;
            _start = touch.Position;
            return;
        }
        if (touch.Index != _finger) return;
        Cancel();
        if (touch.Canceled || !Inside(touch.Position)) return;
        switch (_field)
        {
            case LineEdit { Editable: true } line:
                line.GrabFocus();
                if (!line.IsEditing()) line.Edit();
                break;
            case TextEdit { Editable: true } text:
                var pos = text.GetLineColumnAtPos((Vector2I)touch.Position);
                if (pos.Y >= 0 && pos.X >= 0)
                {
                    text.SetCaretLine(pos.Y);
                    text.SetCaretColumn(pos.X);
                }
                text.GrabFocus();
                break;
        }
    }
}
