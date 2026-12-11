using Godot;
using DynamiteUniverse.Game;

namespace DynamiteUniverse.Ui;

/// <summary>A six-line store and a long library use the same display and input projection. The
/// real ScrollContainer/VBox stay in the original GUI tree: one GPU canvas copy, no image
/// readback, no per-row viewports, and native keyboard focus, scrolling and accessibility.</summary>
internal sealed partial class CatalogueDrum : Control
{
    private const float Slop = 12f;
    private const int MouseOwner = -1, NoOwner = -2;
    private readonly ShaderMaterial _ink = new();
    // One GPU copy for this visible deck, not for each row. On Mobile the partial-copy path
    // can use the unsized/untranslated design rect against a scaled render target: short panes
    // then sample an uninitialised black band. Viewport mode is independent of backend pixel
    // coordinates, content-scale letterboxing, resize and inherited entrance transforms.
    private readonly BackBufferCopy _copy = new() { CopyMode = BackBufferCopy.CopyModeEnum.Viewport };
    private readonly ColorRect _projection = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly CatalogueStretch _stretch = new();
    private readonly CatalogueGap[] _gaps = new CatalogueGap[CatalogueStretch.GapLimit];
    private readonly Vector2[] _shaderGaps = new Vector2[CatalogueStretch.GapLimit];
    private Vector3 _stretchSettings;
    private SongListViewport _wheel = null!;
    private ScrollContainer _list = null!;
    private Control? _pressedCard, _waveCard;
    private int _pointer = NoOwner, _startOffset;
    private float _width = -1, _age = 8f, _olderAge = 8f, _sign, _olderSign;
    private Vector2 _down, _downMaterial, _origin, _olderOrigin;
    private Vector4 _protectedCover;
    private bool _moved, _replaying;
    internal Func<bool>? CanInteract { get; set; }
    internal event Action? ProjectionChanged;
    internal event Action? ManualScrollStarted;
    private static UiMotionMode Mode => MenuContactFeedback.Mode;
    private static float StretchLimit => GameSession.Settings.MotionMode switch
    {
        UiMotionMode.Full => 56f, UiMotionMode.Reduced => 18f, _ => 0f,
    };
    private CatalogueProjection Lens => new(Size.Y);
    private float MaximumScroll
    {
        get { var bar = _list.GetVScrollBar(); return Mathf.Max(0, (float)(bar.MaxValue - bar.Page)); }
    }
    private bool AtEdge(float direction) => direction < 0 ? _list.ScrollVertical == 0 : _list.ScrollVertical >= MaximumScroll - .5f;

    public static CatalogueDrum Attach(ScrollContainer list)
    {
        var node = new CatalogueDrum { Name = "CatalogueDrum", _list = list,
            MouseFilter = MouseFilterEnum.Stop, MouseForcePassScrollEvents = false,
            FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.Arrow };
        list.AddSibling(node); // display over this list only, not overlays or later siblings
        return node;
    }

    public override void _Ready()
    {
        _wheel = new SongListViewport(_list, () => GameSession.Settings.MotionMode == UiMotionMode.Off ? 0d : ScrollInertia.TauSeconds);
        _ink.Shader = GD.Load<Shader>("res://shaders/catalogue_drum.gdshader");
        AddChild(_copy); _projection.Material = _ink; AddChild(_projection);
        _list.ItemRectChanged += SyncLayout;
        _list.VisibilityChanged += SyncLayout;
        _list.GetVScrollBar().VisibilityChanged += SyncLayout;
        _list.GetVScrollBar().ItemRectChanged += SyncLayout;
        _list.GetVScrollBar().ValueChanged += OnScroll;
        GetWindow().FocusExited += Cancel;
        SyncLayout(); SetProcess(false);
    }

    internal void StopScrollInertia() => _wheel.StopInertia();

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_list))
        {
            _list.ItemRectChanged -= SyncLayout; _list.VisibilityChanged -= SyncLayout;
            var b = _list.GetVScrollBar(); b.VisibilityChanged -= SyncLayout;
            b.ItemRectChanged -= SyncLayout; b.ValueChanged -= OnScroll;
        }
        GetWindow().FocusExited -= Cancel;
    }

    private void SyncLayout()
    {
        Position = _list.Position; Size = _list.Size; Visible = _list.Visible;
        _width = _list.GetVScrollBar().Visible ? Mathf.Clamp(_list.GetVScrollBar().Position.X, 0f, Size.X) : Size.X;
        // The native scrollbar lane is outside both the output and the input proxy.
        _copy.Rect = new Rect2(Vector2.Zero, new Vector2(_width, Size.Y));
        _projection.Size = new(_width, Size.Y);
        _ink.SetShaderParameter("pane", _projection.Size);
        _ink.SetShaderParameter("ink_width", _width);
        _ink.SetShaderParameter("lens", new Vector3(Lens.Radius, Lens.Eye, Lens.HalfArc));
        if (!IsVisibleInTree()) Cancel();
        else if (_stretch.Active) UpdateStretch();
    }

    private void OnScroll(double _)
    {
        if (_stretch.Active && !AtEdge(_stretch.Pull))
        {
            _stretch.Reset(); UpdateStretch();
        }
        if (_waveCard is not null) UpdateWave();
    }
    private void Cancel()
    {
        _pointer = NoOwner; _pressedCard = _waveCard = null; _age = _olderAge = 8; _sign = _olderSign = 0;
        _wheel.StopInertia(); _stretch.Reset(); UpdateStretch(); UpdateWave(); SetProcess(false);
    }

    private int ReadGaps(bool fromBottom, out bool changed)
    {
        changed = false;
        VBoxContainer? rows = null;
        for (int i = 0; i < _list.GetChildCount(); i++)
            if (_list.GetChild(i) is VBoxContainer box && box.Visible) { rows = box; break; }
        if (rows is null) return 0;

        int total = rows.GetChildCount(), count = 0;
        float previousEnd = 0f;
        bool haveRow = false;
        for (int step = 0; step < total && count < _gaps.Length; step++)
        {
            int i = fromBottom ? total - 1 - step : step;
            if (rows.GetChild(i) is not Control { Visible: true } row || row.Size.Y <= 0f) continue;
            float top = rows.Position.Y + row.Position.Y, bottom = top + row.Size.Y;
            float start = fromBottom ? Size.Y - bottom : top;
            float end = fromBottom ? Size.Y - top : bottom;
            if (haveRow && start > previousEnd && previousEnd < Size.Y && start > 0f)
            {
                var a = Mathf.Max(0f, previousEnd); var b = Mathf.Min(Size.Y, start);
                if (b > a)
                {
                    _gaps[count] = new(a, b);
                    var range = new Vector2(a, b);
                    changed |= _shaderGaps[count] != range;
                    _shaderGaps[count++] = range;
                }
            }
            if (start >= Size.Y) break;
            previousEnd = end; haveRow = true;
        }
        return count;
    }

    private void UpdateStretch()
    {
        bool fromBottom = _stretch.Pull > 0, changed = false;
        int count = _stretch.Active ? ReadGaps(fromBottom, out changed) : 0;
        var settings = count == 0 ? Vector3.Zero : new Vector3(fromBottom ? 1 : -1, _stretch.PerGap(count), count);
        if (changed) _ink.SetShaderParameter("stretch_gaps", _shaderGaps);
        if (settings == _stretchSettings && !changed) return;
        _stretchSettings = settings;
        _ink.SetShaderParameter("stretch", settings);
        ProjectionChanged?.Invoke();
    }

    private Vector2 ToMaterial(Vector2 point)
    {
        var q = Lens.MaterialAt(point);
        if (_stretchSettings.Z == 0) return q;
        bool bottom = _stretchSettings.X > 0;
        var y = CatalogueStretch.MaterialAt(bottom ? Size.Y - q.Y : q.Y, _gaps.AsSpan(0, (int)_stretchSettings.Z), _stretchSettings.Y);
        q.Y = bottom ? Size.Y - y : y;
        return q;
    }
    private Vector2 ToDisplay(Vector2 material)
    {
        if (_stretchSettings.Z > 0)
        {
            bool bottom = _stretchSettings.X > 0;
            var y = CatalogueStretch.Project(bottom ? Size.Y - material.Y : material.Y,
                _gaps.AsSpan(0, (int)_stretchSettings.Z), _stretchSettings.Y);
            material.Y = bottom ? Size.Y - y : y;
        }
        return Lens.Project(material);
    }
    public override bool _HasPoint(Vector2 p) => !_replaying && p.X >= 0 && p.X < _width && p.Y >= 0 && p.Y < Size.Y;
    public Vector2 ProjectPoint(Vector2 materialLocal) => GetGlobalTransformWithCanvas() * ToDisplay(materialLocal);
    public Vector2 MaterialPoint(Vector2 viewportPoint) => ToMaterial(GetGlobalTransformWithCanvas().AffineInverse() * viewportPoint);

    private Control? CardAt(Vector2 material)
    {
        if (material.X < 0 || material.X >= _width || material.Y < 0 || material.Y >= Size.Y) return null;
        var global = _list.GetGlobalTransform() * material;
        // Reverse the native draw order when two animated rows cross. The hit must
        // agree with the front-most real Control which will receive the replay.
        foreach (var child in _list.GetChildren())
        {
            if (child is not BoxContainer { Visible: true } box) continue;
            for (int i = box.GetChildCount() - 1; i >= 0; i--)
            {
                if (box.GetChild(i) is not Control { Visible: true } entry) continue;
                if (entry.MouseFilter != MouseFilterEnum.Ignore)
                {
                    if (entry.GetGlobalRect().HasPoint(global)) return entry;
                    continue;
                }
                // Song Select adds passive VBox slots around the interactive controls.
                for (int j = entry.GetChildCount() - 1; j >= 0; j--)
                    if (entry.GetChild(j) is Control { Visible: true, MouseFilter: not MouseFilterEnum.Ignore } c &&
                        c.GetGlobalRect().HasPoint(global)) return c;
            }
        }
        return null;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (_replaying) return;
        if (TransitionDirector.IsBusy || CanInteract?.Invoke() == false) { Cancel(); AcceptEvent(); return; }
        switch (e)
        {
            case InputEventMouseMotion m:
                if (_pointer == MouseOwner) Move(MouseOwner, m.Position);
                else if (_pointer == NoOwner && m.ButtonMask == 0) Hover(m.Position, m.Relative);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } w:
                if (w.Pressed && _pointer == NoOwner) Wheel((w.ButtonIndex == MouseButton.WheelUp ? -1 : 1) * w.Factor);
                break;
            case InputEventPanGesture pan: if (_pointer == NoOwner) Wheel(pan.Delta.Y); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b:
                if (b.Pressed && !b.Canceled) Begin(MouseOwner, b.Position); else End(MouseOwner, b.Position, b.Canceled); break;
            case InputEventScreenTouch t:
                if (t.Pressed && !t.Canceled) Begin(t.Index, t.Position); else End(t.Index, t.Position, t.Canceled); break;
            case InputEventScreenDrag drag: Move(drag.Index, drag.Position); break;
            default:return; // keyboard and native navigation always bypass this pointer-only surface
        }
        AcceptEvent();
    }

    private void Wheel(float factor)
    {
        // Only a wheel step already at the edge gives a short pulse; scroll/inertia is unchanged.
        if (factor != 0f) ManualScrollStarted?.Invoke();
        var beyond = factor != 0f && AtEdge(factor);
        _wheel.Push(factor);
        if (beyond) _stretch.Nudge(factor, StretchLimit);
        else _stretch.Reset();
        UpdateStretch(); SetProcess(true);
    }
    private void Begin(int pointer, Vector2 p)
    {
        if (_pointer != NoOwner) return;
        _pointer = pointer; _down = p; _downMaterial = ToMaterial(p); _startOffset = _list.ScrollVertical;
        _pressedCard = CardAt(_downMaterial); _moved = false; _wheel.StopInertia();
        if (_pressedCard != null)
        {
            if (_waveCard != _pressedCard) { _age = 8; _sign = 0; }
            _waveCard = _pressedCard; _protectedCover = Vector4.Zero;
            // TextureRect is a real cover if present; use its live geometry, never a source-specific index.
            foreach (var child in _waveCard.FindChildren("*", "TextureRect", owned: false))
            {
                if (child is not TextureRect { Size.X: > 80 } cover) continue;
                var origin = _waveCard.GetGlobalTransform().AffineInverse() * cover.GetGlobalTransform().Origin;
                _protectedCover = new(origin.X, origin.Y, cover.Size.X, cover.Size.Y);
                break;
            }
            Emit(_downMaterial, 1);
        }
    }
    private void Move(int pointer, Vector2 p)
    {
        if (_pointer != pointer) return;
        if (!_moved && p.DistanceTo(_down) >= Slop)
        {
            _moved = true;
            ManualScrollStarted?.Invoke();
        }
        if (!_moved) return;
        // The undeformed lens tracks the finger; using inverse stretch here feeds the
        // presentation back into the gesture and makes the spring fight the pointer.
        var wanted = _startOffset - (Lens.MaterialAt(p).Y - Lens.MaterialAt(_down).Y);
        var bounded = Mathf.Clamp(wanted, 0f, MaximumScroll);
        _list.ScrollVertical = Mathf.RoundToInt(bounded);
        _stretch.Drag(wanted - bounded, StretchLimit);
        UpdateStretch();
        if (_stretch.Active) SetProcess(true);
    }
    private void End(int pointer, Vector2 p, bool cancelled)
    {
        if (_pointer != pointer) return;
        if (cancelled) { Cancel(); return; }
        Move(pointer, p); var q = ToMaterial(p);
        bool tap = !_moved && _HasPoint(p) && GodotObject.IsInstanceValid(_pressedCard) && CardAt(q) == _pressedCard && SameNativeTarget(_downMaterial, q);
        if (GodotObject.IsInstanceValid(_waveCard) && _waveCard == _pressedCard && !_moved) Emit(q, -.66f);
        _pressedCard = null; _pointer = NoOwner;
        if (_moved && _stretch.Active) { _stretch.Release(); SetProcess(true); }
        if (tap) NativeClick(q);
    }

    private void Hover(Vector2 p, Vector2 relative)
    {
        Vector2 q = ToMaterial(p);
        if (q.X >= _width) q.X = -2000; // curled-away gutter must not hover the scrollbar
        var t = GetGlobalTransformWithCanvas(); var screen = t * q;
        using var ev = new InputEventMouseMotion { Position = screen, GlobalPosition = screen,
            Relative = t.BasisXform(q - ToMaterial(p - relative)) };
        Replay(ev);
        var target = GetViewport().GuiGetHoveredControl();
        MouseDefaultCursorShape = target != null && _list.IsAncestorOf(target) ? target.MouseDefaultCursorShape : CursorShape.Arrow;
    }
    // Compare native leaf targets as well as row identity, so pressing artwork and releasing on
    // the transport (or an adjacent difficulty) can never operate the other command.
    private bool SameNativeTarget(Vector2 from, Vector2 to)
    {
        if (from.DistanceSquaredTo(to) < .01f) return true;
        Hover(ToDisplay(from), Vector2.Zero);
        var a = GetViewport().GuiGetHoveredControl();
        Hover(ToDisplay(to), Vector2.Zero);
        return a == GetViewport().GuiGetHoveredControl();
    }
    private void NativeClick(Vector2 q)
    {
        var screen = GetGlobalTransformWithCanvas() * q;
        Hover(Lens.Project(q), Vector2.Zero);
        using var down = new InputEventMouseButton { Position = screen, GlobalPosition = screen, ButtonIndex = MouseButton.Left,
            Pressed = true, ButtonMask = MouseButtonMask.Left };
        using var up = new InputEventMouseButton { Position = screen, GlobalPosition = screen, ButtonIndex = MouseButton.Left };
        Replay(down); if (IsInsideTree()) Replay(up);
    }
    private void Replay(InputEvent e)
    {
        _replaying = true;
        try { GetViewport().PushInput(e, true); } finally { _replaying = false; }
    }

    private void Emit(Vector2 q, float sign)
    {
        if (Mode == UiMotionMode.Off) return;
        _olderOrigin = _origin; _olderAge = _age; _olderSign = _sign;
        _origin = q + Vector2.Down * _list.ScrollVertical; _age = 0; _sign = sign;
        UpdateWave(); SetProcess(true);
    }
    private void UpdateWave()
    {
        float scroll = _list.ScrollVertical;
        _ink.SetShaderParameter("pulse0", new Vector4(_origin.X, _origin.Y - scroll, _age, _sign));
        _ink.SetShaderParameter("pulse1", new Vector4(_olderOrigin.X, _olderOrigin.Y - scroll, _olderAge, _olderSign));
        Vector3 clip = new(-1000, -1000, 0);
        if (GodotObject.IsInstanceValid(_waveCard) && _waveCard!.IsVisibleInTree() && Mode != UiMotionMode.Off)
        {
            float y = (_list.GetGlobalTransform().AffineInverse() * _waveCard.GetGlobalRect().Position).Y;
            clip = new(y, y + _waveCard.Size.Y, Mode == UiMotionMode.Reduced ? 1 : 0);
        }
        _ink.SetShaderParameter("wave_clip", clip);
        _ink.SetShaderParameter("protect_rect", new Vector4(_protectedCover.X, clip.X + _protectedCover.Y, _protectedCover.Z, _protectedCover.W));
    }
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) { Cancel(); return; }
        _wheel.Step(delta);
        if (_stretch.Active)
        {
            if (StretchLimit == 0f || !AtEdge(_stretch.Pull) || TransitionDirector.IsBusy || CanInteract?.Invoke() == false)
                _stretch.Reset();
            else _stretch.Step(delta);
            UpdateStretch();
        }
        _age += (float)delta; _olderAge += (float)delta;
        bool held = _pointer != NoOwner && !_moved && GodotObject.IsInstanceValid(_pressedCard) && Mode == UiMotionMode.Full;
        if (held && _age >= .82f) Emit(_downMaterial, .54f);
        UpdateWave();
        if (!_wheel.Animating && !_stretch.Active && !held && _age > .88f && _olderAge > .88f) SetProcess(false);
    }
}
