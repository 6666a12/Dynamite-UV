using System.Text;
using System.Text.Json.Nodes;
using DynamiteUniverse.Shared.Chart.V2;
using static CoreTests.CoreTestSupport;

namespace CoreTests;

internal static class V3ChartFormatTests
{
    internal static void Run()
    {
        var schema = Path.Combine(FindRepositoryRoot(), "schemas", "chart-format-v3");
        var fixture = Path.Combine(schema, "examples", "motion-pack");
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(schema, "vectors", "gameplay-digest-motion.json")))!;
        var meta = File.ReadAllText(Path.Combine(fixture, "meta.json"));
        var source = File.ReadAllText(Path.Combine(fixture, "motion.json"));
        var audio = File.ReadAllBytes(Path.Combine(fixture, "silence.wav"));
        var pack = V2JsonDecoder.DecodePack(meta);
        var chart = V2JsonDecoder.DecodeChart(source);
        var tap = chart.NotesCenter[0];
        var path = (V2PathNote)chart.NotesCenter[1];
        Check(pack.FormatVersion == 3 && pack.FormatMinor == 0 && chart.FormatVersion == 3 && chart.FormatMinor == 0 &&
            chart.ScrollSpeeds.Select(scroll => scroll.Value).SequenceEqual(new double[] { -1, 0, 1 }), "v3 strictly decodes signed global scroll");
        Check(tap.SpeedKeys.Select(key => key.Offset).SequenceEqual(new[] { Bar(-1, 2), Bar(1, 4) }) &&
            path.HeadPositionKeys[0].Offset == Bar(-1, 8) && path.Nodes[0].PositionKeys[0].Value == .5,
            "signed improper offsets preserve exact parent/head/node anchors");
        var encoded = V2JsonEncoder.EncodeChart(chart);
        Check(V2JsonEncoder.EncodeChart(V2JsonDecoder.DecodeChart(encoded)).SequenceEqual(encoded) &&
            Encoding.UTF8.GetString(encoded).Contains("t * t", StringComparison.Ordinal), "v3 round-trip is byte-deterministic and preserves formula source");
        Check(V2JsonDecoder.DecodePack(V2JsonEncoder.EncodePack(pack)).FormatVersion == 3, "v3 pack round-trip keeps major");

        var loaded = V2Integration.LoadStrict(fixture, "motion");
        Check(loaded.RulesetId == (string?)vector["rulesetId"] && loaded.GameplayDigest == (string?)vector["gameplayDigest"] &&
            loaded.DigestResult.CanonicalJson == (string?)vector["canonicalJson"], "v3 original source digest matches independent fixture vector");
        Check(ReferenceEquals(loaded.RuntimeChart.V2Metadata!.SourceChart, loaded.SemanticChart) &&
            ((V2PathNote)loaded.SemanticChart.NotesCenter[1]).Nodes[0].PositionKeys.Count == 2,
            "adapter retains all authored motion tracks without rebaking storage");

        Check(V2Format.IsValidMotionSpeed(0) && V2Format.IsValidMotionSpeed(0.001) &&
            V2Format.IsValidMotionSpeed(-64) && !V2Format.IsValidMotionSpeed(0.0009) &&
            !V2Format.IsValidMotionSpeed(-0.1234) && !V2Format.IsValidMotionSpeed(64.001),
            "v3 speeds allow zero and thousandth increments with a 0.001 minimum nonzero magnitude");
        string Digest(V2Chart candidate) => V2GameplayDigest.Compute(candidate, pack.Charts[0], audio).Sha256;
        foreach (var edited in new[]
        {
            chart with { ScrollSpeeds = [chart.ScrollSpeeds[0] with { Value = -2 }, ..chart.ScrollSpeeds.Skip(1)] },
            chart with { NotesCenter = [tap with { SpeedKeys = [tap.SpeedKeys[0] with { Value = -2 }, tap.SpeedKeys[1]] }, path] },
            chart with { NotesCenter = [tap with { PositionKeys = [tap.PositionKeys[0] with { Value = -2 }, tap.PositionKeys[1]] }, path] },
            chart with { NotesCenter = [tap, path with { PositionKeys = [path.PositionKeys[0] with { Value = -2 }, path.PositionKeys[1]] }] },
            chart with { NotesCenter = [tap, path with { HeadPositionKeys = [path.HeadPositionKeys[0] with { Value = -.5 }, path.HeadPositionKeys[1]] }] },
            chart with { NotesCenter = [tap, path with { Nodes = [path.Nodes[0] with { PositionKeys = [] }] }] },
        }) Check(Digest(edited) != loaded.GameplayDigest, "authored change to an effective motion field changes v3 BEST identity");
        Check(Digest(chart with { NotesCenter = [tap with { Id = "renamed", SpeedKeys = [tap.SpeedKeys[0] with { CustomExpr = "t*t" }, tap.SpeedKeys[1]] }, path] }) ==
            loaded.GameplayDigest, "motion digest ignores source IDs and canonical-equivalent expression whitespace");
        var neutral = chart with { NotesCenter = [tap with { SpeedKeys = [], PositionKeys = [] }] };
        Check(Digest(neutral) == Digest(neutral with { NotesCenter = [tap with { SpeedKeys = [Key(0, 1)], PositionKeys = [Key(0, -0.0)] }] }),
            "default-valued motion tracks and omission share the same gameplay digest");

        void Reject(Action<JsonNode> mutate, string pointer)
        {
            var bad = JsonNode.Parse(source)!;
            mutate(bad);
            ExpectReject(() => V2JsonDecoder.DecodeChart(bad.ToJsonString()), pointer);
        }
        Reject(j => j["formatMinor"] = 0, "/formatMinor");
        Reject(j => j["formatVersion"] = 4, "/formatVersion");
        Reject(j => j["notesCenter"]![0]!["scrollSpeedMultiplier"] = 1, "/notesCenter/0/scrollSpeedMultiplier");
        Reject(j => j["notesCenter"]![0]!["speedKeys"]![0]!["offset"]!["numerator"] = -2, "/notesCenter/0/speedKeys/0/offset");
        Reject(j => j["notesCenter"]![0]!["speedKeys"]![0]!["offset"]!["numerator"] = long.MaxValue,
            "/notesCenter/0/speedKeys/0/offset/numerator");
        Reject(j => j["notesCenter"]![0]!["speedKeys"]![1]!["curveToNext"] = "linear", "/notesCenter/0/speedKeys/1/curveToNext");
        Reject(j => j["notesCenter"]![0]!["positionKeys"]![1]!["offset"]!["numerator"] = 1, "/notesCenter/0/positionKeys/1/offset");
        Reject(j => j["notesCenter"]![1]!["positionKeys"]![1]!["offset"]!["numerator"] = 3, "/notesCenter/1/positionKeys/1/offset");
        Reject(j => j["notesCenter"]![1]!["headPositionKeys"]![1]!["offset"]!["numerator"] = 1, "/notesCenter/1/headPositionKeys/1/offset");
        Reject(j => j["notesCenter"]![1]!["nodes"]![0]!["positionKeys"]![1]!["offset"]!["numerator"] = 1,
            "/notesCenter/1/nodes/0/positionKeys/1/offset");
        Reject(j => j["notesCenter"]![0]!["speedKeys"]![1]!["offset"] = j["notesCenter"]![0]!["speedKeys"]![0]!["offset"]!.DeepClone(),
            "/notesCenter/0/speedKeys/1/offset");
        Reject(j => j["scrollSpeeds"]![0]!["value"] = -0.0009, "/scrollSpeeds/0/value");
        Reject(j => j["scrollSpeeds"]![0]!["value"] = -0.1234, "/scrollSpeeds/0/value");
        Reject(j => j["notesCenter"]![0]!["speedKeys"]![0]!["value"] = -0.0009,
            "/notesCenter/0/speedKeys/0/value");
        Reject(j => j["notesCenter"]![0]!["speedKeys"]![0]!["value"] = -0.1234,
            "/notesCenter/0/speedKeys/0/value");
        Check(V2JsonDecoder.DecodeChart(source.Replace("\"value\": -1,\n      \"curveToNext\": \"hold\"", "\"value\": -0.001,\n      \"curveToNext\": \"hold\"", StringComparison.Ordinal)).ScrollSpeeds[0].Value == -0.001,
            "v3 accepts the minimum nonzero thousandth speed");
        Check(V2JsonDecoder.DecodeChart(source).ScrollSpeeds[1].Value == 0,
            "v3 retains the exact zero-speed stop value");
        Reject(j => j["scrollSpeeds"]![0]!["value"] = -65, "/scrollSpeeds/0/value");
        Reject(j => j["notesCenter"]![0]!["positionKeys"]![0]!["value"] = 2e15, "/notesCenter/0/positionKeys/0/value");
        Reject(j => j["notesCenter"]![0]!["width"] = 2e15, "/notesCenter/0/positionKeys");
        Reject(j => j["timing"]!["bpms"]![0]!["bpm"] = double.Epsilon, "/timing/bpms/0/bpm");
        Reject(j => j["notesCenter"]![1]!["nodes"]![0]!["time"] = JsonNode.Parse("""{"bar":1000000000,"numerator":0,"denominator":1}"""),
            "/notesCenter/1/nodes/0/time");
        ExpectReject(() => V2SemanticValidator.ValidateChart(chart with
        {
            Bpms = [new(ExactBarTime.Zero, 120), new(ExactBarTime.One, 120), new(ExactBarTime.One + Bar(1, 2_000_000_000), 120)],
            AudioOffsetSec = 1e8,
        }), "/timing/bpms/2/time");
        ExpectReject(() => V2SemanticValidator.ValidateChart(chart with
        {
            NotesCenter = [path with { PositionKeys = [], HeadPositionKeys = [], Nodes = [path.Nodes[0] with
                { Time = path.Time + Bar(1, 2_000_000_000), PositionKeys = [] }] }],
            AudioOffsetSec = 1e8,
        }), "/notesCenter/0/nodes/0/time");
        Reject(j =>
        {
            var keys = j["notesCenter"]![0]!["speedKeys"]!;
            keys[0]!["value"] = -64;
            keys[0]!["customExpr"] = "t+4*t*(1-t)";
            keys[1]!["value"] = 64;
        }, "/notesCenter/0/speedKeys/0/customExpr");
        Reject(j =>
        {
            var scroll = j["scrollSpeeds"]!;
            scroll[0]!["value"] = -64;
            scroll[0]!["curveToNext"] = "custom";
            scroll[0]!["customExpr"] = "t+4*t*(1-t)";
            scroll[1]!["value"] = 64;
        }, "/scrollSpeeds/0/customExpr");
        var old = chart with { FormatVersion = 2, ScrollSpeeds = [] };
        ExpectReject(() => V2JsonEncoder.EncodeChart(old), "/notesCenter/0/speedKeys");
        ExpectReject(() => V2JsonDecoder.DecodeChart(source.Replace("\"formatVersion\": 3", "\"formatVersion\": 2", StringComparison.Ordinal)),
            "/notesCenter/0/speedKeys");
        ExpectReject(() => V2Integration.LoadStrict(meta.Replace("\"formatVersion\": 3", "\"formatVersion\": 2", StringComparison.Ordinal),
            source, "motion", audio), "/formatVersion");
        var probed = false;
        ExpectReject(() => V2Integration.LoadStrict(fixture, "motion", (_, _, _) => { probed = true; return 6; },
            expectedFormatVersion: 2), "/formatVersion");
        Check(!probed, "stale cache major-version guard aborts before audio decoder");
        try { V2Integration.ConvertLegacyChart(loaded.RuntimeChart); Check(false, "v3 runtime is not down-converted"); }
        catch (InvalidDataException) { Check(true, "v3 runtime is not down-converted"); }
        TestPersistence(pack, chart, loaded.GameplayDigest, Path.Combine(fixture, "silence.wav"));
    }

    private static void TestPersistence(V2Pack pack, V2Chart chart, string digest, string audioPath)
    {
        var root = Directory.CreateTempSubdirectory("du-v3-format-");
        try
        {
            var package = Path.Combine(root.FullName, "package");
            var copy = Path.Combine(root.FullName, "copy");
            Dictionary<string, V2Chart> Charts(V2Chart item) => new(StringComparer.Ordinal) { [item.ChartId] = item };
            V2PackageCreateRequest Create(V2Chart item) => new()
            {
                Pack = pack, DestinationDirectory = package, Charts = Charts(item),
                ExternalResources = [new(audioPath, "silence.wav")],
            };
            Check(V2PackageWriter.Create(Create(chart)).Digests[chart.ChartId].Sha256 == digest,
                "strict v3 staged create emits known digest");
            var request = new V2PackageWriteRequest
            {
                Pack = pack, SourceDirectory = package, DestinationDirectory = copy, Charts = Charts(chart),
            };
            Check(V2PackageWriter.Write(request).Digests[chart.ChartId].Sha256 == digest &&
                V2Integration.LoadStrict(copy, chart.ChartId).GameplayDigest == digest,
                "strict v3 save-as retains version, audio and all motion fields");

            var empty = chart with { NotesCenter = [] };
            var emptyDestination = Path.Combine(root.FullName, "draft");
            Check(V2PackageWriter.Create(Create(empty) with { DestinationDirectory = emptyDestination, Editable = true }).Digests.Count == 0 &&
                V2JsonDecoder.DecodeChartFile(Path.Combine(emptyDestination, "motion.json"), requireMainJudgement: false).FormatVersion == 3,
                "empty v3 authoring package persists, reopens and makes no play digest");
            ExpectReject(() => V2Integration.LoadStrict(emptyDestination, chart.ChartId), "/");

            var older = chart with { FormatVersion = 2, ScrollSpeeds = [], NotesCenter = [chart.NotesCenter[0] with { SpeedKeys = [], PositionKeys = [] }] };
            ExpectReject(() => V2PackageWriter.Write(request with
            {
                Pack = pack with { FormatVersion = 2 }, Charts = Charts(older),
                DestinationDirectory = Path.Combine(root.FullName, "downgrade"),
            }), "/formatVersion");
            ExpectReject(() => V2PackageWriter.Create(Create(older) with { DestinationDirectory = Path.Combine(root.FullName, "mixed") }),
                "/formatVersion");
            var second = pack.Charts[0] with { Id = "unselected", File = "unselected.json" };
            File.WriteAllBytes(Path.Combine(copy, "meta.json"), V2JsonEncoder.EncodePack(pack with { Charts = [..pack.Charts, second] }));
            File.WriteAllBytes(Path.Combine(copy, second.File), V2JsonEncoder.EncodeChart(older with { ChartId = second.Id }));
            ExpectReject(() => V2Integration.LoadStrict(copy, chart.ChartId), "/formatVersion");
        }
        finally { root.Delete(recursive: true); }
    }

    private static void ExpectReject(Action action, string pointer)
    {
        try { action(); Check(false, $"v3 rejects invalid data at {pointer}"); }
        catch (V2DiagnosticException e) { Check(e.JsonPointer == pointer, $"v3 rejects at {pointer}, found {e.JsonPointer}"); }
    }

    private static ExactBarTime Bar(int numerator, int denominator) => ExactBarTime.FromFraction(numerator, denominator);
    private static V3MotionKey Key(int offset, double value) => new() { Offset = Bar(offset, 1), Value = value };
}
