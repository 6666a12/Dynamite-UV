using Godot;
using DynamiteUniverse.Game;

namespace DynamiteUniverse.Ui;

public partial class SongSelect
{

    private readonly List<SongRow> _rows = new();
    private IReadOnlyList<int> _visibleOrder => _browse.VisibleIndices;
    private ScrollContainer _songScroll = null!;
    private CatalogueDrum _drum = null!;
    private SongRow? _keyboardFold;

    private bool _expanded => _detailCard.IsPresenting;

    public override void _Input(InputEvent e)
    {
        if (_localTransitionBusy || TransitionDirector.IsBusy)
            return;
        // 搜索框聚焦时 Esc 先清空并交出焦点，避免直接吃掉整页的返回语义。
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } &&
            _search.HasFocus())
        {
            _search.Text = "";
            ApplySearchFilter();
            _search.ReleaseFocus();
            GetViewport().SetInputAsHandled();
            return;
        }
    }

    // ---- 列表交互：选择 / 展开 / 搜索 ----

    private void OnRowPressed(int index)
    {
        if (_localTransitionBusy || TransitionDirector.IsBusy)
            return;
        if (_detailCard.CanPreview && index == _cardPackIndex)
        {
            CollapseCard();
            return;
        }
        if (index != _packIdx)
        {
            _browse.SelectPack(index);
            GameSession.ClearPreload();
        }
        bool transferFocus = _rows[index].HasFocus();
        _keyboardFold = null;
        bool newCardIdentity = _cardPackIndex != index;
        bool reflow = newCardIdentity && _expanded && LayoutMotionEnabled;
        if (reflow) CaptureExpandedReflow();
        ExpandCard(index);
        if (transferFocus) _detailCard.GrabFocus();
        BeginRefreshAll(replaceCardText: newCardIdentity);
    }

    private int _cardPackIndex = -1;

    private void ExpandCard(int index)
    {
        _cardPackIndex = index;
        _detailCard.Expand();
        _detailSlot.CustomMinimumSize = new Vector2(0, _detailCard.ShownHeight);
        _detailSlot.Show();
        UpdateRowVisibility();
        _rowBox.MoveChild(_detailSlot, _rowSlots[index].GetIndex());
        RequestListReveal(index, expanded: true);
    }

    private void CollapseCard() => CollapseCard(immediate: false);

    private void OnDetailPressed()
    {
        if (_localTransitionBusy || TransitionDirector.IsBusy) return;
        if (_detailCard.CanPreview) CollapseCard();
        else if (_cardPackIndex >= 0) OnRowPressed(_cardPackIndex);
    }

    private void CollapseCard(bool immediate)
    {
        if (!_expanded)
            return;
        var focus = GetViewport().GuiGetFocusOwner();
        if (_cardPackIndex >= 0 && focus != null && (focus == _detailCard || _detailCard.IsAncestorOf(focus)))
            _keyboardFold = _rows[_cardPackIndex];
        RetargetRevealOnFold();
        // 收拢取消独立的试听请求，但选中谱面没变，仍须让谱面加载完成以恢复 START。
        StopPreview();
        // 收拢动画期间展开态仍为 true：行维持隐藏、卡占位逐帧收缩，收完才换回普通行，
        // 避免收缩途中"行 + 半截卡"双重占高。途中再点行由 ExpandCard 干净反向。
        // 落点那一帧由 StepCardAnimations 拿到返回值后恢复普通行。
        if (_detailCard.Collapse(immediate)) FinishCollapse();
    }

    private void FinishCollapse()
    {
        _detailSlot.Hide();
        _detailSlot.CustomMinimumSize = new Vector2(0, RowHeight);
        var row = _keyboardFold;
        _keyboardFold = null;
        _cardPackIndex = -1;
        UpdateRowVisibility();
        if (!_expanded && row != null && row.IsVisibleInTree()) row.GrabFocus();
    }

    private void ApplySearchFilter()
    {
        CancelListMotion();
        _browse.Filter(_search.Text.Trim());
        if (_expanded && !_browse.IsVisible(_cardPackIndex))
            CollapseCard(immediate: true);
        UpdateRowVisibility();

        // 选中项保持合法：被过滤掉就选第一个可见项（没有可见项时清空选择）。
        if (_visibleOrder.Count == 0)
        {
            if (_packIdx >= 0)
                _detailRequest.Invalidate();
            _browse.ClearSelection();
            ApplyEmptySelection();
            return;
        }

        if (_packIdx < 0 || !_visibleOrder.Contains(_packIdx))
        {
            _browse.SelectPack(_visibleOrder[0]);
            GameSession.ClearPreload();
            BeginRefreshAll();
        }
    }

    private void UpdateRowVisibility()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var visible = _browse.IsVisible(i) && i != _cardPackIndex;
            _rows[i].Visible = _rowSlots[i].Visible = visible;
        }
        if (_rows.Count > 0)
        {
            _emptyState.Visible = _visibleOrder.Count == 0;
            _emptyState.Text = "没有匹配的谱面";
        }
    }
}
