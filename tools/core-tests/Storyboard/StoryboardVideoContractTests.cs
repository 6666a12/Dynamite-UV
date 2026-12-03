using System.Buffers.Binary;
using System.Text;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace CoreTests;

internal static class StoryboardVideoContractTests
{
    private const string Asset = "video-asset \"reel\" file=\"media/clip.mp4\"";
    private const string Clip = "video \"cut\" use=\"reel\" at=1000 until=2000";

    internal static void Run(Action<bool, string> check)
    {
        SourceContract(check);
        ProbeContract(check);
        FrameSelection(check);
        var root = Path.Combine(Path.GetTempPath(), "du-storyboard-video-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { AttachmentContract(root, check); }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void SourceContract(Action<bool, string> check)
    {
        var parsed = Parse("""
            video "last" use="reel" at=14000 until=17000
            video "first" use="reel" at=8000 until=14000 source-in=1500
            video-asset "reel" file="media/clip.MP4"
            """);
        check(parsed.Value is { UsesBarClock: false } document && document.Assets.Count == 0 &&
              document.VideoAssets["reel"] == new StoryboardVideoAsset("reel", "media/clip.MP4") &&
              document.VideoClips.SequenceEqual([new("first", "reel", 8000, 14000, 1500), new("last", "reel", 14000, 17000, 0)]),
            "UVSB video parses forward references and adjacent half-open intervals in media-ms order");

        (string Text, string Label)[] invalid =
        [
            ($"{Asset}\n{Clip}\nvideo \"overlap\" use=\"reel\" at=1999 until=2500", "overlapping clips"),
            ($"{Asset}\n{Clip}\n{Clip}", "duplicate object IDs"),
            ($"{Asset}\n{Asset}", "duplicate video assets"),
            ("video-asset \"reel\" file=\"../clip.mp4\"", "escaping path"),
            ("video-asset \"reel\" file=\"https://host/clip.mp4\"", "nonlocal URI"),
            ("video-asset \"reel\" file=\"media/clip.png\"", "PNG passed as MP4"),
            ("asset \"reel\" file=\"clip.mp4\"", "MP4 passed as PNG"),
            ($"asset \"reel\" file=\"clip.png\"\n{Clip}", "video referencing a PNG ID"),
            ($"{Asset}\nsprite \"art\" asset=\"reel\" clock=\"media-ms\" {{ active from=0 until=1 }}", "sprite referencing a video ID"),
            ($"{Asset}\n{Clip} clock=\"media-ms\"", "clock override"),
            ($"{Asset}\n{Clip} loop=#true", "loop override"),
            ($"{Asset}\n{Clip} {{}}", "child block"),
            ($"{Asset}\n{Clip} source-in=-1", "negative source-in"),
            ($"{Asset}\n{Clip.Replace("at=1000", "at=1000.0", StringComparison.Ordinal)}", "decimal media time"),
            ($"{Asset}\n{Clip.Replace("until=2000", "until=1000", StringComparison.Ordinal)}", "empty interval"),
            ($"{Asset}\ngroup \"g\" clock=\"media-ms\" {{ {Clip} }}", "nested placement"),
            ($"{Asset}\nfragment \"reusable\" clock=\"media-ms\" duration=2500 {{ {Clip} }}", "placement in fragment"),
            ($"group \"g\" clock=\"media-ms\" {{ {Asset} }}", "nested asset"),
            ($"{Asset}\nvideo-asset \"other\" file=\"Media/other.mp4\"", "case-colliding path segments"),
        ];
        foreach (var (text, label) in invalid)
            check(Parse(text) is { Value: null, Diagnostic.Line: >= 2 }, $"UVSB video rejects {label}");

        var tooManyAssets = Parse(string.Join("\n", Enumerable.Range(0, StoryboardVideoLimits.MaxAssetCount + 1)
            .Select(i => FormattableString.Invariant($"video-asset \"a{i}\" file=\"clip.mp4\""))));
        var tooManyClips = Parse(Asset + "\n" + string.Join("\n", Enumerable.Range(0, StoryboardVideoLimits.MaxClipCount + 1)
            .Select(i => FormattableString.Invariant($"video \"v{i}\" use=\"reel\" at={i} until={i + 1}"))));
        check(tooManyAssets.Diagnostic?.Code == "UVSB002" && tooManyClips.Diagnostic?.Code == "UVSB002",
            "UVSB video declaration limits are independent of PNG declarations");
    }

    private static void ProbeContract(Action<bool, string> check)
    {
        foreach (var (tag, codec) in new[] { ("avc1", StoryboardVideoCodec.H264), ("hvc1", StoryboardVideoCodec.H265), ("av01", StoryboardVideoCodec.Av1) })
        {
            using var stream = new MemoryStream(Fixture(tag: tag));
            var metadata = StoryboardMp4Probe.Probe(stream);
            check(metadata.Width == 1920 && metadata.Height == 1080 && metadata.Codec == codec &&
                  metadata is { FrameRateNumerator: 4, FrameRateDenominator: 1, FrameCount: 4, DurationSeconds: 1 } &&
                  metadata.KeyframeIndices.SequenceEqual([0, 1, 2, 3]), $"UVSB preflights a local {codec} MP4 without decoding pictures");
        }
        using (var stream = new MemoryStream(Fixture(reordered: true, scale: 30000, delta: 1001, width: 2560, height: 1440, mediaPadding: 1001)))
        {
            var metadata = StoryboardMp4Probe.Probe(stream);
            check(metadata is { Width: 2560, Height: 1440, FrameRateNumerator: 30000, FrameRateDenominator: 1001, FrameCount: 4 } &&
                  metadata.KeyframeIndices.SequenceEqual([0, 3]) && metadata.ContainsEndMilliseconds(133) && !metadata.ContainsEndMilliseconds(134),
                "UVSB MP4 supports an exact rational CFR grid reordered by composition timestamps and one full-span edit");
        }
        using (var stream = new MetadataOnlyStream(Fixture(scale: 60000, delta: 1000)))
            check(StoryboardMp4Probe.Probe(stream).FrameRateNumerator == 60,
                "UVSB MP4 accepts the inclusive 60 FPS ceiling without reading any sample payload");
        using (var stream = new MetadataOnlyStream(Fixture(sampleExtensions:
            [Box("pasp", U32(2, 2)), Box("clap", U32(3840, 2, 1080, 1, 0, 3, 0, 1))])))
            check(StoryboardMp4Probe.Probe(stream) is { Width: 1920, Height: 1080 },
                "UVSB MP4 permits identity pixel-aspect and clean-aperture declarations");
        foreach (var (bytes, label) in new[]
        {
            (Fixture()[..^1], "truncated box"),
            (Fixture(tag: "mp4v"), "unsupported codec"),
            (Fixture(badConfig: true), "truncated H.264 configuration unit"),
            (Fixture(audioOnly: true), "audio-only data"),
            (Fixture(addAudio: true), "audio alongside video"),
            (Fixture(width: 2561), "excessive video width"),
            (Fixture(height: 1441), "excessive video height"),
            (Fixture(displayWidth: 1440u << 16), "track display width differing from coded width"),
            (Fixture(displayHeight: (1080u << 16) - 1), "fractional track display height"),
            (Fixture(movieTransform: true), "movie display transform"),
            (Fixture(trackAperture: true), "track aperture override"),
            (Fixture(sampleExtensions: [Box("pasp", U32(4, 3))]), "non-square pixels"),
            (Fixture(sampleExtensions: [Box("pasp", U32(0, 0))]), "invalid pixel aspect ratio"),
            (Fixture(sampleExtensions: [Box("pasp", U32(1, 1)), Box("pasp", U32(1, 1))]), "duplicate pixel aspect ratio"),
            (Fixture(sampleExtensions: [Box("clap", U32(1920, 1, 1080, 1, 0, 1, 1, 1))]), "offset clean aperture"),
            (Fixture(sampleExtensions: [Box("clap", U32(1919, 1, 1080, 1, 0, 1, 0, 1))]), "cropped clean aperture"),
            (Fixture(sampleExtensions: [Box("clap", U32(1920, 1, 1080, 0, 0, 1, 0, 1))]), "invalid clean aperture"),
            (Fixture(scale: 60001, delta: 1000), "rate above 60 FPS"),
            (Fixture(variable: true), "VFR decode timeline"),
            (Fixture(reordered: true, brokenComposition: true), "duplicate presentation timestamp"),
            (Fixture(reordered: true, editedDuration: 500), "trimmed edit"),
            (Fixture(movieScale: 1, delta: 225), "coarse movie clock hiding a timeline mismatch"),
            (Fixture(competingSizes: true), "competing sample size table"),
            (Fixture(badOrigin: true), "chunk outside mdat"),
            (Fixture(external: true), "external sample data"),
            (Fixture(badSync: true), "missing first sync sample"),
            (Fixture(fragmented: true), "fragmented MP4")
        })
        {
            using var stream = new MemoryStream(bytes);
            Reject(stream, label);
        }
        using var oversized = new OversizedStream();
        Reject(oversized, "oversized stream before any reads");
        using var canceled = new CancellationTokenSource();
        using var cancelDuringRead = new CancelOnFirstReadStream(Fixture(), canceled);
        try
        {
            StoryboardMp4Probe.Probe(cancelDuringRead, canceled.Token);
            check(false, "UVSB observes cancellation during MP4 metadata I/O");
        }
        catch (OperationCanceledException error)
        {
            check(error.CancellationToken == canceled.Token && cancelDuringRead.Reads == 1,
                "UVSB observes cancellation during MP4 metadata I/O");
        }

        void Reject(Stream stream, string label)
        {
            try { StoryboardMp4Probe.Probe(stream); check(false, $"UVSB MP4 rejects {label}"); }
            catch (InvalidDataException) { check(true, $"UVSB MP4 rejects {label}"); }
        }
    }

    private static void FrameSelection(Action<bool, string> check)
    {
        var asset = new StoryboardVideoAsset("reel", "clip.mp4");
        var fiveFps = new StoryboardPreparedVideoAsset(asset, "unused", new(StoryboardVideoCodec.H264, 1920, 1080, 5, 1, 5, null));
        var cue = new StoryboardPreparedVideoClip(new("cut", "reel", 1000, 2000, 0), fiveFps);
        check(cue.FrameIndexAt(Math.BitDecrement(1.2)) == 0 && cue.FrameIndexAt(1.2) == 1 &&
              cue.FrameIndexAt(Math.BitIncrement(1.2)) == 1 && cue.FrameIndexAt(2) == -1 &&
              cue.FrameIndexAt(Math.BitDecrement(1d)) == -1 && cue.FrameIndexAt(double.NaN) == -1,
            "UVSB selects the boundary in media time, not after rounded subtraction (1.2s origin+one 5 FPS frame)");
        var trim = cue with { Clip = new("trim", "reel", 1000, 1800, 200) };
        check(trim.FrameIndexAt(1) == 1 && trim.FrameIndexAt(Math.BitDecrement(1.2)) == 1 &&
              trim.FrameIndexAt(1.2) == 2 && trim.FrameIndexAt(1.8) == -1,
            "UVSB media-clock selection handles source-in and the half-open cue without selecting a future frame");
        check(cue.FrameIndexAt(11_999_999_999_999_999, 10_000_000_000_000_000) == 0 &&
              cue.FrameIndexAt(12_000_000_000_000_000, 10_000_000_000_000_000) == 1 &&
              cue.FrameIndexAt(long.MaxValue, long.MaxValue) == 0 && cue.FrameIndexAt(2, 1) == -1 &&
              trim.FrameIndexAt(1, 1) == 1 && trim.FrameIndexAt(9, 5) == -1,
            "UVSB accepts a rational media clock and distinguishes exact ticks that round to the same double");

        var fractional = new StoryboardPreparedVideoAsset(asset, "unused",
            new(StoryboardVideoCodec.H264, 1920, 1080, 1_239_081_663, 27_365_135, 200, null));
        var lateCue = new StoryboardPreparedVideoClip(new("late", "reel", 1_895_310_485, 1_895_314_485, 0), fractional);
        // Exact boundary numerator exceeds 2^53; rounding the numerator before dividing shifts it one ULP late.
        const double boundary = 1_895_313.2456266617;
        check(lateCue.FrameIndexAt(Math.BitDecrement(boundary)) == 124 && lateCue.FrameIndexAt(boundary) == 125 &&
              lateCue.FrameIndexAt(469_689_577_659_402_310, 247_816_332_600) == 124 &&
              lateCue.FrameIndexAt(469_689_577_659_402_311, 247_816_332_600) == 125,
            "UVSB rounds a large rational media boundary only once and keeps its exact index available");
    }

    private static void AttachmentContract(string root, Action<bool, string> check)
    {
        var story = Directory.CreateDirectory(Path.Combine(root, "storyboard", "acts")).FullName;
        var mp4 = Path.Combine(Directory.CreateDirectory(Path.Combine(story, "media")).FullName, "clip.mp4");
        var uvsb = Path.Combine(story, "scene.uvsb");
        var source = $"storyboard 0\n{Asset}\n{Clip}\n";
        File.WriteAllText(uvsb, source + "asset \"deliberately-missing\" file=\"missing.png\"\n");
        check(StoryboardValidation.CheckSource(uvsb).Diagnostic is { Code: "UVSB105", Line: 2, ObjectId: "reel" },
            "UVSB saved source check requires the declared local MP4 and identifies its source position");
        File.WriteAllBytes(mp4, Fixture());
        check(StoryboardValidation.CheckSource(uvsb).Value?.VideoClips.Count == 1,
            "UVSB saved source checks video metadata and still does not read PNGs or require chart context");
        File.WriteAllText(uvsb, source.TrimEnd() + " source-in=1\n");
        check(StoryboardValidation.CheckSource(uvsb).Diagnostic is { Code: "UVSB106", ObjectId: "cut", Line: 3 },
            "UVSB saved source rejects a source-in and span that exceed video duration");
        File.WriteAllText(uvsb, source);
        WritePack(root);
        var package = StoryboardValidation.CheckPack(root, "pulse");
        check(package.IsValid && package.Charts[0] is { Status: StoryboardChartCheckStatus.Valid, WorkingSet.PeakSlots: 0 },
            "UVSB CheckPack accepts inclusive clip end bounds and does not charge video to the PNG plan");
        var loaded = StoryboardAttachment.Prepare(root, "acts/scene.uvsb").Compile(null, 2);
        check(loaded.VideoClips.Count == 1 && loaded.VideoClips[0] is { Clip.Id: "cut", Asset.Metadata.FrameCount: 4 } video &&
              video.Asset.AbsolutePath == mp4 && loaded.TexturePlan.Requests.Length == 0,
            "UVSB attachment compile carries prepared local video separately from the texture requests");
        var metadata = loaded.VideoClips[0].Asset.Metadata;
        check(metadata.FrameIndexAt(Math.BitDecrement(.25)) == 0 && metadata.FrameIndexAt(.25) == 1 &&
              metadata.FrameIndexAt(1) == -1 && metadata.FrameIndexAt(double.NaN) == -1,
            "UVSB common frame selector holds the half-open CFR grid and never selects a future frame");
        var trim = new StoryboardVideoClip("trim", "reel", 1000, 1500, 250);
        check(trim.StartSeconds == 1 && trim.EndSeconds == 1.5 && metadata.FrameIndexAt(trim.SourceSecondsAt(1.25)) == 2,
            "UVSB time mapping includes an authored source-in independently from the chart beat clock");
        File.WriteAllText(uvsb, $"storyboard 0\n{Asset}\nvideo \"cut\" use=\"reel\" at=1001 until=2001\n");
        check(StoryboardValidation.CheckSource(uvsb).Value is not null && StoryboardValidation.CheckPack(root, "pulse").IsValid,
            "UVSB CheckPack accepts a silent video extending past recording EOF");
        var warnings = new List<StoryboardDiagnostic>();
        var videoTail = StoryboardAttachment.Prepare(root, "acts/scene.uvsb", warnings.Add).Compile(null, 2);
        check(videoTail.VideoClips is [{ Clip.Id: "cut" }] && warnings.Count == 0 && videoTail.PlaybackEndSeconds == 2.001,
            "valid video extends the authored playback endpoint beyond audio");
        var preview = StoryboardValidation.OpenBoundPreview(root, "pulse");
        check(preview.Preview is { RecordingDurationSeconds: 2, PlaybackEndSeconds: 2.001, VideoClips: [var outro] } &&
              outro.FrameIndexAt(1001, 1000) == 0 && outro.FrameIndexAt(2000, 1000) == 3 &&
              outro.FrameIndexAt(2001, 1000) == -1 && preview.Check.Charts.Single().PlaybackEndSeconds == videoTail.PlaybackEndSeconds,
            "public preview retains the gameplay video outro, exact frame selector, and exclusive end without a decoder");
        File.WriteAllText(uvsb, source);
        File.WriteAllBytes(mp4, Fixture(addAudio: true));
        warnings.Clear();
        var mediaFallback = StoryboardAttachment.Prepare(root, "acts/scene.uvsb", warnings.Add).Compile(null, 2);
        check(mediaFallback.VideoClips.Count == 0 && warnings is [{ Code: "UVSB105", ObjectId: "reel" }],
            "UVSB runtime can retain everything except a failed video asset");
        check(StoryboardValidation.CheckPack(root, "pulse").Diagnostics.Any(error => error is
                  { Code: "UVSB105", ChartId: "pulse", ObjectId: "reel" }),
            "UVSB CheckPack rejects malformed video attachments before handing off to runtime");

        File.Delete(mp4);
        File.WriteAllText(uvsb, source + """
            video-asset "unused" file="media/missing.mp4"
            shape "base" kind="rect" width=2 height=2 clock="media-ms" { active from=0 until=2000 }
            """);
        var deferred = StoryboardAttachment.Prepare(root, "acts/scene.uvsb", skipVideoMedia: true);
        var compiled = deferred.Compile(null, 1.5);
        var items = new List<StoryboardDrawItem>();
        compiled.Sampler.Sample(1, items);
        check(deferred.VideoClips.Count == 0 && compiled.VideoClips.Count == 0 && compiled.Document.VideoClips.Count == 1 &&
              compiled.PlaybackEndSeconds == 2 && items is [{ Id: "base" }],
            "UVSB deferred gameplay can determine the outro without opening MP4s");
        var failed = compiled.PreparePlaybackVideos(default);
        check(failed.Clips.Count == 0 && failed.Diagnostics is [{ Code: "UVSB105", SourceName: "storyboard/acts/scene.uvsb", ObjectId: "reel" }],
            "UVSB isolated playback preflight reports missing used media but ignores unused declarations");
        File.WriteAllBytes(mp4, Fixture());
        var ready = compiled.PreparePlaybackVideos(default);
        check(ready.Diagnostics.Count == 0 && ready.Clips is [{ Clip.Id: "cut", Clip.EndSeconds: 2 }],
            "UVSB deferred preflight prepares source-bounded clips beyond the recording end");
        check(StoryboardValidation.CheckPack(root, "pulse").Diagnostics.Any(error => error is
                  { Code: "UVSB105", ChartId: "pulse", ObjectId: "unused" }),
            "UVSB strict CheckPack still probes all declared videos, including unused assets");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try
        {
            compiled.PreparePlaybackVideos(canceled.Token);
            check(false, "UVSB canceled playback preflight does not return media failures");
        }
        catch (OperationCanceledException error)
        {
            check(error.CancellationToken == canceled.Token, "UVSB canceled playback preflight does not return media failures");
        }
    }

    private static StoryboardResult<StoryboardDocument> Parse(string body) =>
        StoryboardValidation.CheckSourceText("storyboard 0\n" + body);

    // Builds container structures, not encoded pictures. This fixture never runs an external encoder or decoder.
    private static byte[] Fixture(string tag = "avc1", ushort width = 1920, ushort height = 1080,
        uint scale = 1000, uint delta = 250, bool reordered = false, bool variable = false, bool brokenComposition = false,
        bool audioOnly = false, bool addAudio = false, bool external = false, bool badOrigin = false, bool badSync = false,
        bool fragmented = false, uint? editedDuration = null, uint mediaPadding = 0,
        uint movieScale = 1000, bool competingSizes = false, bool badConfig = false, uint? displayWidth = null,
        uint? displayHeight = null, bool movieTransform = false, bool trackAperture = false, byte[][]? sampleExtensions = null)
    {
        var data = Box("mdat", new byte[4]);
        var ftyp = Box("ftyp", "isom"u8.ToArray(), U32(0), "mp42"u8.ToArray());
        var movieDuration = (uint)Math.Ceiling(4.0 * delta * movieScale / scale);
        var mvhd = new byte[100];
        Put32(mvhd, 12, movieScale);
        Put32(mvhd, 16, movieDuration);
        Put32(mvhd, 36, movieTransform ? 0x20000u : 0x10000u);
        Put32(mvhd, 52, 0x10000);
        Put32(mvhd, 68, 0x40000000);
        var tkhd = new byte[84];
        Put32(tkhd, 0, 3);
        Put32(tkhd, 12, 1);
        Put32(tkhd, 20, movieDuration);
        Put32(tkhd, 40, 0x10000);
        Put32(tkhd, 56, 0x10000);
        Put32(tkhd, 72, 0x40000000);
        Put32(tkhd, 76, displayWidth ?? width * 65536u);
        Put32(tkhd, 80, displayHeight ?? height * 65536u);
        var mdhd = new byte[24];
        Put32(mdhd, 12, scale);
        Put32(mdhd, 16, 4 * delta + mediaPadding);
        var handler = Box("hdlr", U32(0, 0), (audioOnly ? "soun"u8 : "vide"u8).ToArray(), new byte[13]);
        var visual = new byte[78];
        Put16(visual, 6, 1);
        Put16(visual, 24, width);
        Put16(visual, 26, height);
        var (configTag, config) = tag switch
        {
            "hvc1" => ("hvcC", Convert.FromHexString("0101600000009000000000005DF000FCFDF8F800000F03A00001000140A10001000142A20001000144")),
            "av01" => ("av1C", Convert.FromHexString("81050C00")),
            _ => ("avcC", Convert.FromHexString(badConfig ? "0142001EFFE100106701000168" : "0142001EFFE100016701000168"))
        };
        var origin = badOrigin ? 0u : (uint)(ftyp.Length + 8);
        var stbl = Box("stbl",
            Box("stsd", U32(0, 1), Box(tag, [visual, Box(configTag, config), .. sampleExtensions ?? []])),
            Box("stts", variable ? U32(0, 2, 2, delta - 1, 2, delta + 1) : U32(0, 1, 4, delta)),
            Box("stsz", U32(0, 1, 4)),
            competingSizes ? Box("stz2", U32(0, 8, 4, 0x01010101)) : [],
            Box("stsc", U32(0, 1, 1, 4, 1)),
            Box("stco", U32(0, 1, origin)),
            reordered ? Box("ctts", U32(0, 4, 1, delta, 1, delta * 2, 1, brokenComposition ? delta : 0, 1, delta)) : [],
            reordered || badSync ? Box("stss", U32(0, 2, badSync ? 2u : 1u, 4)) : []);
        var dinf = Box("dinf", Box("dref", U32(0, 1), Box("url ", U32(external ? 0u : 1))));
        var minf = Box("minf", Box("vmhd", U32(1, 0, 0)), dinf, stbl);
        var track = Box("trak", Box("tkhd", tkhd), trackAperture ? Box("tapt", Box("clef", U32(0, 1920u << 16, 1080u << 16))) : [],
            reordered ? Box("edts", Box("elst", U32(0, 1, editedDuration ?? movieDuration, delta, 0x10000))) : [],
            Box("mdia", Box("mdhd", mdhd), handler, minf));
        byte[] additionalTrack = addAudio ? Box("trak", Box("mdia", Box("hdlr", U32(0, 0), "soun"u8.ToArray(), new byte[13]))) : [];
        return [.. ftyp, .. data, .. Box("moov", Box("mvhd", mvhd), track, additionalTrack, fragmented ? Box("mvex") : [])];
    }

    private static byte[] U32(params uint[] values)
    {
        var result = new byte[4 * values.Length];
        for (var i = 0; i < values.Length; i++) Put32(result, 4 * i, values[i]);
        return result;
    }

    private static byte[] Box(string type, params byte[][] items) =>
        [.. U32((uint)items.Sum(item => item.Length) + 8), .. Encoding.ASCII.GetBytes(type), .. items.SelectMany(item => item)];

    private static void Put32(byte[] target, int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(target.AsSpan(at), value);
    private static void Put16(byte[] target, int at, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(target.AsSpan(at), value);

    private sealed class MetadataOnlyStream(byte[] file) : MemoryStream(file)
    {
        private readonly long _sampleStart = BinaryPrimitives.ReadUInt32BigEndian(file) + 8L;

        public override int Read(Span<byte> buffer)
        {
            if (Position < _sampleStart + 4 && Position + buffer.Length > _sampleStart)
                throw new InvalidOperationException("Preflight should not read encoded samples.");
            return base.Read(buffer);
        }
    }

    private sealed class CancelOnFirstReadStream(byte[] file, CancellationTokenSource cancellation) : MemoryStream(file)
    {
        internal int Reads { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            var count = base.Read(buffer);
            if (++Reads == 1) cancellation.Cancel();
            return count;
        }
    }

    private sealed class OversizedStream : MemoryStream
    {
        public override long Length => StoryboardVideoLimits.MaxFileBytes + 1L;
        public override int Read(Span<byte> buffer) => throw new InvalidOperationException("Oversized stream should not be read.");
    }

    private static void WritePack(string root)
    {
        File.WriteAllText(Path.Combine(root, "storyboard", "index.json"), """{"version":0,"charts":{"pulse":"acts/scene.uvsb"}}""");
        File.WriteAllBytes(Path.Combine(root, "meta.json"), V2JsonEncoder.EncodePack(new V2Pack
        {
            Id = "storyboard.video", Revision = 1, Title = "Video fixture", Artist = "Core Tests", Audio = "tone.wav",
            Charts = [new() { Id = "pulse", File = "chart.json", Difficulty = V2Difficulty.Casual, Unrated = true, Charters = ["Core Tests"] }]
        }));
        File.WriteAllBytes(Path.Combine(root, "chart.json"), V2JsonEncoder.EncodeChart(new V2Chart
        {
            ChartId = "pulse", AudioOffsetSec = 0, Bpms = [new(ExactBarTime.Zero, 120)], NotesLeft = [], NotesRight = [], NotesCenter = [new V2BasicNote
            {
                Id = "tap", Type = V2NoteType.Tap, Time = new ExactBarTime(0, 1, 4), Center = 2.5, Width = 1
            }]
        }));
        const int sampleRate = 8000;
        var samples = new byte[2 * sampleRate * 2];
        using var wav = new BinaryWriter(File.Create(Path.Combine(root, "tone.wav")));
        wav.Write("RIFF"u8);
        wav.Write(36 + samples.Length);
        wav.Write("WAVEfmt "u8);
        wav.Write(16);
        wav.Write((short)1);
        wav.Write((short)1);
        wav.Write(sampleRate);
        wav.Write(sampleRate * 2);
        wav.Write((short)2);
        wav.Write((short)16);
        wav.Write("data"u8);
        wav.Write(samples.Length);
        wav.Write(samples);
    }
}
