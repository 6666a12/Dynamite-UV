using DynamiteUniverse.Storyboard.Sdk;
using DynamiteUniverse.Storyboard.Text;

namespace StoryboardSdkDemo;

internal static class TypographyGallery
{
    private static readonly InkColor Ink = new(237, 251, 255);
    private static readonly InkColor Mint = new(96, 255, 213);
    private static readonly InkColor Gold = new(255, 210, 132);
    private static readonly InkColor Violet = new(175, 151, 255);
    private static readonly InkColor Aqua = new(38, 214, 255);
    private static readonly InkColor Muted = new(149, 188, 204);
    private static readonly FontFace Book = new("fonts/book.otf"), Bold = new("fonts/bold.otf"), Display = new("fonts/display.ttf");
    private const string Generated = "generated";
    private const int ChapterMs = 5500;

    internal static async Task<int> RunAsync(string destination, string python, string[] args, bool assetsOnly = false,
        TypographyMaterials.Inputs? materials = null)
    {
        if (args.Length is not (0 or 3)) { Console.Error.WriteLine("Supply either no font paths or three static local font files (regular, bold, display)."); return 2; }
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; cancel.Cancel(); };
        Console.CancelKeyPress += onCancel;
        string? scratch = null;
        try
        {
            var root = Directory.GetCurrentDirectory();
            var tool = Path.Combine(root, "tools", "storyboard-text", "bake.py");
            var defaults = new[] { "SourceHanSansCN-Regular.otf", "SourceHanSansCN-Bold.otf", "SpaceGrotesk-Medium.ttf" };
            var inputFonts = args.Length == 3 ? args : defaults.Select(n => Path.Combine(root, "editor", "assets", "fonts", n)).ToArray();
            var output = Path.GetFullPath(destination);
            if (File.Exists(output) || Directory.Exists(output)) throw new IOException($"Output already exists: {output}");
            var parent = Path.GetDirectoryName(output) ?? throw new ArgumentException("Output needs a parent directory.");
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
            // Same-volume private source also lets assets-only publication use an atomic directory move.
            scratch = Path.Combine(parent, ".uv-typography-gallery-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            var project = BuildDirectories.PhysicalPath(Directory.CreateDirectory(Path.Combine(scratch, "project")).FullName);
            var fontDir = Directory.CreateDirectory(Path.Combine(project, "fonts")).FullName;
            FontFace[] faces = [Book, Bold, Display];
            for (var i = 0; i < faces.Length; i++)
            {
                var path = Path.GetFullPath(inputFonts[i]);
                if (Path.GetExtension(path).ToLowerInvariant() is not (".otf" or ".ttf"))
                    throw new ArgumentException($"Use a local .ttf or .otf font: {path}");
                var size = new FileInfo(path).Length;
                if (size is <= 0 or > 32 * 1024 * 1024) throw new ArgumentException($"Invalid font size: {path}");
                File.Copy(path, Path.Combine(fontDir, Path.GetFileName(faces[i].ProjectPath)), overwrite: false);
            }
            if (materials is not null) TypographyMaterials.Prepare(project, materials);
            var baked = await TextBake.RunAsync(project, Generated, new(Path.GetFullPath(python), tool),
                materials is null ? Lines() : TypographyMaterials.Lines(), cancel.Token);
            if (materials is null)
                Console.WriteLine($"Mixed layout advance={baked.Metrics("mixed").Advance:F2}; ink={baked.Metrics("mixed").InkBounds}");
            if (assetsOnly)
            {
                Directory.Move(Path.Combine(project, Generated), output);
                Console.WriteLine($"Baked typography assets: {output}");
                return 0;
            }
            var pack = Directory.CreateDirectory(Path.Combine(scratch, "pack")).FullName;
            DemoInput.Write(project, pack, typography: true, materials: materials is not null);
            var result = StoryboardBuild.Run(new(project, output, Seed: 2026, Binding: new(pack, DemoInput.ChartId)),
                (ctx, scene) =>
                {
                    if (materials is null) Stage(ctx.Assets, scene, baked);
                    else TypographyMaterials.Stage(ctx.Assets, scene, baked);
                }, cancel.Token);
            foreach (var diagnostic in result.Diagnostics) Console.Error.WriteLine($"{diagnostic.Phase}: {diagnostic.Detail}");
            if (result.Output is null) return result.Status == BuildStatus.Cancelled ? 130 : 1;
            Console.WriteLine($"Typography gallery: {result.Output.RootDirectory}");
            return 0;
        }
        catch (OperationCanceledException) { return 130; }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or TimeoutException or System.ComponentModel.Win32Exception)
        { Console.Error.WriteLine(error.Message); return 1; }
        finally
        {
            Console.CancelKeyPress -= onCancel;
            if (scratch is not null && Directory.Exists(scratch))
                try { BuildDirectories.Cleanup(scratch); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Console.Error.WriteLine(error.Message); }
        }
    }

    private static PaintStack Face(InkColor color) => PaintStack.BackToFront(PaintLayer.Fill("face", color));
    private static TextLine Plain(string id, string text, double px, InkColor color, FontFace? font = null,
        TextAlignment align = TextAlignment.Center, double tracking = 0, int scale = 1) =>
        TextLine.Plain(id, text, new(font ?? Book, px, tracking), Face(color)) with { Alignment = align, RasterScale = scale };

    private static IReadOnlyList<TextLine> Lines()
    {
        var theme = PaintStack.BackToFront(PaintLayer.Shadow("shadow", new(15, 30, 97, 250), 5, 9, 3),
            PaintLayer.Stroke("rim", new(126, 102, 220), 7), PaintLayer.Stroke("key", new(224, 246, 255), 2),
            PaintLayer.Fill("face", Ink));
        var font = new TypeStyle(Display, 88, 1);
        var gradientTokens = new[] { new TextSpan("beam", "BEAM    "), new TextSpan("signal", "SIGNAL") };
        var gradient = PaintLayer.Gradient("face", Mint, Violet);
        var reveal = PaintStack.BackToFront(
            PaintLayer.Shadow("shadow", new(75, 95, 233, 225), 11, 13, 3) with { Independent = true },
            PaintLayer.Stroke("rim", new(160, 111, 255), 7) with { Independent = true },
            PaintLayer.Stroke("key", new(240, 252, 255), 2) with { Independent = true },
            PaintLayer.Gradient("face", Mint, Aqua) with { Independent = true });
        var localFill = PaintStack.BackToFront(PaintLayer.Glow("local-halo", new(43, 153, 255, 250), 7),
            PaintLayer.Fill("face", Ink));
        return
        [
            Plain("header-1", "01  /  字体混排", 43, Mint, Bold, TextAlignment.Left),
            Plain("header-2", "02  /  外观层栈与局部覆写", 43, Mint, Bold, TextAlignment.Left),
            Plain("header-3", "03  /  独立图层与入场", 43, Mint, Bold, TextAlignment.Left),
            Plain("header-4", "04  /  渐变坐标", 43, Mint, Bold, TextAlignment.Left),
            Plain("header-5", "05  /  整行背层与局部辉光", 43, Mint, Bold, TextAlignment.Left),
            Plain("header-6", "06  /  中英双行与不同对齐", 43, Mint, Bold, TextAlignment.Left),
            Plain("header-7", "07  /  正常、置后与置前", 43, Mint, Bold, TextAlignment.Left),
            Plain("eyebrow", "LUMEN TYPE FOUNDRY     /     UV STORYBOARD SDK", 26, Muted, Display, TextAlignment.Left, 2.5),
            new TextLine("mixed", new(Book, 62), Face(Ink), new("book", "光的 "),
                new("display", "PRISM", new(Display, 128, 4, -9), Face(Mint)),
                new("bold", " 回声", new(Bold, 79), Face(Gold))) { Alignment = TextAlignment.Center, RasterScale = 2 },
            Plain("caption-1", "同一行：本地 OTF 常规 62  /  TTF 128 · 字距 4 · 基线 -9  /  OTF 粗体 79", 35, Ink),
            Plain("sub-1", "细线 = 行基线；中间字体向上微调，其余字不另算位置", 27, Muted),
            new TextLine("theme-a", new(Display, 78, 2), theme, new TextSpan("word", "SPECTRA")) { Alignment = TextAlignment.Center },
            new TextLine("theme-b", new(Display, 78, 2), theme,
                new TextSpan("word", "SPECTRA", Paint: theme.Remove("key").InsertBefore("rim",
                    PaintLayer.Stroke("register", new(245, 127, 152), 5, -5, -3)).Replace("face", PaintLayer.Gradient("face", Mint, Violet)))) { Alignment = TextAlignment.Center },
            Plain("label-a", "A  /  投影 + 双描边 + 纯色字芯", 34, Ink),
            Plain("label-b", "B  /  删除内描边 · 插入错位印版 · 渐变字芯", 31, Ink),
            Plain("sub-2", "同一套主题：局部用层 ID 删除、插入、替换；其余层继承", 28, Muted),
            new TextLine("reveal", new(Display, 128, 6), reveal, new TextSpan("word", "IGNITION"))
            { Alignment = TextAlignment.Center, Back = PaintStack.BackToFront(PaintLayer.Glow("bloom", new(50, 219, 255, 235), 14) with { Independent = true }) },
            Plain("cue-shadow", "1   投影", 33, Ink), Plain("cue-rim", "2   外描边", 33, Violet),
            Plain("cue-key", "3   内描边", 33, Ink), Plain("cue-face", "4   渐变字芯", 33, Mint), Plain("cue-glow", "5   整行辉光", 33, Aqua),
            Plain("sub-3", "每一层都有独立轨道；轮廓先到，字芯随后亮起", 30, Muted),
            new TextLine("gradient-span", font, PaintStack.BackToFront(gradient), gradientTokens) { Alignment = TextAlignment.Center },
            new TextLine("gradient-line", font, PaintStack.BackToFront(PaintLayer.Gradient("face", Mint, Violet, GradientSpace.Line)), gradientTokens) { Alignment = TextAlignment.Center },
            Plain("label-span", "分段坐标：渐变在每段重启", 33, Ink), Plain("label-line", "整行坐标：渐变跨过空格不中断", 33, Ink),
            Plain("sub-4", "相同文案、相同色标；只替换坐标空间", 28, Muted),
            new TextLine("glow-wide", new(Display, 99, 2), Face(Ink), new TextSpan("off", "FAR "), new TextSpan("on", "LIGHT"))
            { Alignment = TextAlignment.Center, Back = PaintStack.BackToFront(PaintLayer.Glow("haze", new(44, 163, 255, 255), 10)) },
            new TextLine("glow-local", new(Display, 99, 2), Face(Ink), new TextSpan("off", "FAR "), new TextSpan("on", "LIGHT", Paint: localFill))
            { Alignment = TextAlignment.Center },
            Plain("label-wide", "按整行笔画并集做背层辉光", 31, Ink), Plain("label-local", "只给后一个片段加局部辉光", 31, Ink),
            Plain("sub-5", "字芯未移位：改变合成范围，不改变布局", 28, Muted),
            new TextLine("closing-primary", new(Bold, 112), theme.Replace("face", PaintLayer.Gradient("face", Mint, Violet, GradientSpace.Line)),
                new TextSpan("title", "在光之中")) { Alignment = TextAlignment.Left, RasterScale = 2 },
            Plain("closing-secondary", "A   SIGNAL   IN   THE   DARK", 53, Ink, Display, TextAlignment.Right, 3),
            Plain("caption-6", "两行分别用不同字面、基线与锚点  /  主标以 2× 栅格烘焙", 31, Muted),
            Plain("order-base", "INK", 118, Ink, Display, tracking: 3),
            Plain("order-back", "INK", 118, Ink, Display, tracking: 3) with
            { Back = PaintStack.BackToFront(PaintLayer.Shadow("print", new(251, 116, 166, 235), 15, -10)) },
            Plain("order-front", "INK", 118, Ink, Display, tracking: 3) with
            { Front = PaintStack.BackToFront(PaintLayer.Shadow("print", new(251, 116, 166, 235), 15, -10) with { Independent = true }) },
            Plain("order-label-base", "原字芯", 32, Ink), Plain("order-label-back", "偏移色层在字芯后", 32, Ink),
            Plain("order-label-front", "同一色层在字芯前", 32, Ink),
            Plain("sub-7", "三组使用相同字形和基线；最右一组只淡入前层，不改变字芯", 28, Muted),
        ];
    }

    private static void Stage(AssetRegistry assets, SceneBuilder scene, BakedText text)
    {
        scene.Backdrop(Backdrop.Replace(new(17, 28, 48)));
        var palettes = new Rgb[] { new(45, 116, 133), new(78, 75, 144), new(32, 129, 122),
            new(70, 89, 155), new(44, 111, 169), new(93, 78, 147), new(132, 64, 118) };
        for (var i = 1; i <= palettes.Length; i++)
        {
            var start = (i - 1) * ChapterMs;
            var end = i * ChapterMs;
            var g = scene.Media.Group($"gallery-{i}");
            var accent = palettes[i - 1];
            Panel("base", 168, 170, 1584, 640, new(28, 44, 68), opacity: .85, order: -10);
            Panel("ruler", 168, 170, 1584, 3, accent, order: -9);
            Panel("tab", 168, 170, 145 + i * 34, 6, new(105, 213, 216), order: -8);
            Panel("footer", 212, 673, 1496, 1, accent, order: -9);
            Panel("rail-l", 168, 170, 2, 640, accent, opacity: .7, order: -9);
            Panel("rail-r", 1750, 170, 2, 640, accent, opacity: .7, order: -9);
            for (var mark = 0; mark < 11; mark++)
                Panel($"mark-{mark}", 1200 + mark * 44, 176, 2, 9 + (mark % 5 == 0 ? 7 : 0), accent, order: -8);
            Caption("eyebrow", 222, 233);
            Caption($"header-{i}", 222, 296);
            switch (i)
            {
                case 1:
                    Panel("baseline", 359, 472, 1202, 2, accent, order: -5);
                    Caption("mixed", 960, 472);
                    Caption("caption-1", 960, 573); Caption("sub-1", 960, 730);
                    break;
                case 2:
                    Panel("split", 959, 353, 2, 264, accent, order: -5);
                    Caption("theme-a", 559, 486); Caption("theme-b", 1361, 486);
                    Caption("label-a", 559, 583); Caption("label-b", 1361, 583); Caption("sub-2", 960, 731);
                    break;
                case 3:
                    var title = Caption("reveal", 960, 507);
                    Fade(title.Layer(TextLayerKey.InSpan("word", "shadow")), 210);
                    Fade(title.Layer(TextLayerKey.InSpan("word", "rim")), 860);
                    Fade(title.Layer(TextLayerKey.InSpan("word", "key")), 1510);
                    Fade(title.Layer(TextLayerKey.InSpan("word", "face")), 2220);
                    Fade(title.Layer(TextLayerKey.Back("bloom")), 2900);
                    Caption("cue-shadow", 382, 614, 210); Caption("cue-rim", 671, 614, 860);
                    Caption("cue-key", 960, 614, 1510); Caption("cue-face", 1249, 614, 2220);
                    Caption("cue-glow", 1538, 614, 2900); Caption("sub-3", 960, 730);
                    break;
                case 4:
                    Panel("split", 1185, 342, 2, 263, accent, order: -5);
                    Caption("gradient-span", 722, 427); Caption("label-span", 1440, 425);
                    Caption("gradient-line", 722, 570); Caption("label-line", 1440, 568);
                    Caption("sub-4", 960, 730);
                    break;
                case 5:
                    Panel("split", 959, 353, 2, 264, accent, order: -5);
                    Caption("glow-wide", 559, 481); Caption("glow-local", 1361, 481);
                    Caption("label-wide", 559, 583); Caption("label-local", 1361, 583); Caption("sub-5", 960, 730);
                    break;
                case 6:
                    Caption("closing-primary", 405, 487).Group.Move(M(start), M(start + 650), new(375, 487), new(405, 487), Ease.SineOut);
                    Caption("closing-secondary", 1515, 594, 600).Group.Move(M(start + 600), M(start + 1120), new(1545, 594), new(1515, 594), Ease.SineOut);
                    Panel("left-anchor", 405, 358, 2, 245, accent, order: -6);
                    Panel("right-anchor", 1515, 358, 2, 245, accent, order: -6);
                    Caption("caption-6", 960, 730);
                    break;
                case 7:
                    Panel("split-l", 719, 353, 2, 264, accent, order: -5);
                    Panel("split-r", 1199, 353, 2, 264, accent, order: -5);
                    Caption("order-base", 480, 487); Caption("order-back", 960, 487);
                    Fade(Caption("order-front", 1440, 487).Layer(TextLayerKey.Front("print")), 900);
                    Caption("order-label-base", 480, 583); Caption("order-label-back", 960, 583);
                    Caption("order-label-front", 1440, 583); Caption("sub-7", 960, 730);
                    break;
            }
            continue;

            PlacedText<MediaMs, MsDuration> Caption(string id, double x, double y, int delay = 0) =>
                text.Place(assets, g, id, $"type-{i}-{id}", new(x, y), M(start + delay), M(end), order: 2);
            void Panel(string id, double x, double y, double w, double h, Rgb color, double opacity = 1, int order = 0) =>
                g.Rect($"gallery-{i}-{id}", w, h, order).Active(M(start), M(end)).Pivot(0, 0).Position(x, y).Tint(color).Opacity(opacity);
            void Fade(SpriteBuilder<MediaMs> sprite, int offset) =>
                sprite.Opacity(0).Fade(M(start + offset), M(start + offset + 280), 0, 1, Ease.SineOut);
        }
    }

    private static MediaMs M(int time) => MediaMs.At(time);
}
