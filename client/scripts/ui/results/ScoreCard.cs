using Godot;
using static DynamiteUniverse.Ui.Ink;

namespace DynamiteUniverse.Ui;

// The export has its own viewport: no drawer, transient grade, controls or platform overlays.
internal sealed partial class ScoreCard : Node2D
{
    internal ResultScreenData Data = null!;
    internal Texture2D Grade = null!;
    internal Finish Look = null!;
    internal Texture2D Cover = null!;
    public override void _Draw()
    {
        var p = new Paint(this); var d = Data;
        p.Cut(new(0, 0, 1920, 1080), 0, Look.Body, Navy);
        p.Quad(V(0, 0), V(946, 0), V(546, 1080), V(0, 1080),
            Look.Paper.Lightened(.06f), Look.Paper, Look.Paper.Darkened(.22f), Look.Paper);
        p.Line(938, 0, 538, 1080, White.A(.56f), 2);
        p.Type("DYNAMITE   /   UNIVERSE", 76, 100, 31, Navy, 716, Display, 0, .12f);
        p.Image(Grade, new(80, 173, 602, 641));
        p.Type(d.Track.DifficultyText, 76, 963, 37, Navy, 462, Bold);
        p.Image(Cover, new(949, 90, 155, 155), cover: true);
        p.Type(d.Track.SongTitle, 1140, 143, 49, White, 687);
        p.Type(d.Track.Artist, 1140, 212, 29, Steel, 692);
        p.Type(d.Mode, 950, 310, 27, Steel, 890);
        p.Type(d.Score.Score.ToString("N0"), 920, 450, 112, White, 908, Display, slant: .14f);
        p.Type($"CLEAR   {d.Score.Acc:F2}%", 950, 581, 34, Cyan, 442);
        p.Type($"MAX COMBO   {d.Score.MaxCombo:N0}", 1414, 581, 34, Cyan, 428);
        p.Line(952, 664, 1833, 664, Steel.A(.44f));
        for (int j = 0; j < 4; j++)
        {
            float x = 950 + j * 225;
            p.Type(ResultScreen.Grades[j], x, 744, 24, ResultScreen.Hues[j]);
            p.Type(d.Count(j).ToString("N0"), x, 815, 47, White, 203);
        }
        p.Type(d.OutcomeText, 950, 966, 38, d.Accent, 840);
        if (d.Failure) p.Type(ResultScreen.ProgressText(d), 1839, 965, 28, White, 477, align: 1);
        else if (!d.Auto && d.NewRecord && d.Score.Score > 0) p.Type("NEW RECORD", 1839, 965, 25, Gold, 345, Display, 1, .17f);
    }
    internal static async Task<byte[]> RenderPng(Node owner, ResultScreenData data, Texture2D grade, Texture2D cover, Finish theme)
    {
        var viewport = new SubViewport
        {
            Size = new(1920, 1080),
            Msaa2D = MenuRuntime.Current.MenuSamples,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.LinearWithMipmaps,
            Disable3D = true,
            GuiDisableInput = true,
            TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        owner.AddChild(viewport);
        viewport.AddChild(new ScoreCard { Data = data, Grade = grade, Cover = cover, Look = theme });
        try
        {
            await owner.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!IsInstanceValid(viewport) || !viewport.IsInsideTree()) throw new OperationCanceledException();
            using var image = viewport.GetTexture().GetImage();
            if (image == null || image.IsEmpty()) throw new IOException("生成成绩图失败");
            byte[] bytes = image.SavePngToBuffer();
            return bytes.Length > 0 ? bytes : throw new IOException("图片编码失败");
        }
        finally { if (IsInstanceValid(viewport)) viewport.QueueFree(); }
    }
}
