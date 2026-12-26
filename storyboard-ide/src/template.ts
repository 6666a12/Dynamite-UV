export const template = `using System;
using DynamiteUniverse.Storyboard.Sdk;

public static class Generator
{
    public static void Build(BuildContext ctx, SceneBuilder scene)
    {
        var chart = ctx.Chart!;
        var start = BarTime.At(0);
        var end = BarTime.At(16);
        scene.Backdrop(Backdrop.Replace(new Rgb(9, 19, 35)));

        // 每拍向两侧展开的光带。跨 BPM 时沿用拍时钟。
        int i = 0;
        foreach (var at in chart.BeatGrid(start, end))
        {
            var stop = at + BarDuration.Fraction(1, 2);
            var band = scene.Bars.Rect($"pulse-{i}", 160, 6);
            band.Active(at, stop)
                .Position(960, 360 + i % 7 * 60)
                .Tint(new Rgb(110, 208, 255))
                .ScaleXTo(at, stop, 1, 8, Ease.SineOut)
                .Fade(at, stop, 1, 0);
            i++;
        }
        Console.WriteLine($"{chart.Id} · {i} pulses");
    }
}
`
