using System.Diagnostics;
using System.Security.Cryptography;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Storyboard;
using Godot;

namespace DynamiteUniverse.Verification;

/// <summary>Tests the authored timeline through the real image scheduler and video texture path.</summary>
public sealed partial class StoryboardVideoVerification : Node2D
{
    private GameplayStoryboardSession? _performance;
    private long _peakBytes;
    private int _peakSlots;
    private const long Budget = 128 * 1024 * 1024;

    public override async void _Ready()
    {
        try
        {
            var path = System.Environment.GetEnvironmentVariable("DUV_VERIFY_PACK");
            var id = System.Environment.GetEnvironmentVariable("DUV_VERIFY_CHART_ID");
            Require(OperatingSystem.IsWindows() && ChartPack.IsEditorOrInternal && path is not null &&
                Path.IsPathFullyQualified(path) && !string.IsNullOrEmpty(id), "requires a Windows Editor/Internal local fixture and exact chart ID");
            var pack = ChartPack.Load(path!) ?? throw new InvalidOperationException("fixture pack did not load");
            var chart = pack.LoadChart(pack.ChartOf(id!) ?? throw new InvalidOperationException("fixture chart not found"));
            var compiled = GameplayStoryboardLoader.Load(pack, chart, 20, verifyVideoMedia: true) ?? throw new InvalidOperationException("fixture failed preflight");
            var metadata = compiled.VideoClips[0].Asset.Metadata;
            var fps = (int)metadata.FramesPerSecond;
            Require(fps is 30 or 60, "verification expects the original 30/60-fps fixture");
            CheckCatchUp();
            await CheckCompetingLeases(compiled.TexturePlan.Requests[0].Key);
            var stage = new GameplayStageRenderer { Position = new Vector2(0, 40) };
            AddChild(stage);
            stage.BuildCommunityStageChrome(40, gameplayHud: true);
            var settings = new GameSettings();
            Require(GameplayStoryboardSession.Mount(pack, chart, stage, 40, 20, settings, true, true, 128, 1) is null,
                "verification Off suppresses the entire attachment");
            _performance = GameplayStoryboardSession.Mount(pack, chart, stage, 40, 20, settings, false, true, 128, 1);
            var run = _performance ?? throw new InvalidOperationException("fixture did not mount");
            await Until(() => run.Prime(.98), "initial PNG preheat");
            Sample(.98);
            Require(!run.VideoPresenting && run.ActiveItems == 1, "no video before its start, PNG still visible");

            await At(1, fps / 2);
            run.SetPaused(true);
            for (var i = 0; i < 4; i++)
            {
                Sample(1.125);
                Require(run.VideoFrameIndex == fps / 2, "pause holds the same frame regardless of arrivals");
                await NextFrame();
            }
            run.SetPaused(false);
            // Deterministic transport samples. Each target is reached through sequential decoding;
            // this is not a measurement of realtime playback at 60 frames per second.
            // Sample just to the right of each output boundary rather than rounding an earlier
            // representable double up and accidentally allowing a future video frame.
            for (var i = 1; i <= 105; i++) await At(1 + i / 60.0 + 1e-7, (int)Math.Floor((.5 + i / 60.0) * fps + 1e-9));
            var expected = (int)(2.25 * fps);
            var first = Pixels();
            if (first.Length > 0) await CheckComposite(stage, run);
            await At(3.125, (int)(2.625 * fps));
            run.TransportJump();
            Require(!run.VideoPresenting, "old-generation surface is hidden immediately on seek");
            var seek = Stopwatch.GetTimestamp();
            await At(2.75, expected);
            var seekMilliseconds = Stopwatch.GetElapsedTime(seek).TotalMilliseconds;
            Require(first.SequenceEqual(Pixels()), "sequential and backward-seek texture pixels agree");
            Sample(3.75);
            Require(!run.VideoPresenting && run.ActiveItems == 1, "half-open end keeps the PNG and hides the video");
            await At(4.25, expected);
            Require(first.SequenceEqual(Pixels()), "same source instant in second clip has identical pixels");
            Require(run.VideoTexture?.GetWidth() == metadata.Width && run.VideoTexture.GetHeight() == metadata.Height,
                "declared dimensions match the submitted texture");

            run.MemoryPressure();
            Sample(4.25);
            Require(!run.VideoPresenting && run.ActiveItems == 1, "memory pressure removes video before the PNG");
            run.Sample(run.PlaybackEndSeconds);
            Require(!run.VideoPresenting && run.ActiveItems == 0, "authored end hides all performance");
            run.Stop();
            await Until(() => StoryboardResidencyLedger.Snapshot() is { Bytes: 0, Slots: 0, Worker: false }, "GPU and worker retirement");
            Require(_peakBytes > 0 && _peakBytes <= Budget && _peakSlots is 2 or 3,
                "PNG and video share slots, including at most one old video texture retiring at the cut");

            // Simulate outstanding staging from another scene. The existing image can still
            // enter the budget, but a new video lease cannot; it must never evict the image.
            var normalPeak = _peakBytes;
            var hold = Budget - 2 * 1024 * 1024;
            Require(StoryboardResidencyLedger.TryReserveVideoUpload(Budget, hold), "test reserve for pressure");
            try
            {
                _performance = GameplayStoryboardSession.Mount(pack, chart, stage, 40, 20, settings, false, true, 128, 1);
                var pressure = _performance ?? throw new InvalidOperationException("pressure fixture did not mount");
                await Until(() => { Sample(1.125); return pressure.ActiveItems == 1; }, "PNG loads under video budget pressure");
                for (var i = 0; i < 4; i++)
                {
                    Sample(1.125);
                    Require(!pressure.VideoPresenting && pressure.ActiveItems == 1, "over-budget video stays off without hiding the PNG");
                    await NextFrame();
                }
                pressure.Stop();
            }
            finally { StoryboardResidencyLedger.FinishVideoUpload(hold, static () => { }, submitted: false); }
            await Until(() => StoryboardResidencyLedger.Snapshot().Bytes == 0, "pressure fixture retirement");

            var tool = System.Environment.GetEnvironmentVariable("DUV_STORYBOARD_FFMPEG");
            try
            {
                System.Environment.SetEnvironmentVariable("DUV_STORYBOARD_FFMPEG", null);
                _performance = GameplayStoryboardSession.Mount(pack, chart, stage, 40, 20, settings, false, true, 128, 1);
                var fallback = _performance ?? throw new InvalidOperationException("valid PNG should mount without FFmpeg");
                await Until(() => { Sample(1.125); return fallback.ActiveItems == 1; }, "PNG without FFmpeg");
                Require(!fallback.VideoPresenting && fallback.VideoTexture is null && fallback.VideoFrameUpdates == 0,
                    "missing FFmpeg disables video, not the foreground PNG");
                fallback.Stop();
            }
            finally { System.Environment.SetEnvironmentVariable("DUV_STORYBOARD_FFMPEG", tool); }
            await Until(() => StoryboardResidencyLedger.Snapshot().Bytes == 0, "no-decoder fixture retirement");
            GD.Print(FormattableString.Invariant($"STORYBOARD_VIDEO_VERIFY pass chart={id} codec={metadata.Codec} width={metadata.Width} height={metadata.Height} fps={fps} same_frame={expected} gpu_readback={first.Length > 0} seek_ms={seekMilliseconds:F2} normal_peak_bytes={normalPeak} pressure_peak_bytes={_peakBytes} peak_slots={_peakSlots}"));
            GetTree().Quit();
        }
        catch (Exception error)
        {
            _performance?.Stop();
            GD.PushError($"STORYBOARD_VIDEO_VERIFY failure: {error}");
            GetTree().Quit(1);
        }
    }

    private async Task CheckComposite(GameplayStageRenderer stage, GameplayStoryboardSession run)
    {
        // This scene drives Tick explicitly: the decoded target is fixed through all captures.
        var canvas = stage.GetNode<StoryboardCanvas>("StoryboardLayer/StoryboardBounds/StoryboardPerformance/StoryboardCanvas");
        using var source = run.VideoTexture!.GetImage();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var composed = GetViewport().GetTexture().GetImage();
        canvas.Hide();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var underlying = GetViewport().GetTexture().GetImage();
        canvas.Show();
        // Original testsrc2 is 16:9. Compare interior video bands away from overlay and edges,
        // not just the existence/contents of the source ImageTexture. Use the physical framebuffer.
        static Color Probe(Image image, double u, double v) => image.GetPixel((int)(image.GetWidth() * u), (int)(image.GetHeight() * v));
        static float Delta(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
        foreach (var u in new[] { .24, .41, .74 })
            Require(Delta(Probe(underlying, u, .62), Probe(source, u, .62)) < .045f &&
                Delta(Probe(composed, u, .62), Probe(underlying, u, .62)) < .01f,
                "actual background shows the selected video frame away from the transparent PNG");
        Require(Delta(Probe(composed, .5, 480d / 1080), Probe(underlying, .5, 480d / 1080)) > .15f,
            "foreground PNG alters pixels over the video, not behind the video surface");
        GD.Print("STORYBOARD_VIDEO_COMPOSITE PASS");
    }

    private static void CheckCatchUp()
    {
        var policy = new StoryboardVideoCatchUp();
        // Advance song and wall clocks independently of a deliberately stalled decoder.
        long T(double seconds) => (long)(Stopwatch.Frequency * seconds);
        policy.Start(0, T(0), recovery: false);
        policy.Observe(0);
        Require(policy.RecoveryLead(.25, 15, 60, T(.25)) == 0, "short decode stall must not restart");
        var lead = policy.RecoveryLead(.7, 42, 60, T(.7));
        Require(lead > 0, "sustained lag should restart ahead of the current media time");
        policy.Start(62, T(.7), recovery: true);
        Require(policy.RecoveryLead(.9, 54, 60, T(.9)) == 0, "recovery must wait for its future request to become due");
        Require(policy.RecoveryLead(1.1, 66, 60, T(1.1)) == 0, "recovery restarts are rate limited");
        policy.Observe(70);
        Require(policy.RecoveryLead(1.17, 70, 60, T(1.4)) == 0, "caught-up decoding should not restart again");
    }

    private async Task CheckCompetingLeases(StoryboardTextureKey png)
    {
        var whole = png.TextureBytes + png.ScratchBytes;
        var plan = new StoryboardTexturePlan([new(png, [new(1, 1.1)])], new Dictionary<StoryboardImage, int>());
        using var images = new StoryboardTextureStore(plan, 128, static () => { }, 0.5);
        const long stagingBytes = 1024 * 1024, videoTextureBytes = 1024 * 1024;
        var decodeBytes = Budget - stagingBytes - videoTextureBytes - whole + 1;
        var video = StoryboardResidencyLedger.ReserveVideo(Budget, videoTextureBytes, decodeBytes, stagingBytes);
        Require(video is not null, "synthetic video first upload fits");
        try
        {
            Require(video!.TryAcquire(), "first video upload has dedicated staging");
            video.Finish(submitted: false, static () => { });
            Require(StoryboardResidencyLedger.Snapshot().Bytes == Budget - whole + 1,
                "completed upload keeps its reusable staging protected from PNGs");
            images.Tick(0, video: (Budget - whole + 1, 1));
            Require(!images.VideoShouldYield, "an out-of-window PNG does not displace video");
            images.Tick(.55, video: (Budget - whole + 1, 1));
            Require(images.VideoShouldYield, "a short imminent PNG requests video release before its cue");
        }
        finally
        {
            video!.Dispose();
            StoryboardResidencyLedger.ReleaseUnusedTexture(videoTextureBytes);
            StoryboardResidencyLedger.ReleaseVideoDecoder(decodeBytes);
        }
        await Until(() =>
        {
            images.Tick(.55);
            return !images.VideoShouldYield && StoryboardResidencyLedger.Snapshot() is { Slots: 1, Worker: false };
        }, "short PNG prefetch after video yields");
        images.Tick(1.05);
        Require(images.CurrentReady && images.Failure is null, "the short PNG is ready during its actual cue");
        images.RetireIdleForVideo(Budget);
        Require(images.CurrentReady && StoryboardResidencyLedger.Snapshot().RetiringSlots == 0,
            "video cannot retire a pinned PNG");
        images.Tick(1.2);
        await Until(() =>
        {
            images.RetireIdleForVideo(Budget); // The image upload's own staging fence may still be pending.
            return StoryboardResidencyLedger.Snapshot().Slots == 0;
        }, "idle PNG reclaimed for video");
        images.Dispose();
        await Until(() => StoryboardResidencyLedger.Snapshot().Bytes == 0, "competing leases retire");
    }

    private byte[] Pixels()
    {
        if (DisplayServer.GetName() == "headless") return [];
        using var image = _performance!.VideoTexture?.GetImage();
        Require(image is not null && !image.IsEmpty(), "GPU readback must produce pixels");
        return SHA256.HashData(image!.GetData());
    }

    private Task At(double time, int index) => Until(() =>
    {
        Sample(time);
        var seen = _performance!.VideoFrameIndex;
        Require(seen <= index, $"future frame {seen} at media {time:R} (want {index})");
        return seen == index;
    }, $"frame {index} at media {time:R}");

    private void Sample(double time)
    {
        _performance!.Sample(time);
        Observe();
    }

    private void Observe()
    {
        var budget = StoryboardResidencyLedger.Snapshot();
        Require(budget.Bytes is >= 0 and <= Budget && budget.Slots is >= 0 and <= 128, "residency envelope stays bounded");
        _peakBytes = Math.Max(_peakBytes, budget.Bytes);
        _peakSlots = Math.Max(_peakSlots, budget.Slots);
    }

    private async Task NextFrame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task Until(Func<bool> ready, string target)
    {
        var start = Stopwatch.GetTimestamp();
        while (!ready())
        {
            Observe();
            Require(Stopwatch.GetElapsedTime(start).TotalSeconds < 12, $"timeout: {target}");
            await NextFrame();
        }
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
}
