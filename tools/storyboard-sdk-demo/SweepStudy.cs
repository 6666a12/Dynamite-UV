using DynamiteUniverse.Storyboard.Sdk;

namespace StoryboardSdkDemo;

internal static class SweepStudy
{
    // Stagger chooses a launch time; the index is a timing input, never an object ID.
    private static MediaMs Stagger(MediaMs origin, MsDuration spacing, int index) =>
        origin + MsDuration.Of(checked(spacing.Value * index));

    // The envelope only writes an opacity track. It neither chooses the start nor extends Active.
    private static void Pulse(TrackBuilder<MediaMs, double> track, MediaMs start, MediaMs peak,
        MediaMs release, MediaMs end, double strength) => track
        .Key(start, 0, Ease.SineOut).Key(peak, strength, Ease.Step)
        .Key(release, strength, Ease.SineIn).Key(end, 0);

    internal static void Add(SceneBuilder scene)
    {
        var lamps = new[] { ("left", 590), ("center", 960), ("right", 1330) };
        var origin = MediaMs.At(1400);
        for (var index = 0; index < lamps.Length; index++)
        {
            var (id, x) = lamps[index];
            var start = Stagger(origin, MsDuration.Of(80), index);
            var peak = start + MsDuration.Of(40);
            var release = peak + MsDuration.Of(60);
            var end = release + MsDuration.Of(280);
            scene.Media.Rect("pulse-study:" + id, 120, 18, order: 20)
                .Active(start, end).Position(x, 205).Tint(new(115, 229, 255)).Blend(BlendMode.Add)
                .Track(Props.Opacity, track => Pulse(track, start, peak, release, end, 0.8));
        }
    }
}
