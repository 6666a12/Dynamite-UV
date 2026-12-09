using System.Text.Json;
using Avalonia.Controls;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal static class PreviewClockVerification
{
    internal static void Run(Action<string, bool> check)
    {
        var pending = new Queue<Action>(); var delivered = new List<StageMessage>();
        var dispatch = new StageFrameDispatch(pending.Enqueue, delivered.Add);
        StageMessage Tick(double seconds, double bar, long clockRequest, bool playing, bool frame = true, long revision = 1, long? positionSeek = null) =>
            new("tick", JsonSerializer.SerializeToElement(new { second = seconds, bar, clockRequest, playing, frame, revision, playerSpeed=1, playbackRate=1, positionSeek }));
        for (var i = 0; i < 600; i++) dispatch.Receive(Tick(i/60d,i/120d,0,true));
        check("Clock: 600 pending display frames use one dispatcher callback", pending.Count == 1);
        var pause = Tick(10,5,1,false,false); var resume = Tick(10,5,2,true,false);
        dispatch.Receive(pause);
        dispatch.Receive(new("key", JsonSerializer.SerializeToElement(new { key="Space" })));
        dispatch.Receive(resume); dispatch.Receive(Tick(10.01,5.005,2,true)); dispatch.Receive(Tick(10.02,5.01,2,true));
        while (pending.TryDequeue(out var callback)) callback();
        check("Clock: coalescing preserves pause/input/resume barriers and latest frame on each side", delivered.Count == 5 &&
            delivered[0].Data.GetProperty("second").GetDouble()==599/60d && delivered[1] == pause && delivered[2].Event=="key" &&
            delivered[3]==resume && delivered[4].Data.GetProperty("second").GetDouble()==10.02);

        var timeline=new TimelineView(); var timing=new TimingView(); var display=new TextBlock();
        var clock=new WorkbenchPreviewClock(timeline,timing,display,WorkbenchLocalizer.Shared);
        bool Apply(StageMessage m)=>clock.Accept(m.Data,1);
        void SamePosition(string label,double s,double b)
        {
            var stamp=TimeSpan.FromSeconds(s).ToString(@"mm\:ss\.fff");
            check("Clock: "+label,clock.Second==s && clock.Bar==b && timeline.CurrentBar==b &&
                display.Text!.Contains(stamp) && timing.FindControl<TextBlock>("PlayheadCaption")!.Text!.Contains(b.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)));
        }
        Apply(Tick(8,4,0,true));
        var requests=new List<(bool Playing,long Id)>();
        bool Send(bool play,long id) {requests.Add((play,id));return true;}
        clock.Toggle(Send);
        check("Clock: frames already in flight at pause cannot advance the pending display", requests.SequenceEqual([(false,1L)]) && !Apply(Tick(8.1,4.05,0,true)) && clock.Second==8);
        Apply(Tick(8.125,4.0625,1,false,false)); SamePosition("authoritative pause aligns transport, bar ruler and TIMING",8.125,4.0625);
        check("Clock: a delayed pre-pause sample cannot reopen playback", !Apply(Tick(8,4,0,true)) && !clock.Playing);
        clock.Seek(1,2,(_,id)=>id==2); clock.Seek(.5,1,(_,id)=>id==3);
        check("Clock: rapid backwards seeks ignore earlier replies", !Apply(Tick(2,1,2,false,false)) && Apply(Tick(1,.5,3,false,false)));
        SamePosition("backwards seek is allowed while paused",1,.5);
        check("Clock: old chart revision cannot overwrite current transport", !Apply(Tick(60,30,3,true,revision:0)) && clock.Second==1);
        clock.Toggle(Send); clock.Toggle(Send);
        check("Clock: quick play/pause uses requested intent, not stale acknowledged state", requests.TakeLast(2).SequenceEqual([(true,4L),(false,5L)]) &&
            !Apply(Tick(1,.5,4,true,false)) && Apply(Tick(1,.5,5,false,false)) && !clock.Playing);
        clock.ResetSession(); Apply(Tick(0,0,0,false,false));
        SamePosition("replacement stage starts a new request sequence",0,0);
        var third = ExactBarTime.FromFraction(1, 3);
        var approximate = Math.BitIncrement(third.ToDouble());
        clock.Seek(third.ToDouble(), .6666666666666666, (_, id) => id == 1, third);
        check("Clock: stale movement cannot invalidate a pending exact seek", !Apply(Tick(0, 0, 0, false)) && clock.ExactBar == third);
        check("Clock: authoritative seek keeps the fraction despite nearby double projection", Apply(Tick(2d / 3, approximate, 1, false, false, positionSeek: 1)) &&
            clock.Bar == approximate && clock.ExactBar == third && timing.FindControl<TextBlock>("PlayheadCaption")!.Text!.Contains("1/3"));
        check("Clock: continuous stage movement clears the fraction even if the numeric sample is unchanged", Apply(Tick(2d / 3, approximate, 1, false)) && clock.ExactBar is null);
        clock.Seek(third.ToDouble(), 2d / 3, (_, _) => false, third);
        check("Clock: locally available precision works without a running stage", clock.ExactBar == third);
        clock.Seek(third.ToDouble(), 2d / 3, (_, _) => false);
        check("Clock: a continuous seek clears an exact anchor at the same projected bar", clock.ExactBar is null);

        clock.ResetSession();
        var target = new TimelineSeekTarget(third.ToDouble(), third);
        clock.Seek(target, 2d / 3, id => id == 1 ? StageSeekResult.Queued : StageSeekResult.Unavailable);
        check("Clock: duplicate drag target leaves the original receipt and exact third intact",
            !clock.Seek(target, 2d / 3, id => id == 2 ? StageSeekResult.Duplicate : StageSeekResult.Unavailable) &&
            Apply(Tick(2d / 3, approximate, 1, false, false, positionSeek: 1)) && clock.ExactBar == third);
        clock.Seek(new(1, ExactBarTime.One), 2, id => id == 2 ? StageSeekResult.Queued : StageSeekResult.Unavailable);
        clock.Seek(target, 2d / 3, id => id == 3 ? StageSeekResult.Queued : StageSeekResult.Unavailable);
        check("Clock: a replaced drag request needs no receipt, and only the latest anchor is authoritative",
            !Apply(Tick(2, 1, 2, false, false, positionSeek: 2)) &&
            Apply(Tick(2d / 3, approximate, 3, false, false, positionSeek: 3)) && clock.ExactBar == third);
        VerifyRateIntents(clock, check);
    }

    private static void VerifyRateIntents(WorkbenchPreviewClock clock, Action<string, bool> check)
    {
        var rates = new WorkbenchPreviewRates();
        var commands = new List<(string Channel, double Multiplier, long Request)>();
        void Speed(int direction) => rates.ChangePlayerSpeed(direction, (value, id) => { commands.Add(("speed", value, id)); return true; });
        void Music(int direction) => rates.ChangePlaybackRate(direction, (value, id) => { commands.Add(("music", value, id)); return true; });
        void Tick(double second, double speed, double music, long? applied, bool frame = true)
        {
            var tick = new Dictionary<string, object>
            {
                ["second"] = second, ["bar"] = second / 2, ["clockRequest"] = 0, ["revision"] = 1, ["playing"] = true,
                ["playerSpeed"] = speed, ["playbackRate"] = music, ["frame"] = frame,
            };
            if (applied is { } through) tick["rateRequest"] = through;
            var data = JsonSerializer.SerializeToElement(tick);
            if (clock.Accept(data, 1)) rates.Accept(data);
        }

        clock.ResetSession(); Tick(1, 1, 1, 0);
        Speed(-1); Tick(2, 1, 1, 0); Speed(-1); Tick(3, .9, 1, 1, frame: false); Speed(1);
        Music(1); Tick(4, .8, 1, 2); Music(1); Tick(5, .9, 1.1, 4, frame: false); Music(-1);
        Tick(6, .9, 1.2, 5);
        check("Rates: playing frames or intermediate receipts between Q/Q/E and W/W/S cannot lose a step or freeze time",
            commands.SequenceEqual([("speed", .9, 1L), ("speed", .8, 2L), ("speed", .9, 3L),
                ("music", 1.1, 4L), ("music", 1.2, 5L), ("music", 1.1, 6L)]) &&
            rates.PlayerSpeed == .9 && rates.PlaybackRate == 1.1 && clock.Playing && clock.Second == 6);
        // Accept a valid observation of speed independently while music still awaits request 6.
        Tick(7, .8, 1.2, 5);
        check("Rates: an observed rate is independent of the other rate's pending request", rates.PlayerSpeed == .8 && rates.PlaybackRate == 1.1);
        Tick(8, .9, 1.1, 6, frame: false); Tick(9, .8, 1.2, 5); Tick(10, .7, 1.3, 99);
        check("Rates: the latest applied watermark confirms both rates and older or future receipts cannot overwrite it",
            rates.PlayerSpeed == .9 && rates.PlaybackRate == 1.1 && clock.Second == 10);

        rates.StageStopped(); clock.ResetSession(); Tick(1, 1, 1, null);
        Speed(1); Tick(2, 1, .9, null); Speed(1);
        check("Rates: a fresh legacy stage remains observable but its unsequenced ticks cannot replace an issued local intent",
            commands.TakeLast(2).SequenceEqual([("speed", 1.1, 7L), ("speed", 1.2, 8L)]) &&
            rates.PlayerSpeed == 1.2 && rates.PlaybackRate == .9);
    }
}
