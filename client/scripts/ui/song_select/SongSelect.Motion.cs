using Godot;
using DynamiteUniverse.Game;

namespace DynamiteUniverse.Ui;

public partial class SongSelect
{
    // VBox owns the slots; these offsets move the real controls within them, not a
    // second set of drawing-only rectangles. Capture again from the current frame on retarget.
    private readonly Dictionary<Control, float> _reflowOrigins = new();
    private readonly Dictionary<Control, float> _reflowOffsets = new();
    private SongRow? _emergingRow;
    private double _reflowElapsed;
    private (int Index, bool Expanded)? _pendingReveal;
    private float _scrollFrom, _scrollTarget;
    private double _scrollElapsed;
    private bool _revealing;
    private bool _layoutMotionBusy => _reflowOffsets.Count > 0 || _revealing;
    private static bool LayoutMotionEnabled => UiMotionProfile.For(GameSession.Settings.MotionMode).AllowDirectionalMotion;
    private bool _cardAnimating => _detailCard.Animating;

    private void CaptureExpandedReflow()
    {
        _reflowOrigins.Clear();
        var cardTop = _detailSlot.Position.Y + _detailCard.Position.Y;
        _reflowOrigins.Add(_detailCard, cardTop);
        foreach (var row in _rows)
            if (row.IsVisibleInTree())
                _reflowOrigins.Add(row, ((Control)row.GetParent()).Position.Y + row.Position.Y);

        // The compact version of the outgoing card reappears behind its moving face.
        _emergingRow = _rows[_cardPackIndex];
        _reflowOrigins[_emergingRow] = cardTop;
    }

    private void OnSongRowsSorted()
    {
        if (_reflowOrigins.Count > 0)
        {
            ResetReflowOffsets();
            foreach (var (visual, origin) in _reflowOrigins)
            {
                if (!visual.IsVisibleInTree()) continue;
                var offset = origin - ((Control)visual.GetParent()).Position.Y;
                if (Mathf.Abs(offset) < .01f && visual != _emergingRow) continue;
                _reflowOffsets.Add(visual, offset);
                visual.Position = new Vector2(0, offset);
            }
            _reflowOrigins.Clear();
            _reflowElapsed = 0;
            _emergingRow?.SetRevealOpacity(0f);
        }

        if (_pendingReveal is not { } reveal) return;
        _pendingReveal = null;
        var slot = _cardPackIndex == reveal.Index ? _detailSlot : _rowSlots[reveal.Index];
        if (!slot.IsVisibleInTree()) return;

        var height = reveal.Expanded ? _detailCard.ExpandedHeight : RowHeight;
        var top = slot.Position.Y;
        var page = _songScroll.Size.Y;
        var current = _songScroll.ScrollVertical;
        var target = Mathf.Clamp((float)current, top + height - page, top);
        _scrollFrom = current;
        _scrollTarget = Mathf.Max(0f, target);
        _scrollElapsed = 0d;
        _revealing = Mathf.RoundToInt(_scrollTarget) != current;
        if (_revealing)
            _drum.StopScrollInertia();
    }

    private void RequestListReveal(int index, bool expanded)
    {
        if (index < 0 || index >= _rows.Count) return;
        _pendingReveal = (index, expanded);
        _rowBox.QueueSort();
    }

    private void RevealFocusedCard()
    {
        if (_detailCard.CanPreview) RequestListReveal(_cardPackIndex, expanded: true);
    }

    private void RetargetRevealOnFold()
    {
        if (_revealing || _pendingReveal != null)
            RequestListReveal(_cardPackIndex, expanded: false);
    }

    private void CancelListReveal()
    {
        _pendingReveal = null;
        _revealing = false;
    }

    private void OnScrollbarInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true })
            CancelListReveal();
    }

    private void ResetReflowOffsets()
    {
        foreach (var visual in _reflowOffsets.Keys)
        {
            visual.Position = Vector2.Zero;
            if (visual is SongRow row) row.SetRevealOpacity(1f);
        }
        _reflowOffsets.Clear();
    }

    private void CancelListMotion()
    {
        CancelListReveal();
        ResetReflowOffsets();
        _reflowOrigins.Clear();
        _emergingRow = null;
    }

    private void StepCardAnimations(double delta)
    {
        if (_cardAnimating)
        {
            _detailCard.Advance(delta, _detailRequest.CurrentGeneration, FinishCollapse);
            _detailSlot.CustomMinimumSize = new Vector2(0, _detailCard.ShownHeight);
        }

        if (_reflowOffsets.Count > 0)
        {
            var weight = LayoutWeight(ref _reflowElapsed, delta);
            foreach (var (visual, offset) in _reflowOffsets)
                visual.Position = new Vector2(0, offset * (1f - weight));
            _emergingRow?.SetRevealOpacity(weight);
            if (weight >= 1f)
            {
                ResetReflowOffsets();
                _emergingRow = null;
            }
        }

        if (!_revealing) return;
        var scrollWeight = LayoutWeight(ref _scrollElapsed, delta);
        var bar = _songScroll.GetVScrollBar();
        // While opening near the end, the legal range grows with the animated slot.
        // Scroll toward the final viewport, respecting the range from the latest native sort.
        var maximum = Mathf.Max(0f, (float)(bar.MaxValue - bar.Page));
        _songScroll.ScrollVertical = Mathf.RoundToInt(Mathf.Min(maximum, Mathf.Lerp(_scrollFrom, _scrollTarget, scrollWeight)));
        if (scrollWeight >= 1f && !_detailCard.Resizing) _revealing = false;
    }

    private static float LayoutWeight(ref double elapsed, double delta)
    {
        elapsed += delta;
        return LayoutMotionEnabled ? SongCardMotion.ResizeWeight(elapsed) : 1f;
    }

    // ---- 进场动画 ----

    private void PrepareEnterAnimation()
    {
        var profile = UiMotionProfile.For(GameSession.Settings.MotionMode);
        if (!profile.IsAnimated)
            return;
        _topRoot.Modulate = new Color(1f, 1f, 1f, 0f);
        _settingsRoot.Modulate = new Color(1f, 1f, 1f, 0f);
        _listRoot.Modulate = new Color(1f, 1f, 1f, 0f);
        _bottomRoot.Modulate = new Color(1f, 1f, 1f, 0f);
        if (!profile.AllowDirectionalMotion)
            return;
        _settingsRoot.Position = new Vector2(-profile.ContentShift, 0f);
        _listRoot.Position = new Vector2(profile.ContentShift, 0f);
        _bottomRoot.Position = new Vector2(0f, profile.ListShift);
    }

    private void PlayEnterAnimation()
    {
        var profile = UiMotionProfile.For(GameSession.Settings.MotionMode);
        if (!profile.IsAnimated)
        {
            ResetEnterState();
            return;
        }

        _localTransitionBusy = true;
        var tween = CreateTween().SetParallel(true);
        TweenEnter(tween, _topRoot, 0.0);
        TweenEnter(tween, _settingsRoot, profile.AllowStagger ? profile.Stagger : 0.0);
        TweenEnter(tween, _listRoot, profile.AllowStagger ? profile.Stagger * 2.0 : 0.0);
        TweenEnter(tween, _bottomRoot, profile.AllowStagger ? profile.Stagger * 3.0 : 0.0);
        tween.Finished += () =>
        {
            ResetEnterState();
            _localTransitionBusy = false;
        };

        void TweenEnter(Tween sequence, CanvasItem item, double delay)
        {
            sequence.TweenProperty(item, "modulate", Colors.White, profile.PanelDuration)
                .SetDelay(delay).SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.Out);
            if (item is Node2D node)
                sequence.TweenProperty(node, "position", Vector2.Zero, profile.PanelDuration)
                    .SetDelay(delay).SetTrans(Tween.TransitionType.Expo)
                    .SetEase(Tween.EaseType.Out);
        }
    }

    private void ResetEnterState()
    {
        foreach (var root in new[] { _topRoot, _settingsRoot, _listRoot, _bottomRoot })
        {
            root.Position = Vector2.Zero;
            root.Modulate = Colors.White;
        }
    }
}
