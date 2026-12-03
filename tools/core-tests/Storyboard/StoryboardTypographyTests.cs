using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Text;

namespace CoreTests;

internal static class StoryboardTypographyTests
{
    internal static void Model(Action<bool, string> check)
    {
        var shadow = PaintLayer.Shadow("shadow", new(10, 20, 30), 3, 7, 2);
        var outer = PaintLayer.Stroke("outer", new(128, 0, 255), 9);
        var inner = PaintLayer.Stroke("inner", new(240, 250, 255), 3);
        var face = PaintLayer.Fill("face", new(255, 255, 255));
        var baseTheme = PaintStack.BackToFront(shadow, outer, inner, face);
        var accent = PaintLayer.Gradient("face", new(43, 180, 255), new(244, 175, 255), GradientSpace.Line) with { Independent = true };
        var patch = baseTheme.Remove("inner").InsertBefore("outer", inner with { Independent = true })
            .Replace("face", accent).InsertAfter("shadow", PaintLayer.Glow("glow", new(70, 150, 240), 4));
        check(baseTheme.Layers.SequenceEqual([shadow, outer, inner, face]) &&
            patch.Layers.Select(x => x.Id).SequenceEqual(["shadow", "glow", "inner", "outer", "face"]) &&
            patch.Layers[^1].Independent && patch.Layers[^1].Space == GradientSpace.Line && patch.Layers[^1].Kind == PaintKind.Gradient,
            "Typography: immutable layer ID patches preserve duplicates of a type and ordering");
        check(Reject(() => baseTheme.Remove("missing")) && Reject(() => baseTheme.InsertAfter("face", shadow)) &&
            Reject(() => baseTheme.Replace("face", shadow)) && Reject(() => PaintLayer.Fill("__baked-hidden", default)) &&
            Reject(() => PaintLayer.Shadow("s", default, double.NaN, 0)),
            "Typography: missing/duplicate/reserved layers and invalid metrics fail explicitly");
        var type = new TypeStyle(new("fonts/design.ttf"), 48);
        FontAxis[] axes = [new("wght", 650.5), new("WDH ", 104)];
        var variant = type.WithAxes(axes);
        axes[0] = new("wght", 400);
        check(type.Axes.Count == 0 && variant.Axes[0] == new FontAxis("wght", 650.5) && variant.WithAxes().Axes.Count == 0 &&
            Reject(() => type.WithAxes(new FontAxis("wght", 1), new FontAxis("wght", 2))) &&
            Reject(() => type.WithAxes(new FontAxis("wght", double.NaN))), "Typography: font coordinates immutable and structurally strict");
        GradientStop[] stops = [new(0, new(0, 0, 0)), new(.3, new(0, 200, 255)), new(1, new(255, 255, 255))];
        var gradient = PaintLayer.Gradient("face", new(0, 0, 1, 1), GradientSpace.Line, stops);
        stops[1] = new(.7, default);
        check(gradient.Stops?[1].At == .3 && gradient.Vector == new GradientVector(0, 0, 1, 1) &&
            PaintLayer.InnerStroke("rim", default, 2).Kind == PaintKind.InnerStroke &&
            PaintLayer.Bitmap("bitmap", "art/ink.png", BitmapFit.Contain).Fit == BitmapFit.Contain &&
            PaintLayer.Pattern("grain", InkPattern.Grain, default, default, 8, .5).Strength == .5 &&
            Reject(() => PaintLayer.Gradient("face", default, GradientSpace.Line, stops)) &&
            Reject(() => PaintLayer.Gradient("face", GradientVector.Horizontal, GradientSpace.Line, stops[0], stops[1], stops[1], stops[2])) &&
            Reject(() => PaintLayer.InnerStroke("rim", default, 0)) &&
            Reject(() => PaintLayer.Bitmap("bitmap", "../ink.png")) &&
            Reject(() => PaintLayer.Pattern("dots", InkPattern.Dots, default, default, 0)),
            "Typography: immutable expanded paint and invalid author options never silently downgrade");
    }

    internal static void Gallery(string gallery, Action<bool, string> check)
    {
        var sampler = StoryboardAuthorSampleTests.Load(gallery, "switchyard");
        var begin = Sample(.7);
        var mixed = begin.Where(d => d.Id.StartsWith("type-1-mixed:", StringComparison.Ordinal)).ToArray();
        check(mixed is { Length: 3 } && mixed.All(d => d.Transform.M11 == .5f && d.Transform.M22 == .5f) &&
            mixed[0].Transform.M31 < mixed[1].Transform.M31 && mixed[1].Transform.M31 < mixed[2].Transform.M31,
            "Typography gallery: trimmed mixed spans keep authored placement and 2x samples have exact inverse draw scale");
        var styles = Sample(6.6);
        var lookA = Find(styles, "type-2-theme-a:");
        var lookB = Find(styles, "type-2-theme-b:");
        check(lookA.Length == 1 && lookB.Length == 1 && lookA[0].Image != lookB[0].Image,
            "Typography gallery: each all-static multilayer theme resolves to a single distinct texture");
        var revealA = Sample(11.5); var revealB = Sample(12.85); var revealC = Sample(14.3);
        float? Op(StoryboardDrawItem[] draw, string suffix) => draw.Where(d =>
            d.Id.StartsWith("type-3-reveal:", StringComparison.Ordinal) && d.Id.EndsWith(suffix, StringComparison.Ordinal))
            .Select(d => (float?)d.Opacity).SingleOrDefault();
        check(Op(revealA, ":shadow") > .99f && Op(revealA, ":rim") == 0 && Op(revealB, ":rim") > .99f && Op(revealB, ":key") > .99f &&
            Op(revealB, ":face") == 0 && Op(revealC, ":face") > .99f && Op(revealC, ":bloom") > .99f &&
            revealA.SequenceEqual(Sample(11.5)),
            "Typography gallery: layered reveal/seek has independent shadow, outlines, fill and whole-line glow");
        var gradients = Sample(17);
        check(Find(gradients, "type-4-gradient-span:").Length == 2 && Find(gradients, "type-4-gradient-line:").Length == 1,
            "Typography gallery: span gradient restarts; line gradient permits adjacent static spans to composite");
        var halos = Sample(23);
        check(Find(halos, "type-5-glow-wide:back:").Length == 1 && Find(halos, "type-5-glow-local:back:").Length == 0,
            "Typography gallery: whole-line and local paint have distinct generated scoping");
        var early = Find(Sample(27.6), "type-6-closing-primary:").Single();
        var late = Sample(29);
        check(early.Transform.M31 < Find(late, "type-6-closing-primary:").Single().Transform.M31 &&
            Find(late, "type-6-closing-secondary:").Length == 1 && Find(Sample(33), "type-6-").Length == 0,
            "Typography gallery: independent left- and right-aligned rows move, hold, stop at exclusive end");
        var order = Sample(35);
        var back = Find(order, "type-7-order-back:"); var front = Find(order, "type-7-order-front:");
        check(back.Length == 2 && front.Length == 2 && back[0].Id.Contains(":back:", StringComparison.Ordinal) &&
            front[1].Id.EndsWith(":front::print", StringComparison.Ordinal) && front[1].Opacity == 1 &&
            Sample(38.5).Length == 0, "Typography gallery: placed back and front roles preserve order and independent opacity");
        check(Directory.EnumerateFiles(gallery, "*", SearchOption.AllDirectories).All(p =>
            Path.GetExtension(p) is not (".ttf" or ".otf" or ".tsv")), "Typography gallery: deliver no fonts or build handoff metadata");
        return;

        StoryboardDrawItem[] Sample(double at)
        {
            var draw = new List<StoryboardDrawItem>(); sampler.Sample(at, draw); return draw.ToArray();
        }
    }

    internal static void Materials(string path, Action<bool, string> check)
    {
        var sampler = StoryboardAuthorSampleTests.Load(path, "switchyard");
        var pack = V2JsonDecoder.DecodePackFile(Path.Combine(path, "meta.json"));
        var entry = pack.Charts.Single(x => x.Id == "switchyard");
        var chart = V2JsonDecoder.DecodeChartFile(Path.Combine(path, entry.File));
        var bpm = new V2BpmTimeline(chart.Bpms, chart.AudioOffsetSec);
        var lastNote = chart.AllNotes.Where(x => x.Note.Type != V2NoteType.BarLine).Max(x => bpm.ToSeconds(x.Note.Time));
        var audio = pack.ResolveAudio(entry);
        check(lastNote is >= 29 and < 31 && V2BuiltInAudioProbe.ProbeFile(Path.Combine(path, audio), audio).DurationSeconds == 32,
            "Materials: final playable note in [29,31)s and 32s recording with one second of tail after the 31s scene");
        var a = Item(2, "gradient-x"); var b = Item(2, "gradient-diagonal");
        check(a.Image != b.Image && a.Width == b.Width && a.Height == b.Height && a.Transform.M11 == .5f,
            "Materials: same glyph geometry, distinct gradient PNGs, 2× inverse scale");
        var plain = Item(8, "stroke-none"); var inner = Item(8, "stroke-inner"); var outer = Item(8, "stroke-outer");
        check(plain.Image != inner.Image && plain.Width == inner.Width && plain.Height == inner.Height &&
            outer.Width > inner.Width && outer.Height > inner.Height, "Materials: inward edge retains original extents; outward edge expands");
        check(Distinct(14, ["bitmap-cover", "bitmap-contain", "bitmap-stretch"]) &&
            Distinct(20, ["grain", "brushed", "dots", "scanlines", "glint"]) &&
            Distinct(27, ["weight-400", "weight-650", "weight-900"]), "Materials: distinct assets for all fit, texture and axis examples");
        check(Sample(31).Count == 0 && Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).All(p =>
            Path.GetExtension(p) is not (".ttf" or ".otf" or ".tsv") && !p.EndsWith("ink-material.png", StringComparison.Ordinal)),
            "Materials: bounded chapter timeline; no project fonts, raw texture, or author handoff in delivered pack");
        return;

        bool Distinct(double at, string[] ids) => ids.Select(id => Item(at, id).Image).Distinct().Count() == ids.Length;
        StoryboardDrawItem Item(double at, string id) => Find(Sample(at), $"lab-{id}:").Single();
        List<StoryboardDrawItem> Sample(double at)
        {
            var draw = new List<StoryboardDrawItem>(); sampler.Sample(at, draw); return draw;
        }
    }

    private static StoryboardDrawItem[] Find(IEnumerable<StoryboardDrawItem> draw, string prefix) =>
        draw.Where(x => x.Id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
    private static bool Reject(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }
}
