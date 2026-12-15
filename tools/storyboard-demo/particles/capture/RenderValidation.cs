using System.Collections.Concurrent;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

internal sealed partial class RenderValidation : Logger
{
    private readonly ConcurrentQueue<(int Line, string Message, bool Shader)> _errors = new();

    internal void ThrowOnError()
    {
        if (_errors.TryPeek(out var error)) throw new InvalidDataException(error.Message);
    }

    public override void _LogError(string function, string file, int line, string code, string rationale,
        bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        if (errorType != (int)ErrorType.Warning)
            _errors.Enqueue((line, string.IsNullOrWhiteSpace(rationale) ? code : rationale, errorType == (int)ErrorType.Shader));
    }

    internal static async Task<StoryboardDiagnostic?> Run(Node root, string pack, string chart)
    {
        using var log = new RenderValidation();
        OS.AddLogger(log);
        var script = "storyboard";
        try
        {
            if (DisplayServer.GetName() == "headless" || RenderingServer.GetRenderingDevice() == null)
                throw new InvalidOperationException("Godot requires a display and a rendering device.");
            var result = StoryboardValidation.OpenBoundPreview(pack, chart);
            if (result.Preview is not { } preview)
                return result.Check.Diagnostics.FirstOrDefault(x => x.Severity == StoryboardDiagnosticSeverity.Error)
                    ?? Issue("Missing storyboard binding.");
            script = Path.GetRelativePath(pack, Path.Combine(preview.ScriptDirectory, Path.GetFileName(result.Check.Charts.Single().ScriptPath!)))
                .Replace('\\','/');
            await Draw(root, preview);
            return log._errors.TryPeek(out var error) ? Issue(error.Message) : null;
        }
        catch (StageRenderException error)
        {
            var part = error.Part;
            var shader = log._errors.FirstOrDefault(e => e.Shader);
            if (shader.Line > 0 && part.Shader != null)
            {
                var source = Path.Combine(Path.GetDirectoryName(script)!, part.Shader).Replace('\\','/');
                return new StoryboardDiagnostic("UVSB_RENDER", source, shader.Line, 1, error.ObjectId,
                    $"{shader.Message} ({script}:{part.Line}:{part.Column}, {part.Id})") { ChartId = chart };
            }
            var detail = log._errors.TryPeek(out var cause) ? " " + cause.Message : "";
            return Issue(error.Message + detail, part.Line, part.Column, error.ObjectId);
        }
        catch (Exception error) { return Issue(error.Message); }
        finally { OS.RemoveLogger(log); }

        StoryboardDiagnostic Issue(string message, int line = 1, int column = 1, string? id = null) =>
            new("UVSB_RENDER", script, line, column, id, message) { ChartId = chart };
    }

    private static async Task Draw(Node root, StoryboardBoundPreview preview)
    {
        var sampler = preview.Sampler;
        using var textures = new ValidationTextures(preview.ScriptDirectory, preview.Document.Assets);
        using var gradients = sampler.Gradients.Count > 0 ? new StoryboardGradientPage(sampler.Gradients) : null;
        var view = new SubViewport { Size = new(1920,1080), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        root.AddChild(view);
        try
        {
            var canvas = new StoryboardCanvas(sampler, textures.Resolve, stageData: preview.StageData, outputSize: view.Size)
                { Gradients = gradients };
            view.AddChild(canvas);
            canvas.Hide();
            while (!canvas.PrimeStages())
                await root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            canvas.Show();
            foreach (var time in sampler.InitialStages.Select(s => s.Seconds).Prepend(0).Distinct().Take(8))
            {
                await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
                canvas.Sample(time);
                await root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                textures.EndSample(canvas);
            }
            using var image = view.GetTexture().GetImage();
            if (image == null || image.IsEmpty()) throw new IOException("Godot viewport readback failed.");
        }
        finally
        {
            view.Free();
        }
    }
}

// Validation jumps between unrelated frames. Keep only the current draw's physical textures.
internal sealed class ValidationTextures(string directory, IReadOnlyDictionary<string, string> assets) : IDisposable
{
    private readonly Dictionary<(string Path, StoryboardCrop? Crop), ImageTexture> _textures = new();
    internal int Count => _textures.Count;

    internal Texture2D Resolve(StoryboardImage image)
    {
        var path = assets[image.AssetId];
        var key = (path, image.Crop);
        if (_textures.TryGetValue(key, out var texture)) return texture;
        using var png = new Image();
        if (png.LoadPngFromBuffer(File.ReadAllBytes(Path.Combine(directory, path))) != Error.Ok)
            throw new InvalidDataException($"Cannot decode '{path}'.");
        using var crop = image.Crop is { } c ? png.GetRegion(new Rect2I(c.X,c.Y,c.Width,c.Height)) : null;
        return _textures[key] = ImageTexture.CreateFromImage(crop ?? png);
    }

    internal void EndSample(StoryboardCanvas canvas)
    {
        if (Count == 0) return;
        canvas.InvalidateTextureCommands();
        Clear();
    }

    public void Dispose() => Clear();

    private void Clear()
    {
        foreach (var texture in _textures.Values) texture.Dispose();
        _textures.Clear();
    }
}
