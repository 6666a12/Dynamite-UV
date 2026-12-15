using Godot;

namespace DynamiteUniverse.Game;

/// <summary>Child viewports render first. Each pass reads only the immediately preceding texture.</summary>
internal sealed class StageFilterChain
{
    private readonly List<SubViewport> _views = [];
    private readonly List<StoryboardDrawRun> _runs = [];
    private int _visible;
    private bool _submitted;
    internal SubViewport Input => _views[0];
    internal SubViewport Output => _views[^1];

    internal StageFilterChain(Node parent, IReadOnlyList<ShaderMaterial> passes)
    {
        for (int i = 0; i <= passes.Count; i++)
        {
            var view = new SubViewport
            {
                Size = new(1920, 1080), TransparentBg = true, Disable3D = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
            };
            if (i > 0)
            {
                view.AddChild(Output);
                view.AddChild(new Sprite2D { Texture = Output.GetTexture(), Centered = false, Material = passes[i - 1] });
            }
            _views.Add(view);
        }
        parent.AddChild(Output);
    }

    internal void Draw(StoryboardCanvas owner, int first, int count)
    {
        _submitted = true;
        _visible = owner.SubmitRange(Input, _runs, _visible, first, first + count);
    }

    internal void EndSample()
    {
        // A second seek can replace the shared draw list before the first queued _Draw runs.
        if (!_submitted && _visible > 0)
        {
            for (int i = 0; i < _visible; ++i)
            {
                _runs[i].Hide();
                _runs[i].ClearCommands();
            }
            _visible = 0;
        }
        _submitted = false;
    }

    internal void Update()
    {
        foreach (var view in _views) view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    internal void Clear(bool release)
    {
        foreach (var run in _runs)
            if (release) run.ReleaseDrawing();
            else run.ClearCommands();
    }
}
