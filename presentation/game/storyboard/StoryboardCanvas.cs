using DynamiteUniverse.Shared.Storyboard;
using Godot;
using System.Numerics;
using Vec2 = Godot.Vector2;

namespace DynamiteUniverse.Game;

/// <summary>A visual-only Storyboard slot. Contiguous runs share a CanvasItem without reordering the script.</summary>
public partial class StoryboardCanvas : Node2D
{
    private readonly List<StoryboardDrawItem> _items;
    private readonly List<StoryboardDrawRun> _runs = new();
    internal readonly StoryboardGeometry Geometry = new();
    internal List<StoryboardDrawItem> Items => _items;
    internal IReadOnlyList<StoryboardClipRect> Clips => _sampler.Clips;
    private readonly Func<StoryboardImage, Texture2D?> _resolveTexture;
    internal Texture2D? ResolveTexture(StoryboardImage image) => _resolveTexture(image);
    internal Texture2D? ResolveRectTexture(in StoryboardDrawItem item) => item.Kind == StoryboardDrawKind.SoftParticle
        ? StoryboardParticleTextures.Prepared(ParticleShape(item))
        : item.Image is { } image ? ResolveTexture(image) : null;
    private static StoryboardParticleShape ParticleShape(in StoryboardDrawItem item) => item.ParticleShape ?? StoryboardParticleShape.SoftDot;
    public StoryboardGradientPage? Gradients { get; set; }
    private readonly CanvasItemMaterial _add = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    private readonly StoryboardParticleGlowDrawing _particleGlow = new();
    private readonly StoryboardSampler _sampler;
    private readonly StoryboardStageDrawing? _stage;
    /// <summary>Read the current transparent world viewport for editor hit testing, after FramePostDraw.</summary>
    public Texture2D? WorldTexture(int index) =>
        _items[index].StageSample is { Stage.IsWorld: true } sample ? StageTexture(sample) : null;

    internal Texture2D? StageTexture(StoryboardStageSample sample) => _stage?.Resolve(sample);
    private readonly bool _batchSprites;
    private Mesh? _spriteQuad;
    private int _reservedInstances;
    private bool _released;
    private const int MinBatchSize = 32;
    private double _sampleTime = double.NaN;
    public int ActiveDrawItems => _items.Count;
    public int DrawRuns { get; private set; }
    public int SpriteBatches { get; private set; }
    public StoryboardCanvas(StoryboardSampler sampler, Func<StoryboardImage, Texture2D?> resolveTexture,
        bool batchSprites = true, IReadOnlyDictionary<string, byte[]>? stageData = null,
        StoryboardRenderQuality quality = StoryboardRenderQuality.Standard, Vector2I outputSize = default)
    {
        _sampler = sampler;
        _resolveTexture = resolveTexture;
        // The instance color/UV path has been compared against rect drawing on Forward Mobile.
        _batchSprites = batchSprites && RenderingServer.GetCurrentRenderingMethod() == "mobile";
        _items = new(sampler.MaxDrawItems);
        Name = "StoryboardCanvas";
        if (sampler.InitialStages.Count > 0)
        {
            try { _stage = new(this, sampler, stageData ?? new Dictionary<string, byte[]>(), quality, outputSize); }
            catch { ReleaseDrawing(); Free(); throw; }
        }
    }

    // Clear RID references synchronously in the command stream before the owner retires a
    // texture. A forced fresh sample republishes the surviving runs in their original order.
    public void InvalidateTextureCommands()
    {
        if (_released) return;
        _sampleTime = double.NaN;
        foreach (var run in _runs) run.ClearCommands();
        _stage?.ClearCommands();
    }

    public override void _ExitTree() => ReleaseDrawing();

    /// <summary>End the one-shot performance without hiding its separate opaque fallback.</summary>
    public void Finish()
    {
        Hide();
        ReleaseDrawing();
    }

    private void ReleaseDrawing()
    {
        if (_released) return;
        _released = true;
        // Drop retained commands before freeing their native mesh, material and image references.
        foreach (var run in _runs) run.ReleaseDrawing();
        _spriteQuad?.Dispose();
        _stage?.Dispose();
        _particleGlow.Dispose();
        Gradients = null;
        _add.Dispose();
    }

    public bool PrimeStages() => _released || _stage == null || _stage.Prime(this, _sampler);

    private int[]? _excluded;

    public void Sample(double time) => Sample(time, null);

    // Indices refer to the complete ordered sample. Compact each filter's subtree
    // before submitting runs so its input range never absorbs a following sibling.
    public void Sample(double time, int[]? excluded)
    {
        if (_released || time == _sampleTime && _excluded.AsSpan().SequenceEqual(excluded)) return;
        _excluded = excluded;
        _sampleTime = time;
        _sampler.Sample(time, _items);
        if (excluded is { Length: > 0 })
        {
            int write = 0, skip = 0;
            void Copy(int first, int end)
            {
                for (int i = first; i < end; i++)
                {
                    var item = _items[i];
                    var keep = skip == excluded.Length || excluded[skip] != i;
                    if (!keep) skip++;
                    var slot = write;
                    if (keep) _items[write++] = item;
                    if (item.FilterChildCount == 0) continue;
                    Copy(i + 1, i + 1 + item.FilterChildCount);
                    if (keep) _items[slot] = item with { FilterChildCount = write - slot - 1 };
                    i += item.FilterChildCount;
                }
            }
            Copy(0, _items.Count);
            _items.RemoveRange(write, _items.Count - write);
        }
        SpriteBatches = 0;
        DrawRuns = SubmitRange(this, _runs, DrawRuns, 0, _items.Count);
        _stage?.EndSample();
    }

    internal int SubmitRange(Node parent, List<StoryboardDrawRun> runs, int previous, int first, int limit)
    {
        var run = 0;
        for (var start = first; start < limit;)
        {
            var style = _items[start];
            var filter = Filter(style);
            if (style.StageSample is not null)
            {
                SubmitRun(parent, runs, run++, start, start + 1, style.Blend, filter, batchable: false);
                start += 1 + style.FilterChildCount;
                continue;
            }
            if (StoryboardParticleGlowDrawing.TryGet(style, out var glow))
            {
                if (style.Kind == StoryboardDrawKind.SoftParticle) StoryboardParticleTextures.Prepare(ParticleShape(style));
                var glowEnd = start + 1;
                while (glowEnd < limit && SameGlowRun(style, _items[glowEnd])) glowEnd++;
                SubmitRun(parent, runs, run++, start, glowEnd, style.Blend, filter, batchable: false, glow);
                start = glowEnd;
                continue;
            }
            var canBatch = _batchSprites && style.Blend == StoryboardBlend.Normal;
            var partStart = start;
            var batchableSprite = canBatch && IsBatchableSprite(style);
            var end = start;
            while (end < limit)
            {
                var item = _items[end];
                if (item.StageSample != null || item.Blend != style.Blend || Filter(item) != filter || StoryboardParticleGlowDrawing.TryGet(item, out _)) break;
                if (item.Kind == StoryboardDrawKind.SoftParticle) StoryboardParticleTextures.Prepare(ParticleShape(item));
                if (canBatch && IsBatchableParticle(item))
                {
                    var particleStart = end++;
                    while (end < limit && IsBatchableParticle(_items[end]) &&
                           SameEmitter(item, _items[end]) && ParticleShape(item) == ParticleShape(_items[end])) end++;
                    if (end - particleStart >= MinBatchSize)
                    {
                        // Only split state runs around long particle stretches. Small bursts and
                        // alternating textures use the same direct-draw run in original order.
                        if (particleStart > partStart)
                            SubmitRun(parent, runs, run++, partStart, particleStart, style.Blend, filter, batchableSprite);
                        SubmitRun(parent, runs, run++, particleStart, end, style.Blend, filter, batchable: true);
                        partStart = end;
                        batchableSprite = end < limit && IsBatchableSprite(_items[end]);
                    }
                    else
                        batchableSprite = false;
                    continue;
                }
                batchableSprite = batchableSprite && IsBatchableSprite(item) && item.Image == _items[partStart].Image;
                end++;
            }
            if (end > partStart) SubmitRun(parent, runs, run++, partStart, end, style.Blend, filter, batchableSprite);
            start = end;
        }
        for (var i = run; i < previous; i++) runs[i].Hide();
        return run;
    }

    private void SubmitRun(Node parent, List<StoryboardDrawRun> runs, int run, int start, int end, StoryboardBlend blend, TextureFilterEnum filter,
        bool batchable, StoryboardParticleGlow glow = default)
    {
        if (run == runs.Count)
        {
            var child = new StoryboardDrawRun(this);
            parent.AddChild(child);
            runs.Add(child);
        }
        var node = runs[run];
        Material? material = blend == StoryboardBlend.Add ? _add : null;
        if (glow.Strength > 0f)
        {
            var item = _items[start];
            material = _particleGlow.Material(blend, item.Kind == StoryboardDrawKind.SoftParticle ? ParticleShape(item) : null, glow);
        }
        if (_items[start].StageSample is { } sample)
            material = _stage!.Apply(sample, blend, start);
        if (node.Material != material) node.Material = material;
        if (node.TextureFilter != filter) node.TextureFilter = filter;
        if (node.SetRange(start, end, batchable && end - start >= MinBatchSize)) SpriteBatches++;
    }

    internal static float Encode(float value) => value <= 0.0031308f
        ? value * 12.92f : 1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f;

    internal static Color Modulation(in StoryboardDrawItem item) => new(
        Encode(item.Tint.X), Encode(item.Tint.Y), Encode(item.Tint.Z), item.Opacity);

    private static bool IsBatchableSprite(in StoryboardDrawItem item) =>
        item.Kind == StoryboardDrawKind.Sprite && item.Image is not null && item.ClipCount == 0;

    private static bool IsBatchableParticle(in StoryboardDrawItem item) =>
        item.Kind == StoryboardDrawKind.SoftParticle && item.Blend == StoryboardBlend.Normal && item.ClipCount == 0 &&
        !StoryboardParticleGlowDrawing.TryGet(item, out _);

    private static bool SameEmitter(in StoryboardDrawItem a, in StoryboardDrawItem b) => a.Id == b.Id && a.Instance == b.Instance;

    private static bool SameGlowRun(in StoryboardDrawItem a, in StoryboardDrawItem b) =>
        SameEmitter(a, b) && a.Kind == b.Kind && a.ParticleShape == b.ParticleShape &&
        a.Blend == b.Blend && Filter(a) == Filter(b) && a.ParticleGlow == b.ParticleGlow && b.ClipCount == 0;

    private static TextureFilterEnum Filter(in StoryboardDrawItem item) => item.Sampling == StoryboardSampling.Nearest &&
        item.Kind == StoryboardDrawKind.Sprite ? TextureFilterEnum.Nearest : TextureFilterEnum.Linear;

    internal bool ReserveInstances(int additional)
    {
        if (additional <= 0) return true;
        if (_reservedInstances + additional > 2 * _sampler.MaxDrawItems) return false;
        _reservedInstances += additional;
        return true;
    }

    internal Mesh SpriteQuad => _spriteQuad ??= StoryboardSpriteBatch.CreateQuad();

    internal static Transform2D ToGodot(Matrix3x2 m) => new(
        new Vec2(m.M11, m.M12), new Vec2(m.M21, m.M22), new Vec2(m.M31, m.M32));
}

internal sealed partial class StoryboardDrawRun : Node2D
{
    private readonly StoryboardCanvas _owner;
    private int _begin, _end;
    private StoryboardSpriteBatch? _batch;
    private Texture2D? _batchTexture;

    public StoryboardDrawRun(StoryboardCanvas owner)
    {
        _owner = owner;
        TextureRepeat = TextureRepeatEnum.Disabled;
    }

    internal bool SetRange(int begin, int end, bool batch)
    {
        _begin = begin;
        _end = end;
        var wasHidden = !Visible;
        var previousTexture = _batchTexture;
        var capacity = batch ? StoryboardSpriteBatch.CapacityFor(end - begin) : 0;
        if (batch && _owner.ResolveRectTexture(_owner.Items[begin]) is { } texture &&
            _owner.ReserveInstances(capacity - (_batch?.Capacity ?? 0)))
        {
            _batch ??= new StoryboardSpriteBatch(_owner.SpriteQuad);
            _batchTexture = texture;
            _batch.Update(_owner.Items, begin, end, capacity);
        }
        else
            _batchTexture = null;
        if (wasHidden) Show();
        // The command retains the RID. Transforms, color and visible count update through the buffer.
        if (wasHidden || _batchTexture is null || previousTexture != _batchTexture) QueueRedraw();
        return _batchTexture is not null;
    }

    internal void ClearCommands()
    {
        RenderingServer.CanvasItemClear(GetCanvasItem());
        _batchTexture = null;
        _begin = _end = 0;
    }

    internal void ReleaseDrawing()
    {
        ClearCommands();
        Material = null;
        _batch?.Dispose();
        _batch = null;
    }

    public override void _Draw()
    {
        if (_begin == _end) return;
        if (_batch is not null && _batchTexture is not null)
        {
            _batch.Draw(this, _batchTexture);
            return;
        }
        for (var i = _begin; i < _end; i++)
        {
            var item = _owner.Items[i];
            var hasGlow = StoryboardParticleGlowDrawing.TryGet(item, out var glow);
            if (!(item.Opacity > 0) || !StoryboardGeometry.CanBeVisible(item, glow.Width)) continue;
            if (item.Kind == StoryboardDrawKind.SoftParticle || (item.Image is not null && item.ClipCount == 0))
            {
                if (_owner.ResolveRectTexture(item) is not { } texture) continue;
                DrawSetTransformMatrix(StoryboardCanvas.ToGodot(item.Transform));
                if (hasGlow)
                    StoryboardParticleGlowDrawing.Draw(this, item, texture, glow.Width);
                else
                    DrawTextureRect(texture, new Rect2(0, 0, item.Width, item.Height), false, StoryboardCanvas.Modulation(item));
                continue;
            }
            DrawSetTransformMatrix(Transform2D.Identity);
            _owner.Geometry.Draw(this, _owner, item);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }
}
