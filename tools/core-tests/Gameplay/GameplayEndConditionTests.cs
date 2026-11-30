using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Judge;

namespace CoreTests;

public static class GameplayEndConditionTests
{
    private const double Frame = 1.0 / 60;

    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("[22] Normal end waits for chart +2s, natural audio EOF and the mounted storyboard");

        var audioLast = new GameplayEndCondition(12, true, audioLength: 15, storyboardEnd: 13);
        audioLast.Observe(13, 13, false, Frame);
        check(audioLast.ChartEndReached && audioLast.StoryboardEnded && !audioLast.ShouldFinish,
            "a finished storyboard does not interrupt the longer recording");
        audioLast.Observe(0, 0, true, Frame);
        check(audioLast.ShouldFinish && audioLast.MediaSeconds == 15, "EOF snaps a reset device clock to the physical audio boundary");

        var movieLast = new GameplayEndCondition(12, true, audioLength: 10, storyboardEnd: 14);
        movieLast.Observe(9.95, 9.75, false, Frame);
        movieLast.Observe(0, -.2, true, Frame);
        check(movieLast.MediaSeconds == 10 && movieLast.EffectiveSeconds == 9.8 && !movieLast.ShouldFinish,
            "silent tail starts once, uncalibrated for storyboard and calibrated for judgement");
        // The gameplay process does not call Observe during any paused frames.
        check(movieLast.InputSeconds(-.2) == 9.8, "tail input never falls back to the reset device clock");
        for (var i = 0; i < 7; i++) movieLast.Observe(0, -.2, false, .5);
        check(movieLast.ChartEndReached && !movieLast.ShouldFinish && movieLast.MediaSeconds == 13.5,
            "pause/resume does not unlatch EOF and chart completion does not cut a silent outro");
        movieLast.Observe(0, -.2, false, .5);
        check(movieLast.ShouldFinish && movieLast.StoryboardEnded && movieLast.EffectiveSeconds == 13.8,
            "silent outro ends on its authored media boundary regardless of offset");
        movieLast.ResetForSeek();
        movieLast.Observe(9, 8.8, false, Frame);
        check(!movieLast.AudioEnded && !movieLast.ShouldFinish && movieLast.MediaSeconds == 9,
            "explicit rewind clears all end latches and takes the new position");

        var chartLast = new GameplayEndCondition(12, true, audioLength: 10, storyboardEnd: 11);
        chartLast.Observe(10, 10, true, 50);
        check(chartLast.MediaSeconds == 10, "EOF frame itself does not spend pre-EOF frame time on the tail");
        chartLast.Observe(0, 0, true, 50);
        chartLast.Observe(0, 0, true, double.NaN);
        chartLast.Observe(0, 0, true, -5);
        check(!chartLast.ShouldFinish && chartLast.MediaSeconds == 10 + GameplayEndCondition.MaxStepSeconds,
            "suspension or invalid deltas cannot skip post-audio judgement or the outro");
        for (var i = 0; i < 3; i++) chartLast.Observe(0, 0, true, .5);
        check(chartLast.ShouldFinish, "chart +2 seconds is retained even if both audio and storyboard ended earlier");

        var fixedClock = new GameplayEndCondition(12, false, audioLength: 20, storyboardEnd: 15);
        fixedClock.Observe(14, 14, true, Frame);
        check(!fixedClock.AudioEnded && !fixedClock.ShouldFinish, "fixed clock ignores unavailable audio EOF but still respects a mounted outro");
        fixedClock.Observe(15, 15, false, 0);
        check(fixedClock.ShouldFinish, "fixed clock finishes deterministically on the last relevant boundary");

        CheckJudgementWhileSilent(check);
    }

    private static void CheckJudgementWhileSilent(Action<bool, string> check)
    {
        var noStoryboard = Replay(0);
        var withStoryboard = Replay(8);
        check(noStoryboard.Score > 0 && noStoryboard == withStoryboard with { Finished = noStoryboard.Finished } &&
              noStoryboard.Finished >= 5.4 && withStoryboard.Finished >= 8,
            "tail tap, hold release, and Mixer ticks use the same judge clock with or without a longer storyboard");

        static (int Score, int TapCount, int HoldCount, int MixerCount, double Finished) Replay(double storyboard)
        {
            var end = new GameplayEndCondition(5.4, true, audioLength: 1, storyboardEnd: storyboard);
            var engine = new JudgeEngine(JudgePreset.Hard);
            var taps = 0;
            var holds = 0;
            var mixerTicks = 0;
            var nextMixer = 2.5;
            for (var frame = 0; frame < 600; frame++)
            {
                var media = Math.Min(1, frame * Frame);
                end.Observe(media, media, media >= 1, Frame);
                var t = end.EffectiveSeconds;
                if (taps == 0 && t >= 2)
                {
                    engine.Apply(ScoreCategory.Tap, engine.Judge(2, end.InputSeconds(1)).Grade);
                    taps++;
                }
                if (holds == 0 && t >= 3)
                {
                    var tail = SustainJudgementRules.JudgeHoldTail(3, t, true, true, false,
                        HoldContactState.Contact, engine);
                    if (tail is { } judged) { engine.Apply(ScoreCategory.HoldEnd, judged.Grade); holds++; }
                }
                while (nextMixer <= 3.4 && t >= nextMixer)
                {
                    engine.Apply(ScoreCategory.MixerHolding, JudgeGrade.Perfect);
                    mixerTicks++;
                    nextMixer += .25;
                }
                if (end.ShouldFinish) return (engine.Score, taps, holds, mixerTicks, t);
            }
            throw new InvalidOperationException("synthetic song did not complete");
        }
    }
}
