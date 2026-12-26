using Godot;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Ui;

namespace DynamiteUniverse.Editor;

/// <summary>Owns only preview playback visuals. Audio, authoring and document identity stay outside.</summary>
internal sealed class EditorAutoPreview
{
    private readonly Node2D _root;
    private readonly PreviewAppearance _appearance = new();
    private EditorAutoTimeline _timeline = null!;
    private GameplayNoteRenderer _renderer = null!;
    private V2RuntimeAdapterResult _chart = null!;
    private readonly HashSet<int> _finished = new();
    public IReadOnlyList<NoteView> ActiveViews => _renderer.ActiveViews;

    public EditorAutoPreview(Node2D root, bool mirror = false)
    {
        _root = root;
        _appearance.MirrorEnabled = mirror;
    }

    public void Reset(V2RuntimeAdapterResult chart, double second, double speed)
    {
        if (!ReferenceEquals(_chart, chart))
        {
            foreach (var child in _root.GetChildren()) child.Free();
            _chart = chart;
            _appearance.FallSpeedMultiplier = speed;
            _timeline = new(chart.RuntimeChart);
            var plan = _timeline.Plan;
            var notes = chart.RuntimeChart.AllNotes.OrderBy(note => note.Second).ToArray();
            _renderer = new(_root, chart.RuntimeChart, _appearance, chart.SyncAccentRuntimeIds,
                notes, notes.ToDictionary(note => note.Id), notes.ToDictionary(note => note.Id, note => note.Second),
                plan.Sustains, VisualPoolPlanning.Analyze(plan.Units, notes, plan.Sustains.Values), ReadSustain);
        }
        _appearance.FallSpeedMultiplier = speed;
        _renderer.SetFallSpeed(speed);
        _timeline.Reset(second);
        _finished.Clear();
        _renderer.ResetPreviewFrame(second, chart.Metadata.BpmTimeline.RuntimeBarAt(second));
        foreach (var path in _timeline.Plan.Sustains.Values)
        {
            if (path.EndTime <= second) _finished.Add(path.HeadId);
            if (_timeline.IsActive(path) && path.Kind == SustainKind.Hold)
                _renderer.ResolveNoteView(path.HeadId, ScoreCategory.HoldStart, JudgeGrade.Perfect, emitEffect: false);
        }
        UpdateSustains();
    }

    public void Advance(double second, double delta)
    {
        var bar = _chart.Metadata.BpmTimeline.RuntimeBarAt(second);
        _renderer.SpawnNotes(second, bar);
        _renderer.UpdateViews(second, bar, delta);
        _timeline.Advance(second, Resolve);
        UpdateSustains();
    }

    public void ScrubForward(double second)
    {
        // Resolve at each crossed event before final geometry can recycle an overshot body.
        _timeline.Advance(second, unit =>
        {
            _renderer.SpawnNotes(unit.Time, _chart.Metadata.BpmTimeline.RuntimeBarAt(unit.Time));
            Resolve(unit);
        });
        var bar = _chart.Metadata.BpmTimeline.RuntimeBarAt(second);
        _renderer.SpawnNotes(second, bar);
        _renderer.UpdateViews(second, bar, 0);
        UpdateSustains();
    }

    public void SetEffectLevel(HitEffectLevel level) => _appearance.HitEffectLevel = level;

    internal IEnumerable<Note> SelectableBodies => _renderer.LiveBodies.Where(Selectable).Select(view => view.Model);
    internal Rect2? BodyBounds(int noteId) => _renderer.FindBody(noteId) is { } view && Selectable(view)
        ? _renderer.VisibleBodyBounds(view) : null;
    private static bool Selectable(NoteView view) => view.Visible && !view.IsResidual &&
        !view.IsMissFalling && !view.IsRecoverableHoldFalling;

    public void SetPaused(bool paused)
    {
        _root.ProcessMode = paused ? Node.ProcessModeEnum.Disabled : Node.ProcessModeEnum.Inherit;
        // GPU simulation is render-server owned; disabling managed _Process alone is insufficient.
        foreach (var effect in _root.GetChildren())
            foreach (var child in effect.GetChildren())
                if (child is GpuParticles2D particles) particles.SpeedScale = paused ? 0 : 1;
    }

    public void SetSpeed(double speed)
    {
        _appearance.FallSpeedMultiplier = speed;
        _renderer.SetFallSpeed(speed);
        var bar = _chart.Metadata.BpmTimeline.RuntimeBarAt(_timeline.Second);
        _renderer.SpawnNotes(_timeline.Second, bar);
        _renderer.UpdateViews(_timeline.Second, bar, 0);
    }

    private void Resolve(JudgeUnit unit)
    {
        // Community Hold/Mixer intermediate ticks score silently; only heads and Hold tails burst.
        if (unit.Kind == UnitKind.HoldPoint) return;
        if (unit.Kind == UnitKind.HoldEnd && unit.SustainHeadId is { } head)
        {
            _renderer.FinishHoldViews(_timeline.Plan.Sustains[head], failed: false);
            _finished.Add(head);
        }
        _renderer.ResolveNoteView(unit.NoteId, unit.Category, JudgeGrade.Perfect,
            emitEffect: unit.Kind != UnitKind.Mine);
    }

    private void UpdateSustains()
    {
        foreach (var path in _timeline.Plan.Sustains.Values)
        {
            if (_timeline.IsActive(path))
            {
                var bounds = path.BoundsAtRuntime(_timeline.Second);
                if (path.Kind == SustainKind.Hold)
                    _renderer.UpdateHoldHeadContactView(path, true, bounds);
                else
                    _renderer.UpdateMixerHeadView(path, true, bounds.Center, bounds);
                _renderer.UpdateSustainEffect(path, true, bounds, bounds.Center);
            }
            else if (_timeline.Second >= path.EndTime && _finished.Add(path.HeadId))
            {
                if (path.Kind == SustainKind.Mixer) _renderer.ReleaseMixerHeadView(path.HeadId);
                else _renderer.FinishHoldViews(path, failed: false);
            }
        }
    }

    private SustainVisualSnapshot? ReadSustain(int id) =>
        _timeline.Plan.Sustains.TryGetValue(id, out var path)
            ? new(path, path.StartTime <= _timeline.Second, _timeline.IsActive(path), false,
                path.EndTime <= _timeline.Second, Math.Clamp(_timeline.Second, path.StartTime, path.EndTime))
            : null;

    internal EditorPathBodyHit? PickPathBody(Vector2 railPoint)
    {
        if (_renderer is null) return null;
        EditorPathBodyHit? hit = null;
        if (_chart.Metadata.SourceChart.FormatVersion == V2Format.MotionVersion)
        {
            _renderer.VisitVisibleV3SustainFaces((from, to, polygon, start, end) =>
            {
                hit = EditorPathBodyHit.PickV3(railPoint, from, to, polygon, start, end);
                return hit is not null;
            });
            return hit;
        }
        _renderer.VisitVisibleSustainBodies((from, to, polygon, translation, unclippedStart) =>
        {
            hit = EditorPathBodyHit.Pick(railPoint, from, to, polygon, translation, unclippedStart);
            return hit is not null;
        });
        return hit;
    }

    private sealed class PreviewAppearance : IGameplayVisualSettings
    {
        public int TimingOffsetMs => 0;
        public double FallSpeedMultiplier { get; set; } = 1;
        public bool MirrorEnabled { get; set; }
        public float NoteBrightnessScale => 1.3f;
        public float FlashIntensityScale => 1;
        public int HitResidualMs => 300;
        public float HitResidualSeconds => .3f;
        public HitEffectLevel HitEffectLevel { get; set; } = HitEffectLevel.Full;
        public UiMotionMode MotionMode => HitEffectLevel switch
        {
            HitEffectLevel.Off => UiMotionMode.Off,
            HitEffectLevel.Reduced => UiMotionMode.Reduced,
            _ => UiMotionMode.Full,
        };
    }
}
