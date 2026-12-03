using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Ui;

namespace DynamiteUniverse.Game;

/// <summary>Opt-in native object regression; no song, score persistence or visible window required.</summary>
public partial class GameplayHudVerification : Node
{
    public override void _Ready() => Callable.From(Run).CallDeferred();
    private void Run()
    {
        try
        {
            var root = new Node2D();
            AddChild(root);
            var clicks = 0;
            var allow = true;
            var frozen = false;
            var motion = UiMotionMode.Full;
            var hud = new GameplayHud(root, () => clicks++, 40, 8, () => motion, () => frozen, () => allow);
            var state = new GameplayHudSnapshot(123, 100, 1, 0, 0, 0, 1, 1, 0, 100, false, false, 100);
            hud.Update(state, 0);
            var progress = root.GetNode<GameplayProgressBar>("SongProgress");
            Require(progress.GlobalPosition == Vector2.Zero && progress.Size == new Vector2(1920, 4), "progress sits at content top without stage/top offsets");
            Require(progress.MouseFilter == Control.MouseFilterEnum.Ignore && progress.Fraction == 0, "progress does not intercept input");
            hud.Update(state with { Time = 50 }, 0);
            Require(progress.Fraction == 0.5 && progress.FillColor == new Color("#f2ce79"), "half progress is gold AP");
            hud.Update(state with { Time = 60, CountGreat = 1 }, 0);
            Require(progress.FillColor == new Color("#83bce8"), "FC uses pale blue");
            hud.Update(state with { Time = 70, CountMiss = 1 }, 0);
            Require(progress.FillColor == new Color("#edf1f7"), "broken run uses white");
            hud.CompleteProgress();
            Require(progress.Fraction == 1, "normal completion reaches right edge");
            var run = GameplayRunContext.InternalFallback;
            hud.RefreshTitleTag(new(run.SongTitle, run.DifficultyColorKey, run.DifficultyDisplay, run.DifficultyLevel), true);
            var top = root.GetNode<Node2D>("TopHud");
            var bar = top.GetChildren().OfType<GameplayBleedBar>().Single();
            var plates = top.GetChildren().OfType<GameplayHudPlate>().ToArray();
            Require(plates.Length == 7 && !bar.Visible, "six plates + pause; disabled BLEED hidden");
            Require(plates.Take(6).All(p => p.MouseFilter == Control.MouseFilterEnum.Ignore), "statistics pass input");
            var pause = plates.Single(p => p.Activated is not null);
            Require(pause.GlobalPosition == new Vector2(900, 68), "pause design coordinates");
            Require(!pause._HasPoint(new Vector2(1, 1)) && pause._HasPoint(new Vector2(60, 32)), "symmetric clipped hit box");
            pause._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
            pause._GuiInput(new InputEventScreenTouch { Pressed = true });
            Require(clicks == 2, "mouse and touch use real pause callback");
            allow = false;
            pause._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
            Require(clicks == 2, "transition/startup guard rejects pause");
            hud.Update(state with { BleedEnabled = true, BleedHealth = 20 }, 0);
            bar._Process(0.05);
            var shader = (ShaderMaterial)bar.Material;
            Require(bar.Visible && Math.Abs(shader.GetShaderParameter("u_health").AsDouble() - 0.2) < 0.0001, "real health reaches shader");
            Require(bar.GlobalPosition + new Vector2(56, 56) == new Vector2(440, 76), "blood body design coordinates");
            var trail = shader.GetShaderParameter("u_trail_health");
            frozen = true;
            bar._Process(1);
            Require(shader.GetShaderParameter("u_trail_health").Equals(trail), "pause freezes trail");
            frozen = false;
            motion = UiMotionMode.Reduced;
            bar._Process(0.1);
            Require(shader.GetShaderParameter("u_impact_alpha").AsDouble() == 0, "Reduced removes impact");
            hud.Update(state with { BleedEnabled = true, Hardcore = true, BleedHealth = 4 }, 0);
            var color = shader.GetShaderParameter("u_color").AsVector3();
            Require(color.X > color.Z && shader.GetShaderParameter("u_hardcore").AsDouble() == 1, "Hardcore remains red at low health");
            hud.Update(state with { BleedEnabled = true, Hardcore = true, BleedHealth = 0 }, 0);
            Require(shader.GetShaderParameter("u_health").AsDouble() == 0 && shader.GetShaderParameter("u_trail_health").AsDouble() == 0, "failure snapshot empties immediately");
            motion = UiMotionMode.Off;
            hud.Update(state with { BleedEnabled = true, BleedHealth = 100 }, 0);
            bar._Process(0);
            Require(shader.GetShaderParameter("u_health").AsDouble() == 1 && shader.GetShaderParameter("u_glow").AsDouble() == 0, "Off static state");
            var bottom = root.GetNode<Node2D>("StageHud");
            Require(bottom.GetChildren().OfType<CutPanel>().Single().BorderWidth == 0, "title card border removed");
            Require(bottom.GetChildren().OfType<ColorRect>().Any(p => p.Size == new Vector2(6,104)), "difficulty stripe retained");
            var stageRoot = new Node2D();
            root.AddChild(stageRoot);
            var stage = new GameplayStageRenderer();
            stageRoot.AddChild(stage);
            stage.BuildCommunityStageChrome(40, gameplayHud: true);
            var chrome = stage.GetNode<Node2D>("CommunityStageChrome");
            Require(chrome.GetChildCount() == 3, "game chrome only holds three lines, no old decoration");
            var backdropLayer = stage.GetNode<Node2D>("CommunityStageBackdrop");
            var backdrop = backdropLayer.GetChildren().OfType<GameplayBackdrop>().Single();
            Require(backdrop.TopPadding == 40 && !backdrop.IsProcessing(),
                "static backdrop keeps the padded viewport and stays behind the stage lines");
            var field = backdrop.GetChildren().OfType<ColorRect>().Single();
            Require(backdrop.GetChildCount() == 1 && field.Position == new Vector2(0, -40)
                && field.Size == new Vector2(1920, 1120) && field.MouseFilter == Control.MouseFilterEnum.Ignore,
                "energy field is a single surface with the original bounds and no hit testing");
            var energy = (ShaderMaterial)field.Material;
            var uniforms = energy.Shader.GetShaderUniformList()
                .Select(parameter => parameter.AsGodotDictionary()["name"].AsString()).ToArray();
            Require(uniforms.Contains("ion_blue") && uniforms.Contains("lane_guides"),
                "energy shader compiles its palette and guide uniform");
            var guides = energy.GetShaderParameter("lane_guides").AsVector3();
            Require(Mathf.IsEqualApprox(guides.X * field.Size.X, 184)
                && Mathf.IsEqualApprox(guides.Y * field.Size.X, 1736)
                && Mathf.IsEqualApprox(guides.Z * field.Size.Y + field.Position.Y, 861),
                "energy tint follows all three judgment lines in backdrop space");
            Require(chrome.GetChildren().OfType<ColorRect>().Any(p => p.Position.X == 0 && p.Size.X == 1920), "bottom line reaches edges");
            stage.MirrorEnabled = true;
            stage.SetJudgmentLineBrightness(DynamiteUniverse.Shared.Chart.Track.Left, 1);
            var sideLines = chrome.GetChildren().OfType<ColorRect>().Where(p => p.Size.X == 4).OrderBy(p => p.Position.X).ToArray();
            Require(sideLines[1].Color == new Color(0.82f, 0.85f, 0.91f) && sideLines[0].Color == new Color(.35f, .35f, .4f), "mirror maps left activity to right line only");
            CheckStoryboardHud(hud, stage, top, bottom, chrome, plates, pause, bar, shader, state);
            CheckBackgroundDim(root, stageRoot, stage, chrome, backdropLayer, progress);
            stage.BuildCommunityStageChrome();
            Require(chrome.GetChildCount() == 7 && backdropLayer.GetChildCount() == 1 &&
                chrome.GetChildren().OfType<ColorRect>().First().Color == new Color(.35f, .35f, .4f), "editor default chrome unchanged");
            root.Free();
            GD.Print("GAMEPLAY_HUD_NATIVE PASS");
            GetTree().Quit();
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            GetTree().Quit(1);
        }
    }
    private static void CheckBackgroundDim(Node2D root, Node2D stageRoot, GameplayStageRenderer stage,
        Node2D chrome, Node2D backdropLayer, GameplayProgressBar progress)
    {
        stage.Position = new Vector2(0, 40);
        var settings = new GameSettings { BackgroundDimPercent = 100 };
        settings.ResetToDefaults();
        var dim = GameplayMain.CreateBackgroundDim(settings.BackgroundDimPercent);
        root.AddChild(dim);
        Require(dim.Color == new Color(0f, 0f, 0f, .5f) && dim.IsVisibleInTree() &&
            dim.GlobalPosition == Vector2.Zero && dim.Size == new Vector2(1920, 1080) &&
            dim.MouseFilter == Control.MouseFilterEnum.Ignore,
            "default Dim overlays half-transparent black across the logical viewport without intercepting input");
        Require(backdropLayer.Visible && EffectiveZ(backdropLayer) < EffectiveZ(dim),
            "stock backdrop is dimmed even when no Storyboard is attached");

        var lineNodes = chrome.GetChildren().OfType<ColorRect>().ToArray();
        var lineColors = lineNodes.Select(line => line.Color).ToArray();
        var fx = new Node2D { Name = "HitFxProbe", ZIndex = 2 };
        stage.NoteLayer.AddChild(fx);
        foreach (var percent in new[] { 0, 100 })
        {
            var endpoint = GameplayMain.CreateBackgroundDim(percent);
            root.AddChild(endpoint);
            Require(endpoint.Visible == (percent > 0) && endpoint.Color == new Color(0f, 0f, 0f, percent / 100f),
                "zero disables the draw; 100 overlays opaque black");
            Require(lineNodes.All(line => EffectiveZ(line) > EffectiveZ(endpoint)) &&
                EffectiveZ(stage.NoteLayer) > EffectiveZ(endpoint) && EffectiveZ(fx) > EffectiveZ(endpoint) &&
                EffectiveZ(progress) > EffectiveZ(endpoint) &&
                lineNodes.Select(line => line.Color).SequenceEqual(lineColors) &&
                stage.NoteLayer.Modulate == Colors.White && fx.Modulate == Colors.White && root.Modulate == Colors.White,
                "the effective Z of the lines, notes, gameplay effects and HUD is above Dim; foreground colors are untouched");
            endpoint.Free();
        }

        var performance = new Node2D();
        var video = new TextureRect();
        var sprite = new Sprite2D { Modulate = new Color(1f, .75f, .5f, .25f) };
        performance.AddChild(video);
        performance.AddChild(sprite);
        var replacementColor = new Color("#10131a");
        var fallback = stage.AttachStoryboard(performance, 40, replacementColor);
        var slot = stage.GetNode<Node2D>("StoryboardLayer");
        var bounds = slot.GetNode<Control>("StoryboardBounds");
        var replacement = bounds.GetNode<ColorRect>("OpaqueStoryboardBackdrop");
        Require(!backdropLayer.Visible && EffectiveZ(backdropLayer) < EffectiveZ(slot) &&
            EffectiveZ(replacement) < EffectiveZ(dim) && EffectiveZ(video) < EffectiveZ(dim) &&
            EffectiveZ(sprite) < EffectiveZ(dim) && slot.Modulate == Colors.White && replacement.Color == replacementColor &&
            sprite.Modulate == new Color(1f, .75f, .5f, .25f) && performance.GlobalPosition == Vector2.Zero &&
            bounds.ClipContents && bounds.Size == new Vector2(1920, 1080) && bounds.MouseFilter == Control.MouseFilterEnum.Ignore,
            "replacement, video and Storyboard drawings are all below Dim without local color or alpha modulation");
        performance.Hide();
        Require(replacement.IsVisibleInTree() && dim.IsVisibleInTree(), "Dim persists on the static replacement when media is unavailable");
        performance.Show();
        fallback(false);
        Require(backdropLayer.Visible && !slot.Visible && dim.IsVisibleInTree() && dim.Color.A == .5f,
            "falling back to the stock backdrop retains the same Dim");
        fallback(true);
        Require(!backdropLayer.Visible && slot.Visible && dim.IsVisibleInTree(), "seeking back restores the replacement without changing Dim");

        var keepStage = new GameplayStageRenderer { Position = new Vector2(0, 40) };
        stageRoot.AddChild(keepStage);
        keepStage.BuildCommunityStageChrome(40, gameplayHud: true);
        var keptPerformance = new Node2D();
        keepStage.AttachStoryboard(keptPerformance, 40, replacement: null);
        var keptBackdrop = keepStage.GetNode<Node2D>("CommunityStageBackdrop");
        Require(keptBackdrop.Visible && EffectiveZ(keptBackdrop) < EffectiveZ(keptPerformance) &&
            EffectiveZ(keptPerformance) < EffectiveZ(dim) &&
            !keepStage.HasNode("StoryboardLayer/StoryboardBounds/OpaqueStoryboardBackdrop"),
            "keep draws the original backdrop and Storyboard together below Dim");
        GD.Print("GAMEPLAY_BACKGROUND_DIM_NATIVE PASS");
    }

    private static int EffectiveZ(CanvasItem item) => item.ZIndex +
        (item.ZAsRelative && item.GetParent() is CanvasItem parent ? EffectiveZ(parent) : 0);

    private static void CheckStoryboardHud(GameplayHud hud, GameplayStageRenderer stage, Node2D top, Node2D bottom,
        Node2D chrome, GameplayHudPlate[] plates, GameplayHudPlate pause, GameplayBleedBar bar, ShaderMaterial shader,
        GameplayHudSnapshot state)
    {
        var source = StoryboardDocument.Parse("""
            storyboard 0
            hud "judgment-stats" clock="media-ms" {
                active from=1000 until=3000
                base "tint" "#FF00FF"
                track "opacity" {
                    key at=1000 value=0
                    key at=2000 value=1
                }
            }
            hud "bleed-health" clock="media-ms" {
                active from=1000 until=3000
                base "opacity" 0.25
                base "tint" "#00FF00"
            }
            hud "judgment-line-left" clock="media-ms" {
                active from=1000 until=3000
                base "opacity" 0
                base "tint" "#FF0000"
            }
            hud "judgment-line-center" clock="media-ms" {
                active from=1000 until=3000
                base "opacity" 0.25
                base "tint" "#FFFFFF"
            }
            hud "judgment-line-right" clock="media-ms" {
                active from=1000 until=3000
                base "opacity" 0.75
                base "tint" "#0000FF"
            }
            hud "difficulty-label" clock="media-ms" {
                active from=1000 until=3000
                base "opacity" 0.5
                base "tint" "#FFFF00"
            }
            """, "hud-check.uvsb");
        Require(source.Value is not null, $"HUD file parses: {source.Diagnostic}");
        var compiled = StoryboardSampler.Compile(source.Value!, new Dictionary<string, StoryboardTextureSize>());
        Require(compiled.Value is not null, $"HUD file compiles: {compiled.Diagnostic}");
        var settings = new GameSettings { BackgroundDimPercent = 0 };
        var adapter = new GameplayStoryboardHud(compiled.Value!, hud, stage, settings);
        var stats = plates.Where(p => p != pause).ToArray();
        var accents = stats.Select(p => p.Accent).ToArray();
        var statLabels = stats.Select(p => p.GetChildren().OfType<Label>().Single()).ToArray();
        var statInk = statLabels.Select(label => label.GetThemeColor("font_color")).ToArray();
        var topRules = top.GetChildren().OfType<ColorRect>().ToArray();
        var difficulty = bottom.GetNode<Label>("DifficultyLabel");
        var accent = bottom.GetNode<ColorRect>("DifficultyAccent");
        var song = bottom.GetNode<Label>("SongTitle");
        var stockAccent = accent.Color;
        var lines = chrome.GetChildren().OfType<ColorRect>().ToArray();
        var sides = lines.Where(p => p.Size.X == 4).OrderBy(p => p.Position.X).ToArray();
        var center = lines.Single(p => p.Size.X > 4);
        var positions = lines.Select(p => p.Position).ToArray();
        var baseSize = difficulty.Size;
        var basePosition = difficulty.Position;
        var pauseMod = pause.Modulate;

        hud.Update(state, 0); // The authored tint/alpha must not activate disabled BLEED.
        adapter.Sample(1.5);
        Require(!bar.Visible && stats.All(p => Mathf.IsEqualApprox(p.Modulate.A, .5f)),
            "only stock-visible HUD components respond; stats fade from the sampled media time");
        Require(stats.All(p => p.EffectiveAccent.IsEqualApprox(Colors.Magenta)) && pause.Modulate == pauseMod &&
            statLabels.Select(label => label.GetThemeColor("font_color")).SequenceEqual(statInk) && topRules.All(p => p.Modulate == Colors.White),
            "stats set plate accents but do not recolor text, pause or mode ornaments");
        Require(difficulty.Modulate.A == .5f && accent.Modulate.A == .5f && accent.Color.IsEqualApprox(Colors.Yellow) &&
            song.Modulate == Colors.White && difficulty.Size == baseSize && difficulty.Position == basePosition,
            "difficulty fades its text and stripe, not song title or layout");
        Require(sides[0].Color.A == 0 && center.Color.A == .25f && sides[1].Color.A == .75f &&
            lines.Select(p => p.Position).SequenceEqual(positions) && sides[1].Color.B > sides[1].Color.R,
            "three independent physical judgment lines retain their geometry even under Mirror");
        stage.SetJudgmentLineBrightness(Track.Right, 1); // Physical left remains hidden even when now lit by mirrored input.
        Require(sides[0].Color.A == 0 && sides[1].Color.A == .75f, "native brightness updates compose with authored opacity");

        hud.Update(state with { BleedEnabled = true, BleedHealth = 42 }, 0);
        Require(bar.Visible && Mathf.IsEqualApprox(shader.GetShaderParameter("u_health").AsSingle(), .42f) &&
            shader.GetShaderParameter("u_storyboard_opacity").AsSingle() == .25f &&
            shader.GetShaderParameter("u_storyboard_tint").AsVector4().IsEqualApprox(new Vector4(0, 1, 0, 1)),
            "BLEED style is independent of actual health and the stock visibility gate");

        adapter.Sample(3);
        Require(Stock(), "exact window end restores stock colors and opacity");
        adapter.Sample(1);
        Require(stats.All(p => p.Modulate.A == 0), "backward seek recomputes a hidden stat bar without replay");
        settings.StoryboardHudEnabled = false;
        adapter.Sample(1.5);
        Require(Stock() && settings.StoryboardEnabled && settings.BackgroundDimPercent == 0,
            "player opt-out restores game-owned styles without changing other storyboard controls");
        settings.StoryboardHudEnabled = true;
        adapter.Sample(1.5);
        adapter.Reset();
        Require(Stock(), "stopping an active overlay restores all six targets");
        GD.Print("STORYBOARD_HUD_NATIVE PASS");

        bool Stock() => stats.All(p => p.Modulate == Colors.White) && stats.Select(p => p.EffectiveAccent).SequenceEqual(accents) &&
            difficulty.Modulate == Colors.White && accent.Modulate == Colors.White && accent.Color == stockAccent &&
            lines.All(p => p.Color.A == 1) && shader.GetShaderParameter("u_storyboard_opacity").AsSingle() == 1 &&
            shader.GetShaderParameter("u_storyboard_tint").AsVector4().W == 0;
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
