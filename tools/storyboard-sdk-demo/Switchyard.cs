using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Storyboard.Sdk;

namespace StoryboardSdkDemo;

// The author method receives planned chart and image data, not a playback or judgement session.
internal static class Switchyard
{
    public static void Build(BuildContext ctx, SceneBuilder scene)
    {
        var chart = ctx.Chart ?? throw new InvalidOperationException("Switchyard requires a bound chart.");
        var start = BarTime.At(0);
        var end = BarTime.At(4);
        var downbeat = BarTime.At(2); // Tempo change in the demo chart.
        scene.Backdrop(Backdrop.Replace(new Rgb(13, 22, 34)));

        var plate = ctx.Assets.Register("signals", "art/signals.png");
        var info = ctx.Assets.Info(plate);
        var pixels = info.Width / 2;
        var solid = scene.Region("solid", plate, 0, 0, pixels, info.Height);
        var ring = scene.Region("ring", plate, pixels, 0, pixels, info.Height);
        var flash = Sequence.OnceHold(Frame.Of(solid, MsDuration.Of(95)), Frame.Of(ring, MsDuration.Of(95)));
        var gradient = Gradient.Linear(new Point2(0, 0.5), new Point2(1, 0.5),
            new GradientStop(0, new Rgba(255, 255, 255, 0)),
            new GradientStop(0.5, new Rgba(255, 255, 255, 255)),
            new GradientStop(1, new Rgba(255, 255, 255, 0)));

        var bars = scene.Bars;
        bars.Rect("rail", 960, 3, order: -20).Active(start, end).Position(960, 285).Tint(new(55, 81, 102));
        foreach (var (track, id) in new[] { (Track.Left, "left"), (Track.Center, "center"), (Track.Right, "right") })
        {
            var (x, tint) = Lane(track);
            bars.Rect("junction-" + id, 82, 8, order: -19).Active(start, end).Position(x, 285).Tint(tint);
        }

        var sweepLength = BarDuration.Fraction(1, 8);
        var sweepEnd = start + sweepLength;
        var blue = BuildBeat(bars, "slow-beat", sweepLength, sweepEnd, new Rgb(57, 158, 213));
        var amber = BuildBeat(bars, "fast-beat", sweepLength, sweepEnd, new Rgb(255, 162, 81));
        foreach (var beat in chart.BeatGrid(BarTime.At(0, 1, 4), end))
        {
            ctx.ThrowIfCancelled();
            bars.Place("beat:" + beat, chart.BpmAt(beat) > 120 ? amber : blue, beat, order: -10);
        }

        foreach (var note in chart.NotesIn(start, end))
        {
            ctx.ThrowIfCancelled();
            if (note.Type is V2NoteType.Mine or V2NoteType.BarLine) continue;
            AddNote(bars, note, ctx.Random.ForKey(note.Id), flash, gradient);
        }

        // A status light has a fixed duration in the recording. In contrast, the rail sweep and
        // note movement use bar time, so their progress follows the tempo switch.
        var lightStart = chart.ToMediaMs(downbeat, Rounding.NearestEven);
        var lightEnd = lightStart + MsDuration.Of(480);
        scene.Media.Rect("tempo-light", 112, 10, order: -1).Active(lightStart, lightEnd)
            .Position(960, 165).Tint(new(255, 196, 108)).Fade(lightStart, lightEnd, 1, 0, Ease.CubicOut);
    }

    private static FragmentRef<BarTime> BuildBeat(RootScope<BarTime, BarDuration> bars, string id,
        BarDuration length, BarTime end, Rgb tint) => bars.Fragment(id, length, body =>
    {
        var zero = BarTime.At(0);
        body.Rect("sweep", 180, 3).Active(zero, end).Position(960, 285).Tint(tint).Blend(BlendMode.Add)
            .ScaleXTo(zero, end, 1, 5, Ease.SineOut).Fade(zero, end, 0.8, 0);
    });

    private static void AddNote(RootScope<BarTime, BarDuration> bars, PlannedNote note, RandomStream random,
        Sequence flash, Gradient gradient)
    {
        var (x, tint) = Lane(note.Track);
        var deviation = (random.NextUnit() - .5) * 64;
        var t = note.Time;
        var end = t + BarDuration.Fraction(1, 8);
        bars.AnimatedSprite("signal:" + note.Id, flash, order: 10).Active(t, end).Scale(2.5, 2.5)
            .Move(t, end, new Point2(x, 285), new Point2(x + deviation, 235), Ease.CubicOut)
            .Fade(t, end, 1, 0, Ease.SineIn);
        if (note.Type is V2NoteType.Hold or V2NoteType.Mixer)
            bars.Rect("sustain:" + note.Id, 190, 12).Active(t, note.EndTime).Position(x, 308).Tint(tint).Fill(gradient)
                .Fade(t, note.EndTime, 0.9, 0.2);
        if (note.Type == V2NoteType.ExTap)
            bars.Ellipse("accent:" + note.Id, 55, 55).Active(t, end).Position(x, 285).Tint(tint).Blend(BlendMode.Add)
                .ScaleTo(t, end, 0.4, 1.8).Fade(t, end, 0.6, 0);
    }

    private static (double X, Rgb Tint) Lane(Track track) => track switch
    {
        Track.Left => (590, new Rgb(95, 216, 255)),
        Track.Center => (960, new Rgb(147, 250, 204)),
        Track.Right => (1330, new Rgb(255, 202, 126)),
        _ => throw new ArgumentOutOfRangeException(nameof(track))
    };
}
