using Godot;
using DynamiteUniverse.Ui;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Judge;
using static DynamiteUniverse.Game.GameplayRenderGeometry;

namespace DynamiteUniverse.Game;

public sealed partial class GameplayNoteRenderer
{
    private readonly Dictionary<int, NoteView> _mixerHeadViews = new();
    private readonly Stack<NoteView> _previewMixerReceivers = new();
    private bool _reusePreviewReceivers;

    private void ReturnMixerReceiver(NoteView view)
    {
        if (!_reusePreviewReceivers) { ReturnNoteView(view); return; }
        view.ResetForPool();
        view.Name = $"PreviewMixerIdle_{view.GetInstanceId()}";
        _previewMixerReceivers.Push(view);
    }

    public void ReleaseMixerHeadView(int headId)
    {
        if (_mixerHeadViews.Remove(headId, out var view)) ReturnMixerReceiver(view);
        _effects.ReleaseSustainEffect(headId);
    }

    public void UpdateSustainEffect(SustainPath path, bool connected, NoteBounds bounds, double position) =>
        _effects.UpdateSustainEffect(path, connected, bounds, position);

    public void UpdateHoldHeadContactView(SustainPath path, bool connected,
        NoteBounds bounds)
    {
        if (!_viewByNoteId.TryGetValue(path.HeadId, out var view))
            return;
        if (_v3Visuals is not null)
        {
            // Early contact never changes the axial projection phase.
            if (!view.IsLineAnchored) view.RestoreHoldContact();
            UpdateV3HoldHeadGeometry(view, bounds, _lastVisualSecond);
            if (!connected) view.SetDepthAlpha(0.45f);
            return;
        }
        if (connected)
            view.RestoreHoldContact();
        else
            view.BeginRecoverableHoldFallthrough();
        _geometry.UpdateSustainHeadGeometry(view, bounds, bounds.Center,
            view.IsRecoverableHoldFalling ? view.MissDistancePx : 0f);
    }

    private void UpdateV3HoldHeadGeometry(NoteView view, NoteBounds bounds, double time)
    {
        _geometry.UpdateSustainHeadGeometry(view, bounds, bounds.Center);
        var origin = _v3Motion!.HoldProjection(view.Model, time)?.Origin ?? 0;
        if (origin != 0)
            view.Position = _geometry.PositionAt(view.Model.Track, bounds.Center,
                (float)(origin * BaseFallSpeedPx * _fallSpeedMultiplier));
    }

    public void UpdateMixerHeadView(SustainPath path, bool placed, double position, NoteBounds bounds)
    {
        // A placed receiver survives release and temporary loss until this path ends.
        if (placed) SuppressFutureBodyIfUnseen(path.Head);
        RecycleNoteViewImmediately(path.HeadId);
        _mixerHeadViews.TryGetValue(path.HeadId, out var view);
        if (!placed)
        {
            if (view != null)
                view.Visible = false;
            return;
        }

        if (view == null)
        {
            if (_previewMixerReceivers.TryPop(out view))
                view.Reuse(path.Head, SizeFor(path.Head), NoteVisualSpec.Mixer, brightness: ViewBrightness);
            else
                view = NoteView.Create(path.Head, SizeFor(path.Head), NoteVisualSpec.Mixer,
                    brightness: ViewBrightness, retainVisualInputs: _retainVisualInputs);
            view.Name = $"MixerSlider_{path.HeadId}";
            view.ZIndex = 2;
            if (view.GetParent() is null) _noteRoot.AddChild(view);
            _mixerHeadViews[path.HeadId] = view;
        }

        _v3Visuals?.Attach(view);
        view.Visible = true;
        view.SetContactLight();
        _geometry.UpdateSustainHeadGeometry(view, bounds, position);
    }

    public void FinishHoldViews(SustainPath path, bool failed)
    {
        _effects.ReleaseSustainEffect(path.HeadId);
        // A release can settle even without Miss before the nominal tail. At that point
        // the path is no longer playable, independently of the signed geometry.
        _v3Visuals?.StopPath(path.HeadId);
        if (failed && _v3Visuals is not null)
        {
            foreach (var node in path.Nodes)
            {
                _failedHoldNoteIds.Add(node.Id);
                RecycleNoteViewImmediately(node.Id);
            }
            return;
        }
        if (failed)
        {
            // 判定结束后仍保留下落所需的视图和连接段，透明度统一由退场层控制。
            var fadeRoot = new Node2D { Name = $"HoldMissFade_{path.HeadId}" };
            _noteRoot.AddChild(fadeRoot);
            var fading = new FadingHoldView { Root = fadeRoot };
            foreach (var node in path.Nodes)
            {
                // 未来尚未入场的节点和连接段也不能再生成。
                _failedHoldNoteIds.Add(node.Id);
                if (_viewByNoteId.Remove(node.Id, out var view))
                {
                    _active.Remove(view);
                    view.Reparent(fadeRoot);
                    fading.Notes.Add(view);
                }
            }
            for (var i = _links.Count - 1; i >= 0; i--)
            {
                var link = _links[i];
                if (!link.IsHold || !_failedHoldNoteIds.Contains(link.FromId))
                    continue;
                link.Poly.Reparent(fadeRoot);
                link.Frame?.Reparent(fadeRoot);
                fading.Links.Add(link);
                _links.RemoveAt(i);
            }
            if (fadeRoot.GetChildCount() > 0)
                _fadingHoldViews.Add(fading);
            else
                fadeRoot.QueueFree();
            return;
        }

        if (_viewByNoteId.TryGetValue(path.HeadId, out var headView))
        {
            var bounds = path.BoundsAt(path.EndTime);
            _geometry.UpdateSustainHeadGeometry(headView, bounds, bounds.Center);
            headView.RestoreHoldContact();
            headView.MarkJudged(NoteVisualSpec.Hold);
        }
    }
}
