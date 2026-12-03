using DynamiteUniverse.Storyboard.Sdk;
using DynamiteUniverse.Storyboard.Text;

namespace StoryboardSdkDemo;

internal static class TypographyMaterials
{
    internal sealed record Inputs(string Font, string Texture);
    internal readonly record struct Sample(string Id, double X, double Y);
    private static readonly InkColor White = new(229, 249, 255), Muted = new(148, 177, 204), Mint = new(90, 250, 210),
        Teal = new(15, 68, 96), Navy = new(30, 29, 88), Lilac = new(198, 166, 252), Amber = new(255, 195, 112), Rose = new(243, 119, 169);
    private static readonly TypeStyle Display = new(new("fonts/display.ttf"), 132, 2),
        Variable = new(new("fonts/variable.ttf"), 107, 2), Copy = new(new("fonts/book.otf"), 28), Heading = new(new("fonts/bold.otf"), 43);
    private const string BitmapPath = "art/ink-material.png";
    private const int ChapterMs = 6200;
    internal static int DurationMs => Views().Length * ChapterMs;

    internal static void Prepare(string project, Inputs inputs)
    {
        var suffix = Path.GetExtension(inputs.Font);
        if (!suffix.Equals(".ttf", StringComparison.OrdinalIgnoreCase) && !suffix.Equals(".otf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Material study expects a standalone .ttf or .otf variable font with wght values 400 / 650 / 900.");
        if (!Path.GetExtension(inputs.Texture).Equals(".png", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Material study expects a PNG texture.");
        Directory.CreateDirectory(Path.Combine(project, "art"));
        CopyInput(inputs.Font, "fonts/variable.ttf", 32);
        CopyInput(inputs.Texture, BitmapPath, 16);

        void CopyInput(string source, string relative, int limitMiB)
        {
            var info = new FileInfo(source);
            if (info.Length is 0 || info.Length > limitMiB * 1024L * 1024)
                throw new InvalidDataException($"Material study input size is not within {limitMiB} MiB: {source}");
            File.Copy(info.FullName, Path.Combine(project, relative));
        }
    }

    private static PaintLayer Spectrum(string id, GradientVector vector) => PaintLayer.Gradient(id, vector, GradientSpace.Line,
        new(0, new(16, 19, 85)), new(.24, new(93, 67, 218)), new(.44, new(79, 213, 244)),
        new(.52, new(235, 255, 250)), new(.71, new(247, 111, 164)), new(1, new(255, 182, 94)));

    private static TextLine Word(string id, string text, TypeStyle type, params PaintLayer[] paint) =>
        TextLine.Plain(id, text, type, PaintStack.BackToFront(paint)) with { Alignment = TextAlignment.Center, RasterScale = 2 };
    private static TextLine Label(string id, string text, bool heading = false) => TextLine.Plain(id, text, heading ? Heading : Copy,
        PaintStack.BackToFront(PaintLayer.Fill("ink", heading ? Mint : Muted))) with
        { Alignment = heading ? TextAlignment.Left : TextAlignment.Center };

    internal static TextLine[] Lines() =>
    [
        Label("title-1", "01  /  有方向的多色标渐变", true), Label("title-2", "02  /  真正的内描边", true),
        Label("title-3", "03  /  图片填充与适配", true), Label("title-4", "04  /  内置字芯质感", true),
        Label("title-5", "05  /  同一字体的可变字重", true),
        Word("gradient-x", "PRISM", Display, Spectrum("ink", GradientVector.Horizontal)),
        Word("gradient-diagonal", "PRISM", Display, Spectrum("ink", new(.16, .03, .87, .93))),
        Label("label-x", "水平  /  同一组 6 色标"), Label("label-diagonal", "斜向  /  同一组 6 色标"),
        Label("foot-1", "改变渐变方向，不改变字形、落点或外轮廓"),
        Word("stroke-none", "CORE", Display, PaintLayer.Fill("ink", Navy)),
        Word("stroke-inner", "CORE", Display, PaintLayer.Fill("ink", Navy), PaintLayer.InnerStroke("edge", Mint, 3)),
        Word("stroke-outer", "CORE", Display, PaintLayer.Stroke("edge", Mint, 3), PaintLayer.Fill("ink", Navy)),
        Label("label-none", "无描边"), Label("label-inner", "3 px  /  向内"), Label("label-outer", "3 px  /  向外"),
        Label("foot-2", "观察 O 的外轮廓和孔洞：内描边都留在原字墨范围内"),
        Word("bitmap-cover", "LUX", Display with { Size = 165 }, PaintLayer.Bitmap("ink", BitmapPath, BitmapFit.Cover, GradientSpace.Line)),
        Word("bitmap-contain", "LUX", Display with { Size = 165 }, PaintLayer.Fill("under", Navy),
            PaintLayer.Bitmap("ink", BitmapPath, BitmapFit.Contain, GradientSpace.Line)),
        Word("bitmap-stretch", "LUX", Display with { Size = 165 }, PaintLayer.Bitmap("ink", BitmapPath, BitmapFit.Stretch, GradientSpace.Line)),
        Label("label-cover", "Cover  /  铺满裁切"), Label("label-contain", "Contain  /  等比完整，底色留边"),
        Label("label-stretch", "Stretch  /  拉伸填满"), Label("foot-3", "同一张原创 PNG 裁进字芯，透明度也参与合成"),
        Pattern("grain", InkPattern.Grain, Teal, Mint, 2.6), Pattern("brushed", InkPattern.Brushed, Navy, Lilac, 3.6),
        Pattern("dots", InkPattern.Dots, new(60, 23, 74), Rose, 15), Pattern("scanlines", InkPattern.Scanlines, Teal, Mint, 10),
        Pattern("glint", InkPattern.Glint, new(53, 33, 104), White, 56),
        Label("label-grain", "细颗粒"), Label("label-brushed", "拉丝"), Label("label-dots", "网点"),
        Label("label-scanlines", "扫描线"), Label("label-glint", "窄高光"),
        Label("foot-4", "每种质感都能调颜色、间距和强度；仍可叠描边或投影"),
        Weight("weight-400", 400), Weight("weight-650", 650), Weight("weight-900", 900),
        Label("label-400", "wght 400"), Label("label-650", "wght 650"), Label("label-900", "wght 900"),
        Label("foot-5", "同一个文件、同一字号；使用字体实际轴坐标，重新整形与栅格化"),
    ];

    private static TextLine Pattern(string id, InkPattern mode, InkColor baseColor, InkColor accent, double period) =>
        Word(id, "HX", Display with { Size = 126 }, PaintLayer.Shadow("shadow", new(5, 10, 36, 180), 3, 5, 3),
            PaintLayer.Pattern("ink", mode, baseColor, accent, period, .9, GradientSpace.Line),
            PaintLayer.InnerStroke("detail", new(221, 249, 255, 125), 1.15));
    private static TextLine Weight(string id, int value) =>
        Word(id, "AXIS", Variable.WithAxes(new FontAxis("wght", value)), PaintLayer.Fill("ink", White));

    private static Sample[][] Views() =>
    [
        [new("gradient-x", 570, 493), new("gradient-diagonal", 1350, 493), new("label-x", 570, 607), new("label-diagonal", 1350, 607)],
        Columns("stroke-none", "stroke-inner", "stroke-outer", "label-none", "label-inner", "label-outer"),
        Columns("bitmap-cover", "bitmap-contain", "bitmap-stretch", "label-cover", "label-contain", "label-stretch"),
        [new("grain", 370, 482), new("brushed", 665, 482), new("dots", 960, 482), new("scanlines", 1255, 482), new("glint", 1550, 482),
            new("label-grain", 370, 607), new("label-brushed", 665, 607), new("label-dots", 960, 607), new("label-scanlines", 1255, 607), new("label-glint", 1550, 607)],
        Columns("weight-400", "weight-650", "weight-900", "label-400", "label-650", "label-900"),
    ];
    private static Sample[] Columns(string a, string b, string c, string la, string lb, string lc) =>
        [new(a, 451, 493), new(b, 960, 493), new(c, 1469, 493), new(la, 451, 607), new(lb, 960, 607), new(lc, 1469, 607)];

    internal static void Stage(AssetRegistry assets, SceneBuilder scene, BakedText baked)
    {
        scene.Backdrop(Backdrop.Replace(new(12, 23, 40)));
        var views = Views();
        for (var index = 0; index < views.Length; index++)
        {
            var chapter = index + 1;
            var start = MediaMs.At(index * ChapterMs);
            var end = MediaMs.At(chapter * ChapterMs);
            var g = scene.Media.Group($"material-{chapter}").Active(start, end);
            Box("panel", 166, 179, 1588, 629, new(24, 39, 66), -8);
            Box("line", 166, 179, 1588, 2, new(53, 90, 122), -6);
            Box("tab", 166, 179, 173 + index * 45, 5, new(105, 209, 212), -5);
            Box("key", 222, 529, 1476, 1, new(41, 65, 96), -5);
            Box("foot", 222, 669, 1476, 1, new(53, 90, 122), -5);
            Place(new($"title-{chapter}", 222, 271)); Place(new($"foot-{chapter}", 960, 744));
            foreach (var entry in views[index]) Place(entry);

            void Place(Sample entry) => baked.Place(assets, g, entry.Id, $"lab-{entry.Id}", new(entry.X, entry.Y), start, end);
            void Box(string id, double x, double y, double w, double h, Rgb color, int order) =>
                g.Rect($"material-{chapter}-{id}", w, h, order).Active(start, end).Pivot(0, 0).Position(x, y).Tint(color);
        }
    }
}
