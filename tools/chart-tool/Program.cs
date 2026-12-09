using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using DynamiteUniverse.Shared.Chart.V2;

namespace ChartTool;

internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"fatal: {ex.Message}");
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length == 0)
            return Usage();
        return args[0] switch
        {
            "audit-legacy" => RunAudit(args),
            "convert-legacy" => RunConvert(args),
            "validate-v2" => RunValidate(args, V2Format.FormatVersion),
            "validate-v3" => RunValidate(args, V2Format.MotionVersion),
            "digest" => RunDigest(args),
            "self-test" => RunSelfTest(args),
            "--help" or "-h" or "help" => Usage(0),
            _ => Usage(message: $"unknown command '{args[0]}'"),
        };
    }

    private static int RunAudit(string[] args)
    {
        if (args.Length != 2)
            return Usage(message: "audit-legacy requires exactly <pack-dir>");
        var packDiagnostics = new DiagnosticBag();
        var pack = LegacyParser.ParsePack(args[1], packDiagnostics);
        if (pack is null)
        {
            Console.WriteLine("PACK: blocked");
            packDiagnostics.Print(Console.Out, "  ");
            return 1;
        }
        var converted = LegacyConverter.ConvertPack(pack, 1, packDiagnostics, out var chartAudits);
        PrintAudit(pack, converted is null, packDiagnostics, chartAudits, Console.Out);
        return converted is null ? 1 : 0;
    }

    private static int RunConvert(string[] args)
    {
        if (args.Length is < 4 or > 6 || args[2] != "--out")
            return Usage(message:
                "convert-legacy syntax: convert-legacy <pack-dir> --out <dir> [--revision N]");
        long revision = 1;
        if (args.Length > 4)
        {
            if (args.Length != 6 || args[4] != "--revision" ||
                !long.TryParse(args[5], NumberStyles.None, CultureInfo.InvariantCulture, out revision) ||
                revision is < 1 or > TextRules.JsonSafeInteger)
            {
                return Usage(message: "--revision must be a JSON-safe integer >= 1");
            }
        }

        var packDiagnostics = new DiagnosticBag();
        var pack = LegacyParser.ParsePack(args[1], packDiagnostics);
        if (pack is null)
        {
            Console.Error.WriteLine("conversion blocked:");
            packDiagnostics.Print(Console.Error, "  ");
            return 1;
        }
        var converted = LegacyConverter.ConvertPack(pack, revision, packDiagnostics, out var chartAudits);
        if (converted is null)
        {
            PrintAudit(pack, true, packDiagnostics, chartAudits, Console.Out);
            Console.Error.WriteLine("conversion blocked; no output was written");
            return 1;
        }
        if (!PackageWriter.Write(args[3], pack, converted, packDiagnostics))
        {
            PrintAudit(pack, true, packDiagnostics, chartAudits, Console.Error);
            return 1;
        }
        PrintAudit(pack, false, packDiagnostics, chartAudits, Console.Out);
        Console.WriteLine($"WROTE: {Path.GetFullPath(args[3])}");
        return 0;
    }

    private static int RunValidate(string[] args, int version)
    {
        if (args.Length != 2)
            return Usage(message: $"validate-v{version} requires exactly <pack-dir>");
        return V2Commands.Validate(args[1], version);
    }

    private static int RunDigest(string[] args)
    {
        if (args.Length != 4 || args[2] != "--chart" || string.IsNullOrEmpty(args[3]))
            return Usage(message: "digest syntax: digest <pack-dir> --chart <chart-id>");
        return V2Commands.Digest(args[1], args[3]);
    }

    private static int RunSelfTest(string[] args)
    {
        if (args.Length != 1)
            return Usage(message: "self-test takes no arguments");
        return SelfTests.Run();
    }

    private static void PrintAudit(LegacyPack pack, bool blocked, DiagnosticBag packDiagnostics,
        IReadOnlyList<LegacyChartAudit> chartAudits, TextWriter writer)
    {
        writer.WriteLine($"PACK: {pack.Id}{(blocked ? " (blocked)" : "")}");
        packDiagnostics.Print(writer, "  ");
        foreach (var chart in chartAudits)
        {
            writer.WriteLine($"CHART {chart.Difficulty}: {(chart.Converted ? "converted" : "blocked")}");
            if (chart.Metrics is { } audit)
            {
                writer.WriteLine($"  main judgements: baked={audit.BakedTotal} " +
                    $"derived={(audit.DerivedTotal?.ToString(CultureInfo.InvariantCulture) ?? "unavailable")}");
                writer.WriteLine($"  sync flags: baked={audit.BakedSyncCount} " +
                    $"derivable={audit.DerivableSyncCount} mismatches={audit.SyncMismatchCount}");
                writer.WriteLine($"  BPM continuity errors: {audit.ContinuityErrorCount}");
                writer.WriteLine($"  cross-BPM sustains: {audit.CrossBpmSustainCount}");
            }
            chart.Diagnostics.Print(writer, "  ");
        }
    }

    private static int Usage(int exitCode = 2, string? message = null)
    {
        if (message is not null)
            Console.Error.WriteLine($"argument error: {message}");
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  chart-tool audit-legacy <pack-dir>");
        Console.Error.WriteLine("  chart-tool convert-legacy <pack-dir> --out <dir> [--revision N]");
        Console.Error.WriteLine("  chart-tool validate-v2 <pack-dir>");
        Console.Error.WriteLine("  chart-tool validate-v3 <pack-dir>");
        Console.Error.WriteLine("  chart-tool digest <pack-dir> --chart <chart-id>");
        Console.Error.WriteLine("  chart-tool self-test");
        return exitCode;
    }
}

internal static class SelfTests
{
    public static int Run()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "legacy-v1-synthetic-pack");
        if (!Directory.Exists(fixture))
        {
            Console.Error.WriteLine($"SELF-TEST FAIL: fixture not found: {fixture}");
            return 1;
        }
        var temp = Path.Combine(Path.GetTempPath(), "chart-tool-self-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var first = Path.Combine(temp, "first");
            var second = Path.Combine(temp, "second");
            Check(InvokeCommand("audit-legacy", fixture).Status == 0, "valid fixture audit exits 0");
            if (!Convert(fixture, first) || !Convert(fixture, second))
                return 1;
            var firstHashes = HashTree(first);
            var secondHashes = HashTree(second);
            var converted = ReadConvertedPack(fixture);
            Check(firstHashes.SequenceEqual(secondHashes), "conversion output is byte-deterministic");
            Check(File.ReadAllBytes(Path.Combine(first, "meta.json")).SequenceEqual(
                    DynamiteUniverse.Shared.Chart.V2.V2JsonEncoder.EncodePack(
                        V2OutputProjection.ToPack(converted))),
                "converted pack bytes use the shared v2 encoder");
            Check(File.ReadAllBytes(Path.Combine(first, "chart_hard.json")).SequenceEqual(
                    DynamiteUniverse.Shared.Chart.V2.V2JsonEncoder.EncodeChart(
                        V2OutputProjection.ToChart(converted.Charts.Single().Chart))),
                "converted chart bytes use the shared v2 encoder");
            Check(V2Commands.Validate(first, V2Format.FormatVersion) == 0, "converted fixture passes shared v2 validation");
            Check(V2Commands.Digest(first, "hard") == 0, "shared Gameplay Digest computes");

            var chart = File.ReadAllText(Path.Combine(first, "chart_hard.json"));
            Check(chart.Contains("\"center\": 2.5", StringComparison.Ordinal),
                "central Mixer center is retained");
            Check(chart.Contains("\"center\": 5.25", StringComparison.Ordinal),
                "overscan center is retained without clamp");
            Check(!chart.Contains("Baked_", StringComparison.Ordinal) &&
                  !chart.Contains("SubNoteId", StringComparison.Ordinal) &&
                  !chart.Contains("TimeEnd", StringComparison.Ordinal) &&
                  !chart.Contains("get_type", StringComparison.Ordinal),
                "legacy and baked fields are omitted");

            var duplicatePack = Path.Combine(temp, "duplicate");
            CopyDirectory(fixture, duplicatePack);
            File.WriteAllText(Path.Combine(duplicatePack, "meta.json"),
                "{\"id\":\"a\",\"id\":\"b\"}");
            var duplicateDiagnostics = new DiagnosticBag();
            _ = LegacyParser.ParsePack(duplicatePack, duplicateDiagnostics);
            Check(duplicateDiagnostics.Items.Any(item =>
                    item.Pointer == "/id" && item.Reason.Contains("duplicate", StringComparison.Ordinal)),
                "duplicate-key diagnostic includes JSON Pointer");

            CheckBlockedLegacyCommands(fixture, temp);
            CheckValidateV2Audio(first, Path.Combine(temp, "audio-probe"));

            Console.WriteLine("SELF-TEST PASS");
            return 0;
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }

    private static void CheckBlockedLegacyCommands(string fixture, string temp)
    {
        var source = Path.Combine(temp, "mixed");
        var output = Path.Combine(temp, "blocked-output");
        CopyDirectory(fixture, source);
        var metaPath = Path.Combine(source, "meta.json");
        var meta = JsonNode.Parse(File.ReadAllText(metaPath))!;
        var charts = meta["charts"]!.AsArray();
        var validChartPath = Path.Combine(source, "chart_hard.json");
        var invalidChartPath = Path.Combine(source, "chart_mega.json");
        charts.Insert(0, new JsonObject { ["diff"] = "mega", ["level"] = 9, ["file"] = "chart_mega.json" });
        File.WriteAllText(metaPath, meta.ToJsonString());

        var invalidChart = JsonNode.Parse(File.ReadAllText(validChartPath))!;
        invalidChart["TimeLine"]!["BakedBarSections"]![1]!["Seconds"] = 5;
        File.WriteAllText(invalidChartPath, invalidChart.ToJsonString());
        CheckBlockedPack(source, output, "mixed valid/invalid charts",
            "CHART mega: blocked", "BPM continuity errors: 1",
            "error: chart_mega.json /TimeLine/BakedBarSections/1/Seconds:",
            "CHART hard: converted", "main judgements: baked=");

        File.WriteAllText(invalidChartPath, "{");
        CheckBlockedPack(source, output, "chart rejected during parsing",
            "CHART mega: blocked", "CHART hard: converted", "error: chart_mega.json /: invalid JSON:");

        File.WriteAllText(invalidChartPath, """
            {"name":"Synthetic no-judgement chart",
             "TimeLine":{"BakedBarSections":[{"BPM":120,"BarTime":0,"Seconds":0}]},
             "NotesLeft":[],"NotesCenter":[],"NotesRight":[]}
            """);
        CheckBlockedPack(source, output, "chart rejected by encoder semantics",
            "CHART mega: blocked", "CHART hard: converted",
            "error: chart_mega.json /: chart must contain at least one main judgement unit");

        File.Copy(validChartPath, invalidChartPath, overwrite: true);
        charts[0]!["diff"] = "Challenge";
        charts[1]!["diff"] = "challenge";
        File.WriteAllText(metaPath, meta.ToJsonString());
        CheckBlockedPack(source, output, "duplicate custom difficulty keys",
            "CHART Challenge: converted", "CHART challenge: converted",
            "error: meta.json /charts/1/difficultyKey:");

        charts[0]!["diff"] = "mega";
        charts[1]!["diff"] = "hard";
        meta["cover"] = "audio.wav";
        File.WriteAllText(metaPath, meta.ToJsonString());
        CheckBlockedPack(source, output, "package output path collision",
            "CHART mega: converted", "CHART hard: converted",
            "error: meta.json /cover: output package path collision: audio.wav");
    }

    private static void CheckBlockedPack(string source, string output, string description,
        params string[] expectedReport)
    {
        var audit = InvokeCommand("audit-legacy", source);
        var convert = InvokeCommand("convert-legacy", source, "--out", output);
        Check(audit.Status == 1 && convert.Status == 1, $"{description}: audit and convert exit 1");
        Check(audit.Report == convert.Report &&
              audit.Report.Contains("(blocked)", StringComparison.Ordinal) &&
              expectedReport.All(line => audit.Report.Contains(line, StringComparison.Ordinal)),
            $"{description}: audit and convert retain the expected diagnostics and chart statuses");
        Check(!Path.Exists(output) && !convert.Report.Contains("WROTE:", StringComparison.Ordinal) &&
              convert.Error.Contains("no output was written", StringComparison.Ordinal),
            $"{description}: convert leaves the destination absent");
    }

    private static void CheckValidateV2Audio(string converted, string package)
    {
        CopyDirectory(converted, package);
        const string audio = "audio.wav";
        var wavePath = Path.Combine(package, audio);
        var validWave = SilentWave(8);
        File.WriteAllBytes(wavePath, validWave);
        var accepted = InvokeCommand("validate-v2", package);
        Check(V2BuiltInAudioProbe.ProbeFile(wavePath, audio).DurationSeconds == 8 &&
              accepted.Status == 0 && accepted.Error.Length == 0 &&
              accepted.Report.StartsWith("VALID:", StringComparison.Ordinal),
            "validate-v2 and the shared probe accept an 8s PCM WAV");

        // The chunk physically fits the file, but not the RIFF container it belongs to.
        BinaryPrimitives.WriteInt32LittleEndian(validWave.AsSpan(4), validWave.Length - 9);
        File.WriteAllBytes(wavePath, validWave);
        var sharedError = "";
        try
        {
            V2BuiltInAudioProbe.ProbeFile(wavePath, audio);
        }
        catch (V2DiagnosticException ex)
        {
            sharedError = $"error: {ex.SourceName} {ex.JsonPointer}: {ex.Reason}{Environment.NewLine}";
        }
        var rejected = InvokeCommand("validate-v2", package);
        Check(sharedError.Contains("truncated RIFF/WAVE chunk", StringComparison.Ordinal) &&
              rejected.Status == 1 && rejected.Report.Length == 0 && rejected.Error == sharedError,
            "validate-v2 preserves the shared diagnostic for a chunk crossing the RIFF boundary");

        // A whole extra data chunk after RIFF does not extend the usable audio for late notes.
        File.WriteAllBytes(wavePath, [.. SilentWave(1), .. SilentWave(7).AsSpan(36)]);
        var tooShort = InvokeCommand("validate-v2", package);
        Check(V2BuiltInAudioProbe.ProbeFile(wavePath, audio).DurationSeconds == 1 &&
              tooShort.Status == 1 && tooShort.Error.Contains(
                  "exceeds audio duration 1s plus 0.050s tolerance", StringComparison.Ordinal),
            "validate-v2 uses the shared duration for note bounds, ignoring data outside RIFF");

        var metaPath = Path.Combine(package, "meta.json");
        var meta = JsonNode.Parse(File.ReadAllText(metaPath))!;
        foreach (var otherAudio in new[] { "audio.mp3", "audio.ogg", "audio.flac" })
        {
            meta["audio"] = otherAudio;
            File.WriteAllText(metaPath, meta.ToJsonString());
            File.WriteAllBytes(Path.Combine(package, otherAudio), [0]); // duration is intentionally unprobed
            var unprobed = InvokeCommand("validate-v2", package);
            Check(unprobed.Status == 0 && unprobed.Error.Length == 0 && unprobed.Report.Contains(
                    $"warning: {otherAudio}: audio duration was not probed (only RIFF/WAVE probing is built in)",
                    StringComparison.Ordinal),
                $"validate-v2 preserves warning-only duration handling for {otherAudio}");
        }
    }

    private static byte[] SilentWave(int seconds)
    {
        const int sampleRate = 8_000;
        const int byteRate = sampleRate * 2;
        var dataBytes = seconds * byteRate;
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16); // fmt payload length
        writer.Write((ushort)1); // PCM
        writer.Write((ushort)1); // mono
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write((ushort)2); // block alignment
        writer.Write((ushort)16); // bits/sample
        writer.Write("data"u8);
        writer.Write(dataBytes);
        writer.Write(new byte[dataBytes]);
        return memory.ToArray();
    }

    private static (int Status, string Report, string Error) InvokeCommand(params string[] args)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var report = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        try
        {
            Console.SetOut(report);
            Console.SetError(error);
            return (Program.Main(args), report.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    private static ConvertedPack ReadConvertedPack(string fixture)
    {
        var diagnostics = new DiagnosticBag();
        var pack = LegacyParser.ParsePack(fixture, diagnostics);
        if (pack is null)
            throw new InvalidOperationException("SELF-TEST FAIL: fixture pack parsing failed.");
        var converted = LegacyConverter.ConvertPack(pack, 7, diagnostics, out var chartAudits);
        if (converted is not null)
            return converted;

        diagnostics.Print(Console.Error);
        foreach (var item in chartAudits)
            item.Diagnostics.Print(Console.Error);
        throw new InvalidOperationException("SELF-TEST FAIL: fixture conversion failed.");
    }

    private static bool Convert(string fixture, string output)
    {
        var command = InvokeCommand("convert-legacy", fixture, "--out", output, "--revision", "7");
        if (command.Status == 0)
            return true;
        Console.Error.Write(command.Report);
        Console.Error.Write(command.Error);
        return false;
    }

    private static IEnumerable<string> HashTree(string root)
    {
        foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            var hash = System.Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
            yield return relative + ":" + hash;
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(directory.Replace(source, destination, StringComparison.Ordinal));
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(file, file.Replace(source, destination, StringComparison.Ordinal));
    }

    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException("SELF-TEST FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }
}
