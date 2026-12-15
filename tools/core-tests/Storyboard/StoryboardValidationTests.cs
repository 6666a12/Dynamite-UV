using System.Globalization;
using System.Text;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Sdk;

namespace CoreTests;

internal static class StoryboardValidationTests
{
    private const string CuePath = "acts/cue.uvsb";
    private const string CueSource = "storyboard/" + CuePath;
    private const string Cue = """
        storyboard 0
        asset "card" file="textures/card.png"
        region "crop" asset="card" x=6 y=1 width=2 height=3
        sprite "cue" asset="crop" clock="bar" { active from="1" until="2" }
        """;

    // Valid signature and IHDR (8×4 RGBA), intentionally without pixel data: validation only preflights PNG metadata.
    private static readonly byte[] PngHeader = Convert.FromHexString(
        "89504E470D0A1A0A0000000D4948445200000008000000040806000000B3CD7EF0");

    internal static void Run(Action<bool, string> check)
    {
        var scratch = Directory.CreateTempSubdirectory("du-storyboard-validation-").FullName;
        try
        {
            var directory = BuildDirectories.PhysicalPath(scratch);
            SourceOnly(directory, check);
            LargeSource(directory, check);
            BindingAndTimelines(directory, check);
            StageAttachment(directory, check);
            MissingPackAndUnbound(directory, check);
            InvalidIndex(directory, check);
            InvalidChartAndAssets(directory, check);
            SharedAudioError(directory, check);
            WorkingSetWarning(directory, check);
        }
        finally { Directory.Delete(scratch, recursive: true); }
    }

    private static void SourceOnly(string directory, Action<bool, string> check)
    {
        var path = Path.Combine(directory, "standalone.uvsb");
        File.WriteAllText(path, Cue);
        var source = StoryboardValidation.CheckSource(path);
        check(source.Diagnostic is null && source.Value is { UsesBarClock: true } document &&
              document.Assets.ContainsKey("card") && document.Regions.ContainsKey("crop"),
            "UVSB source check: accepts bar clock and crop without chart or PNG reads");

        File.WriteAllText(path, Cue.Replace("asset=\"crop\"", "asset=\"unknown\"", StringComparison.Ordinal));
        source = StoryboardValidation.CheckSource(path);
        check(source.Value is null && source.Diagnostic is { Severity: StoryboardDiagnosticSeverity.Error, ObjectId: "cue" },
            "UVSB source check: still rejects undeclared image references");

        // These are source-level failures: none needs the files or a chart to determine validity.
        foreach (var declaration in new[] {
            "asset \"art\" file=\"cover.jpg\"", "asset \"art\" file=\"cover\\u{e0001}.png\"",
            "asset \"dir\" file=\"a.png\"; video-asset \"nested\" file=\"a.png/v.mp4\"",
            "video-asset \"nested\" file=\"a.png/v.mp4\"; asset \"dir\" file=\"a.png\"" })
        {
            var text = "storyboard 0\n" + declaration;
            File.WriteAllText(path, text);
            check(StoryboardValidation.CheckSourceText(text, "draft").Diagnostic is { Code: "UVSB031", Line: 2 } &&
                  StoryboardValidation.CheckSource(path).Diagnostic is { Code: "UVSB031", Line: 2 },
                "UVSB draft and saved source agree on extension, Unicode and file/directory roles: " + declaration);
        }
        check(StoryboardValidation.CheckSourceText("storyboard 0\nasset \"one\" file=\"图/谱.PNG\"; asset \"alias\" file=\"图/谱.PNG\"").Value is not null,
            "UVSB legitimate portable names and exact aliases still pass without a PNG read");

        // Replacement decoding would silently accept the bad byte inside a comment.
        WriteInvalidUtf8(path, "storyboard 0\n//", "\n");
        source = StoryboardValidation.CheckSource(path);
        check(source.Value is null && source.Diagnostic is { Code: "UVSB001", Severity: StoryboardDiagnosticSeverity.Error },
            "UVSB source check: rejects malformed UTF-8 even in comments");

        File.WriteAllText(path, """
            storyboard 0
            shape "rect" kind="rect" width=2 width=2 height=2 clock="media-ms" { active from=0 until=1 }
            """);
        source = StoryboardValidation.CheckSource(path);
        check(source.Value is null && source.Diagnostic is { Code: "UVSB003", Line: 2, Column: > 1 },
            "UVSB source check: rejects duplicate identical properties and preserves source location");

        var unsaved = StoryboardValidation.CheckSourceText("""
            storyboard 0
            shape "invalid" kind="rect" width=20 height=20 clock="media-ms" {
                active from=0 until=10
                track "scale.x" { key at=0 value=0 ease="back-in"; key at=10 value=1 }
            }
            """, "draft.uvsb");
        check(unsaved.Value is null && unsaved.Diagnostic is
                  { Code: "UVSB042", SourceName: "draft.uvsb", ObjectId: "invalid", Line: 4 },
            "UVSB source check: GUI buffer reports actual negative scale without reading a file or chart");

        File.WriteAllText(path, "storyboard 1");
        source = StoryboardValidation.CheckSource(path);
        check(source.Value is null && source.Diagnostic is { Code: "UVSB010" },
            "UVSB source check: rejects unsupported script versions");
    }

    private static void LargeSource(string directory, Action<bool, string> check)
    {
        const int keyCount = 12_010;
        // Multi-byte comment spans many reader buffers and pushes the source above the retired byte threshold.
        var source = new StringBuilder("storyboard 0\n//").Append('\u96EA', 700_000).Append("\n")
            .Append("shape \"large\" kind=\"rect\" width=1 height=1 clock=\"media-ms\" {\n")
            .Append("active from=0 until=12010\ntrack \"position.x\" {\n");
        for (var i = 0; i < keyCount; ++i) source.Append("key at=").Append(i).Append(" value=0\n");
        source.Append("}\n}\n");
        var text = source.ToString();
        var parsed = StoryboardValidation.CheckSourceText(text, "large-draft.uvsb");
        var path = Path.Combine(directory, "large-source.uvsb");
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        var loaded = StoryboardValidation.CheckSource(path);
        check(Encoding.UTF8.GetByteCount(text) > 2 * 1024 * 1024 && parsed.Value is not null && loaded.Value is not null &&
              StoryboardSampler.Compile(loaded.Value, new Dictionary<string, StoryboardTextureSize>()).Value is { MaxDrawItems: 1 },
            "UVSB source check: in-memory and local BOM UTF-8 with over 2 MiB and 12,000 nodes remains valid and compiles");

        // A stream reader must not silently switch to UTF-16 or drop an incomplete final scalar.
        File.WriteAllText(path, "storyboard 0\n", Encoding.Unicode);
        check(StoryboardValidation.CheckSource(path).Diagnostic is { Code: "UVSB001" },
            "UVSB source check: rejects a UTF-16 BOM instead of auto-detecting another encoding");
        File.WriteAllBytes(path, [.. "storyboard 0\n//"u8, 0xE9, 0x9B]);
        check(StoryboardValidation.CheckSource(path).Diagnostic is { Code: "UVSB001" },
            "UVSB source check: rejects an incomplete UTF-8 scalar at EOF in a comment");
    }

    private static void StageAttachment(string directory, Action<bool, string> check)
    {
        var pack = NewPack(directory, "stage");
        WriteIndex(pack, """{"version":0,"charts":{"pulse":"acts/cue.uvsb"}}""");
        WriteText(pack, CueSource, """
            storyboard 0
            shape "world" kind="rect" width=32 height=32 clock="media-ms" {
                active from=0 until=1000
                scene3d {
                    camera "lens"
                    model "actor" file="move.GLB" animation="Lift"
                }
            }
            """);
        const string model = "move.GLB";
        void WriteGlb(string animation)
        {
            var json = $$"""
                {"asset":{"version":"2.0"},"buffers":[{"byteLength":4}],"meshes":[{}],"animations":[{"name":"{{animation}}"}]}
                """;
            var bytes = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) & ~3));
            using var writer = new BinaryWriter(File.Create(Path.Combine(pack, "storyboard", "acts", model)));
            writer.Write("glTF"u8);
            writer.Write(2);
            writer.Write(32 + bytes.Length);
            writer.Write(bytes.Length);
            writer.Write("JSON"u8);
            writer.Write(bytes);
            writer.Write(4);
            writer.Write("BIN\0"u8);
            writer.Write(0);
        }

        WriteGlb("Lift");
        var loaded = StoryboardAttachment.Prepare(pack, CuePath, skipVideoMedia: true).Compile(null, 2);
        var playback = loaded.WithoutStageData();
        check(playback.StageData.Count == 0 && loaded.StageData[model].Length > 0 &&
            ReferenceEquals(playback.Sampler, loaded.Sampler) && ReferenceEquals(playback.TexturePlan, loaded.TexturePlan),
            "Release gameplay import buffers without modifying the source snapshot or playback state");
        WriteGlb(@"\ud800");
        try
        {
            StoryboardAttachment.Prepare(pack, CuePath, skipVideoMedia: true);
            check(false, "Malformed GLB must be rejected during gameplay attachment");
        }
        catch (StoryboardAttachmentException e)
        {
            check(e.Diagnostic is { Code: "UVSB100", ObjectId: "actor", Line: 6, Column: > 1, SourceName: CueSource } &&
                e.Diagnostic.Message.Contains(model), "Gameplay can skip malformed GLB with a located resource error");
        }
        var preview = StoryboardValidation.OpenBoundPreview(pack, "pulse");
        check(preview.Preview == null && preview.Check.Diagnostics.Any(d => d is { Code: "UVSB100", ObjectId: "actor" }),
            "Preview reports malformed GLB without returning a sampler");
    }

    private static void BindingAndTimelines(string directory, Action<bool, string> check)
    {
        var pack = NewPack(directory, "timelines");
        WriteCue(pack);
        WriteIndex(pack, """{"version":0,"charts":{"pulse":"acts/cue.uvsb","Pulse":"acts/cue.uvsb"}}""");
        var result = StoryboardValidation.CheckPack(pack);
        var slow = result.Charts.FirstOrDefault(chart => chart.ChartId == "pulse");
        var fast = result.Charts.FirstOrDefault(chart => chart.ChartId == "Pulse");
        check(result.IsValid && result.Diagnostics.Count == 0 && result.Charts.Count == 2 &&
              slow is { ScriptPath: CuePath, Status: StoryboardChartCheckStatus.Valid } &&
              fast is { ScriptPath: CuePath, Status: StoryboardChartCheckStatus.Valid },
            "UVSB pack check: preserves exact case-variant chart IDs bound to the same nested script");
        // The cue starts at bar 1 (240/BPM + offset) and uses three 256-byte aligned crop rows.
        const long cropBytes = 3 * 256;
        check(slow is { WorkingSet: { PeakSlots: 1, PeakSlotsAtSeconds: 2.25, PeakBytes: cropBytes, PeakBytesAtSeconds: 2.25 } } &&
              fast is { WorkingSet: { PeakSlots: 1, PeakSlotsAtSeconds: 0.5, PeakBytes: cropBytes, PeakBytesAtSeconds: 0.5 } },
            "UVSB pack check: shared script working sets use each chart's own BPM and audio offset");

        var a = StoryboardValidation.OpenBoundPreview(pack, "pulse");
        var b = StoryboardValidation.OpenBoundPreview(pack, "Pulse");
        var draws = new List<StoryboardDrawItem>();
        bool HasCue(StoryboardBoundPreview preview, double second)
        {
            preview.Sampler.Sample(second, draws);
            return draws is [{ Id: "cue", Image.Crop.Width: 2, Image.Crop.Height: 3 }];
        }
        check(a.Preview is { RecordingDurationSeconds: 6, PlaybackEndSeconds: 4.25, AudioRelativePath: "tone.wav" } pa &&
              b.Preview is { PlaybackEndSeconds: 1.5 } pb && pa.ScriptDirectory == Path.Combine(pack, "storyboard", "acts") &&
              pa.Document.Assets["card"] == "textures/card.png" && a.Check.Charts.Single() == slow && b.Check.Charts.Single() == fast &&
              !HasCue(pa, .5) && HasCue(pb, .5) && HasCue(pa, 2.25) && !HasCue(pa, 4.25) && HasCue(pa, 2.25),
            "saved binding preview reuses exact chart timing, crop and nested source; reverse seek matches and end is exclusive");
        WriteIndex(pack, """{"version":0,"charts":{"Pulse":"acts/cue.uvsb"}}""");
        var unbound = StoryboardValidation.OpenBoundPreview(pack, "pulse");
        check(unbound is { Preview: null, Check.IsValid: true } && unbound.Check.Charts.Single().Status == StoryboardChartCheckStatus.NotBound &&
              StoryboardValidation.OpenBoundPreview(pack, "PULSE") is { Preview: null, Check.IsValid: false },
            "read-only preview never substitutes a sibling binding or treats an unknown ID as unbound");
        File.Delete(Path.Combine(pack, "storyboard", "acts", "textures", "card.png"));
        var broken = StoryboardValidation.OpenBoundPreview(pack, "Pulse");
        check(broken.Preview is null && HasError(broken.Check, "UVSB101", "Pulse"),
            "preview returns the real asset location on failure, not a stale sampler");
        WriteText(pack, CueSource, "storyboard 0\nbackdrop mode=\"replace\" color=\"#13579B\"");
        check(StoryboardValidation.OpenBoundPreview(pack, "Pulse").Preview is
              { PlaybackEndSeconds: 0, DisplayEndSeconds: 6, Document.Backdrop.Mode: StoryboardBackdropMode.Replace },
            "a backdrop-only saved attachment stays on screen for the recording without extending authored time");
    }

    private static void MissingPackAndUnbound(string directory, Action<bool, string> check)
    {
        var missing = StoryboardValidation.CheckPack(Path.Combine(directory, "missing"));
        check(!missing.IsValid && HasError(missing, "UVSB102"),
            "UVSB pack check: nonexistent package is an error, not an unbound package");
        var manifestless = StoryboardValidation.CheckPack(Directory.CreateDirectory(Path.Combine(directory, "empty")).FullName);
        check(!manifestless.IsValid && HasError(manifestless, "UVSB102"),
            "UVSB pack check: an existing directory without a v2 manifest is not a package");

        var pack = NewPack(directory, "unbound");
        WriteText(pack, "storyboard/unbound.uvsb", "not a storyboard");
        var noIndex = StoryboardValidation.CheckPack(pack);
        check(noIndex.IsValid && noIndex.Diagnostics.Count == 0 && noIndex.Charts.Count == 2 &&
              noIndex.Charts.All(chart => chart is
                  { ScriptPath: null, Status: StoryboardChartCheckStatus.NotBound, WorkingSet: null }),
            "UVSB pack check: a valid package without an index is unbound; loose scripts are ignored");

        WriteText(pack, "storyboard/empty.uvsb", "storyboard 0");
        WriteIndex(pack, """{"version":0,"charts":{"Pulse":"empty.uvsb","PULSE":"orphan.uvsb"}}""");
        var selection = StoryboardValidation.CheckPack(pack, "pulse");
        check(selection.IsValid && selection.Charts.Count == 1 && selection.Charts[0] is
                  { ChartId: "pulse", ScriptPath: null, Status: StoryboardChartCheckStatus.NotBound, WorkingSet: null },
            "UVSB pack check: selecting a declared chart without an exact binding gives NotBound");
        var all = StoryboardValidation.CheckPack(pack);
        check(all.IsValid && all.Diagnostics.Any(diagnostic => diagnostic is
                  { Code: "UVSB104", Severity: StoryboardDiagnosticSeverity.Warning, ChartId: "PULSE" }) &&
              all.Diagnostics.All(diagnostic => diagnostic.Severity == StoryboardDiagnosticSeverity.Warning),
            "UVSB pack check: unknown case-variant index binding warns without reading its missing script");
        var unknown = StoryboardValidation.CheckPack(pack, "PULSE");
        check(!unknown.IsValid && HasError(unknown, "UVSB102"),
            "UVSB pack check: an index entry is not a declaration of the requested chart ID");
    }

    private static void InvalidIndex(string directory, Action<bool, string> check)
    {
        var pack = NewPack(directory, "index-errors");
        WriteText(pack, "outside.uvsb", "storyboard 0");
        foreach (var (json, label, pointer) in new[]
        {
            ("""{"version":1,"charts":{}}""", "unsupported version", "/version"),
            ("""{"version":0,"version":0,"charts":{}}""", "duplicate root property", "/version"),
            ("""{"version":0,"charts":{"pulse":"cue.uvsb","pu\u006cse":"cue.uvsb"}}""", "duplicate decoded binding key", "/charts/pulse"),
            ("""{"version":0,"charts":{"pulse":"../outside.uvsb"}}""", "unsafe relative path", "/charts/pulse")
        })
        {
            WriteIndex(pack, json);
            var result = StoryboardValidation.CheckPack(pack, "Pulse");
            check(!result.IsValid && result.Diagnostics.Any(diagnostic => diagnostic is
                      { Code: "UVSB100", Severity: StoryboardDiagnosticSeverity.Error, SourceName: "storyboard/index.json" } &&
                  diagnostic.JsonPointer == pointer),
                $"UVSB pack check: {label} reports the index location even when checking another chart");
        }

        WriteInvalidUtf8(Path.Combine(pack, "storyboard", "index.json"),
            """{"version":0,"charts":{"unknown""", "\":\"cue.uvsb\"}}");
        var brokenUtf8 = StoryboardValidation.CheckPack(pack);
        check(!brokenUtf8.IsValid && HasError(brokenUtf8, "UVSB100"),
            "UVSB pack check: malformed UTF-8 in an otherwise ignorable index key is an error");
    }

    private static void InvalidChartAndAssets(string directory, Action<bool, string> check)
    {
        var pack = NewPack(directory, "asset-errors");
        var png = WriteCue(pack);
        WriteText(pack, "storyboard/empty.uvsb", "storyboard 0");
        WriteIndex(pack, """{"version":0,"charts":{"pulse":"acts/cue.uvsb","Pulse":"empty.uvsb"}}""");

        File.WriteAllBytes(png, PngHeader[..^1]);
        AssertInvalid(StoryboardValidation.CheckPack(pack), "UVSB101", "truncated PNG header");
        File.WriteAllBytes(png, new byte[PngHeader.Length]);
        AssertInvalid(StoryboardValidation.CheckPack(pack), "UVSB101", "invalid PNG signature");
        File.Delete(png);
        AssertInvalid(StoryboardValidation.CheckPack(pack), "UVSB101", "missing PNG");
        File.WriteAllBytes(png, PngHeader);

        var script = WriteText(pack, CueSource,
            Cue.Replace("x=6", "x=7", StringComparison.Ordinal));
        var badCrop = StoryboardValidation.CheckPack(pack);
        AssertInvalid(badCrop, "UVSB051", "crop exceeds actual PNG dimensions");
        check(badCrop.Diagnostics.Any(diagnostic => diagnostic is
                  { Code: "UVSB051", ObjectId: "crop", SourceName: CueSource, Line: 3 }),
            "UVSB pack check: compiler crop diagnostic retains package-relative source and object location");

        WriteInvalidUtf8(script, "storyboard 0\n//", "\n");
        AssertInvalid(StoryboardValidation.CheckPack(pack), "UVSB001", "malformed UVSB bytes");
        File.WriteAllText(script, Cue);

        // A valid index and UVSB do not make an invalid v2 chart pass package validation.
        WriteText(pack, "charts/slow.json", "{}");
        AssertInvalid(StoryboardValidation.CheckPack(pack), "UVSB102", "invalid v2 chart");

        void AssertInvalid(StoryboardPackCheckResult result, string code, string label)
        {
            check(!result.IsValid && HasError(result, code, "pulse") && result.Charts.Count == 2 &&
                  result.Charts.Any(chart => chart is
                      { ChartId: "pulse", Status: StoryboardChartCheckStatus.Invalid, WorkingSet: null }) &&
                  result.Charts.Any(chart => chart is { ChartId: "Pulse", Status: StoryboardChartCheckStatus.Valid }),
                $"UVSB pack check: {label} invalidates the bound chart without hiding the valid chart");
        }
    }

    private static void SharedAudioError(string directory, Action<bool, string> check)
    {
        var pack = NewPack(directory, "shared-bad-audio");
        WriteCue(pack);
        WriteIndex(pack, """{"version":0,"charts":{"pulse":"acts/cue.uvsb","Pulse":"acts/cue.uvsb"}}""");
        File.WriteAllBytes(Path.Combine(pack, "tone.wav"), "RIFF"u8.ToArray());
        var result = StoryboardValidation.CheckPack(pack);
        check(!result.IsValid && result.Charts.Count == 2 &&
              result.Charts.All(c => c.Status == StoryboardChartCheckStatus.Invalid) &&
              result.Diagnostics.Count(d => d is { Code: "UVSB102", SourceName: "tone.wav" }) == 2 &&
              HasError(result, "UVSB102", "pulse") && HasError(result, "UVSB102", "Pulse"),
            "UVSB pack check reports a shared audio probe failure for every bound chart");
    }

    private static void WorkingSetWarning(string directory, Action<bool, string> check)
    {
        var pack = NewPack(directory, "slot-warning");
        var root = Directory.CreateDirectory(Path.Combine(pack, "storyboard")).FullName;
        var script = new StringBuilder("storyboard 0\n");
        for (var i = 0; i < 129; i++)
        {
            var id = "a" + i.ToString(CultureInfo.InvariantCulture);
            File.WriteAllBytes(Path.Combine(root, id + ".png"), PngHeader);
            script.AppendLine($"asset \"{id}\" file=\"{id}.png\"");
            script.AppendLine($"sprite \"s-{id}\" asset=\"{id}\" clock=\"media-ms\" {{ active from=1000 until=2000 }}");
        }
        WriteText(pack, "storyboard/slots.uvsb", script.ToString());
        WriteIndex(pack, """{"version":0,"charts":{"pulse":"slots.uvsb"}}""");
        var result = StoryboardValidation.CheckPack(pack, "pulse");
        check(result.IsValid && result.Charts.Count == 1 && result.Charts[0] is
                  { Status: StoryboardChartCheckStatus.Valid, WorkingSet: { PeakSlots: 129, PeakSlotsAtSeconds: 1 } } &&
              result.Diagnostics.Any(diagnostic => diagnostic is
                  { Code: "UVSB103", Severity: StoryboardDiagnosticSeverity.Warning, ChartId: "pulse" }) &&
              result.Diagnostics.All(diagnostic => diagnostic.Severity == StoryboardDiagnosticSeverity.Warning),
            "UVSB pack check: 129 simultaneous texture slots report an advisory warning, not an error");

        var large = PngHeader.ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(large.AsSpan(16), 2304);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(large.AsSpan(20), 2048);
        File.WriteAllBytes(Path.Combine(root, "large.png"), large);
        WriteText(pack, "storyboard/slots.uvsb", """
            storyboard 0
            asset "large" file="large.png"
            sprite "late" asset="large" clock="media-ms" { active from=4000 until=5000 }
            """);
        result = StoryboardValidation.CheckPack(pack, "pulse");
        check(result.IsValid && result.Diagnostics.Any(d => d.Code == "UVSB103" &&
              d.Message.Contains("16 MiB realtime upload", StringComparison.Ordinal)),
            "UVSB pack check warns on a late, budget-fitting texture over the realtime upload cap");
    }

    private static bool HasError(StoryboardPackCheckResult result, string code, string? chartId = null) =>
        result.Diagnostics.Any(diagnostic => diagnostic.Code == code &&
            diagnostic.Severity == StoryboardDiagnosticSeverity.Error &&
            (chartId is null || diagnostic.ChartId == chartId));

    private static string NewPack(string directory, string name)
    {
        var root = Path.Combine(directory, name);
        Directory.CreateDirectory(Path.Combine(root, "charts"));
        var slow = Entry("pulse", "charts/slow.json", V2Difficulty.Casual);
        var fast = Entry("Pulse", "charts/fast.json", V2Difficulty.Hard);
        File.WriteAllBytes(Path.Combine(root, "meta.json"), V2JsonEncoder.EncodePack(new V2Pack
        {
            Id = "storyboard.fixture", Revision = 1, Title = "Storyboard Fixture", Artist = "Core Tests",
            Audio = "tone.wav", Charts = [slow, fast]
        }));
        WriteChart(slow, 120, 0.25);
        WriteChart(fast, 240, -0.5);
        WriteSilentWave(Path.Combine(root, "tone.wav"));
        return root;

        static V2ChartEntry Entry(string id, string file, V2Difficulty difficulty) => new()
        {
            Id = id, File = file, Difficulty = difficulty, Unrated = true, Charters = ["Core Tests"]
        };

        void WriteChart(V2ChartEntry entry, double bpm, double offset) =>
            File.WriteAllBytes(Path.Combine(root, entry.File), V2JsonEncoder.EncodeChart(new V2Chart
            {
                ChartId = entry.Id, AudioOffsetSec = offset, Bpms = [new(ExactBarTime.Zero, bpm)],
                NotesLeft = [], NotesRight = [], NotesCenter = [new V2BasicNote
                {
                    Id = "tap", Type = V2NoteType.Tap, Time = new ExactBarTime(1, 0, 1), Center = 2.5, Width = 1
                }]
            }));
    }

    private static void WriteSilentWave(string path)
    {
        const int sampleRate = 8000;
        const int sampleBytes = 2;
        var samples = new byte[6 * sampleRate * sampleBytes];
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + samples.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(sampleRate);
        writer.Write(sampleRate * sampleBytes);
        writer.Write((short)sampleBytes);
        writer.Write((short)(8 * sampleBytes));
        writer.Write("data"u8);
        writer.Write(samples.Length);
        writer.Write(samples);
    }

    private static string WriteCue(string pack)
    {
        WriteText(pack, CueSource, Cue);
        var textures = Directory.CreateDirectory(Path.Combine(pack, "storyboard", "acts", "textures")).FullName;
        var path = Path.Combine(textures, "card.png");
        File.WriteAllBytes(path, PngHeader);
        return path;
    }

    private static void WriteIndex(string pack, string index) => WriteText(pack, "storyboard/index.json", index);

    private static string WriteText(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private static void WriteInvalidUtf8(string path, string prefix, string suffix)
    {
        byte[] bytes = [.. Encoding.UTF8.GetBytes(prefix), 0xff, .. Encoding.UTF8.GetBytes(suffix)];
        File.WriteAllBytes(path, bytes);
    }
}
