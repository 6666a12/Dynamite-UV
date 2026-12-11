using Godot;
using DynamiteUniverse.Game;

namespace DynamiteUniverse.Ui;

/// <summary>A fixed header hatch with a small travelling light packet. It overlays the
/// header artwork without changing layout, input or authored text.</summary>
internal sealed partial class MenuHeaderFlow : Control
{
    private const double LoopSeconds = 4d;
    private readonly ShaderMaterial _material = new();
    private readonly float[] _quietStrength = new float[3];
    private readonly Vector4[] _quietAreas = new Vector4[3];
    private bool _pageActive = true;
    private bool _animating;
    private UiMotionMode? _appliedMotionMode;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        AddToGroup("menu_header_flow");
        Material = _material;
        _material.Shader = GD.Load<Shader>("res://shaders/menu_header_flow.gdshader");
        _material.SetShaderParameter("extent", new Vector2(UiLayout.DesignSize.X, Mathf.Max(1f, Size.Y)));
        _material.SetShaderParameter("phase_time", (float)(Godot.Time.GetTicksMsec() / 1000d % LoopSeconds));
        _material.SetShaderParameter("quiet_strength", new Vector3(
            _quietStrength[0], _quietStrength[1], _quietStrength[2]));
        for (var i = 0; i < _quietAreas.Length; i++)
            _material.SetShaderParameter($"quiet{i}", _quietAreas[i]);
        GetWindow().FocusExited += RefreshMotion;
        GetWindow().FocusEntered += RefreshMotion;
        VisibilityChanged += RefreshMotion;
        RefreshMotion();
    }

    public override void _ExitTree()
    {
        GetWindow().FocusExited -= RefreshMotion;
        GetWindow().FocusEntered -= RefreshMotion;
    }

    /// <summary>Protect titles or controls from the travelling highlight.</summary>
    internal void Protect(Rect2 rect, float strength = 0.9f)
    {
        for (var i = 0; i < _quietStrength.Length; i++)
        {
            if (_quietStrength[i] > 0f) continue;
            _quietAreas[i] = new Vector4(
                rect.GetCenter().X, rect.GetCenter().Y,
                Mathf.Max(1f, rect.Size.X * .5f), Mathf.Max(1f, rect.Size.Y * .5f));
            _quietStrength[i] = Mathf.Clamp(strength, 0f, 1f);
            if (_material.Shader is null) return;
            _material.SetShaderParameter($"quiet{i}", _quietAreas[i]);
            _material.SetShaderParameter("quiet_strength", new Vector3(
                _quietStrength[0], _quietStrength[1], _quietStrength[2]));
            return;
        }
    }

    internal void SetPageActive(bool active)
    {
        _pageActive = active;
        RefreshMotion();
    }

    public override void _Process(double delta)
    {
        RefreshMotion();
        if (_animating)
            _material.SetShaderParameter("phase_time", (float)(Godot.Time.GetTicksMsec() / 1000d % LoopSeconds));
    }

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), Colors.White);

    internal static void RefreshAll(SceneTree tree)
    {
        foreach (var node in tree.GetNodesInGroup("menu_header_flow"))
            if (node is MenuHeaderFlow flow) flow.RefreshMotion();
    }

    private void RefreshMotion()
    {
        if (!IsInsideTree()) return;
        var next = GameSession.Settings.MotionMode;
        if (_appliedMotionMode != next)
        {
            _appliedMotionMode = next;
            _material.SetShaderParameter("flowing", next == UiMotionMode.Full);
        }
        var animate = IsVisibleInTree() && GetWindow().HasFocus() && _pageActive &&
            next == UiMotionMode.Full && !Engine.IsEditorHint();
        if (_animating == animate) return;
        _animating = animate;
        SetProcess(_animating);
    }
}
