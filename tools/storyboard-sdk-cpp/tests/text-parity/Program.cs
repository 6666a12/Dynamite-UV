using System.Security.Cryptography;
using System.Text;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Sdk;
using DynamiteUniverse.Storyboard.Text;

const string KnownLongChild = "text-layer:7f20bb65edb03b17"; // FNV-1a of the exact UTF-8 child ID in this fixture.
var longId = new string('界', 107) + ":𠮷";
string[] ids = [longId, "sub:title", "repeat:verse"];
if (args is ["build", var project, var output, var python, var fixture])
{
    var tool = new TextToolchain(python, fixture);
    var line = TextLine.Plain("caption", "A", new(new("font.ttf"), 12),
        PaintStack.BackToFront(PaintLayer.Fill("independent-very-long", new(1, 2, 3)) with {Independent = true})) with
        { Back = PaintStack.BackToFront(PaintLayer.Fill("a", new(3, 2, 1)) with {Independent = true}), RasterScale = 2 };
    foreach (var name in new[] { "aux", "Con", "PRN", "nul", "coM0", "LpT9" })
    {
        try { await TextBake.RunAsync(project, name, tool, [line]); }
        catch (ArgumentException ex) when (ex.Message.Contains("Reserved device name")) { continue; }
        throw new InvalidOperationException($"Accepted reserved output directory: {name}");
    }
    var verse = await TextBake.RunAsync(project, "Verse", tool, [line]);
    var chorus = await TextBake.RunAsync(project, "Chorus", tool, [line]);
    var build = StoryboardBuild.Run(new(project, output), (ctx, scene) =>
    {
        var frag = scene.Media.Fragment("caption-fragment", MsDuration.Of(60), body =>
            verse.Place(ctx.Assets, body, "caption", "fragment-text", new(30, 10), MediaMs.At(10), MediaMs.At(40)));
        scene.Media.Place("fragment-copy", frag, MediaMs.At(500));
        scene.Media.Clip("inline-text-clip", MediaMs.At(600), MsDuration.Of(60), body =>
            chorus.Place(ctx.Assets, body, "caption", "inline-text", new(40, 10), MediaMs.At(10), MediaMs.At(40)));
        for (int i = 0; i < 3; ++i)
        {
            var text = (i == 1 ? chorus : verse).Place(ctx.Assets, scene.Media, "caption", ids[i],
                new(20 + i, 40), MediaMs.At(100 + i*100), MediaMs.At(200 + i*100));
            text.Layer(TextLayerKey.InSpan("text", "independent-very-long")).Opacity(.25);
            text.Group.Rect($"marker:{i}", 3, 4, 2).Active(MediaMs.At(0), MediaMs.At(1000));
        }
    });
    Check(build.Output != null, string.Join("\n", build.Diagnostics));
}
else if (args is ["verify", var managed, var native])
{
    var a = Load(managed); var b = Load(native);
    foreach (double at in new[] {.100, .200, .300, .400}.SelectMany(t => new[] { Math.BitDecrement(t), t, Math.BitIncrement(t) }))
    {
        List<StoryboardDrawItem> left = [], right = [];
        a.Sample(at, left); b.Sample(at, right);
        Check(left.SequenceEqual(right), $"sample mismatch at {at:R}: {string.Join(",", right.Select(d => d.Id))}");
        int i = at < .1 || at >= .4 ? -1 : at < .2 ? 0 : at < .3 ? 1 : 2;
        Check(left.Count == (i < 0 ? 0 : 3), $"group/marker half-open interval at {at:R}");
        if (i < 0) continue;
        var ink = left[0]; var face = left[1];
        Check(ink.Id == ids[i] + ":back::a" && face.Id == (i == 0 ? KnownLongChild : ids[i] + ":span:text:independent-very-long") &&
              left[2].Id == $"marker:{i}", "draw order, UTF-16 ID boundary, Unicode hash, and unbounded marker");
        Check(ink.Transform.M31 == 15.5f+i && ink.Transform.M32 == 43 && face.Transform.M31 == 21.5f+i && face.Transform.M32 == 34 &&
              ink.Transform.M11 == .5f && ink.Transform.M22 == .5f && face.Transform.M11 == .5f && face.Transform.M22 == .5f && face.Opacity == .25f,
              "anchor, offsets, inverse raster scale and independent handle");
        var dir = i == 1 ? "Chorus" : "Verse";
        var leaf = Path.GetFileName(Directory.GetFiles(Path.Combine(managed, "assets", dir), "*.png").Single());
        var expected = DigestId(dir + "/" + leaf);
        Check(ink.Image?.AssetId == expected && face.Image == ink.Image, "exact path asset identity and repeated reference");
    }
    foreach (var (ms, on, x) in new[] { (509, false, 30), (510, true, 30), (539, true, 30), (540, false, 30),
                                         (609, false, 40), (610, true, 40), (639, true, 40), (640, false, 40) })
    {
        List<StoryboardDrawItem> left = [], right = [];
        a.Sample(ms / 1000d, left); b.Sample(ms / 1000d, right);
        Check(left.SequenceEqual(right) && left.Count == (on ? 2 : 0) && (!on || left[0].Transform.M31 == x - 4.5f),
            $"text inside local fragment/clip body at {ms}ms");
    }
    Console.WriteLine("PASS: managed/native text paths, fragment/inline clip, repeated placement, Unicode IDs, offsets, scale, order and group window");
}
else throw new ArgumentException("Expected build <project> <output> <python> <fixture> or verify <managed> <native>");

static StoryboardSampler Load(string root)
{
    var name = Path.Combine(root, "scene.uvsb");
    var doc = StoryboardDocument.Parse(File.ReadAllText(name), name).Value ?? throw new InvalidDataException(name);
    Check(doc.Assets.Count == 2, "one declaration per exact relative PNG path, not per placement or per bitmap");
    foreach (var (id, path) in doc.Assets)
        Check(path.StartsWith("assets/", StringComparison.Ordinal) && id == DigestId(path[7..]) && File.Exists(Path.Combine(root, path)), "registered path/hash");
    var result = StoryboardSampler.Compile(doc, doc.Assets.ToDictionary(x => x.Key, _ => new StoryboardTextureSize(2, 2)));
    return result.Value ?? throw new InvalidDataException(result.Diagnostic?.ToString());
}
static string DigestId(string path) => "text-png:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
static void Check(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
