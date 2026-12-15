using System.Text.Json;
using System.Text.Json.Serialization;
using DynamiteUniverse.Shared.Storyboard;

namespace StoryboardTool;

internal static class Program
{
    private const string Usage = """
        Usage:
          storyboard-tool check <file.uvsb> [--json]
          storyboard-tool check-pack <pack-dir> [--chart <id>] [--json]
          storyboard-tool validate-render <pack-dir> [--chart <id>] [--json]
          storyboard-tool --help

        check       Check UVSB source only, without a pack or chart context.
        check-pack  Preflight Storyboard bindings in a local v2 pack directory.
        validate-render  Preflight and draw bound charts in Godot .NET (GODOT_BIN overrides the executable).
        --chart     Select an exact, case-sensitive chart ID (default: all charts).
        --json      Write the check result as one JSON object.

        Exit codes: 0 passed (warnings allowed), 1 invalid, 2 bad invocation.
        """;

    private const string SourceScope =
        "Source only: pack bindings, PNG files and dimensions, chart timing, and audio were not checked. Declared MP4s get container checks only.";

    private const string PackScope =
        "Pack preflight only: no full PNG or video decode, Windows decoder availability, rendering or device performance check. Working-set estimates include still images and gradients only.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters =
        {
            new JsonStringEnumConverter<StoryboardDiagnosticSeverity>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<StoryboardChartCheckStatus>(JsonNamingPolicy.CamelCase)
        }
    };

    public static int Main(string[] args)
    {
        if (args is ["--help" or "-h" or "help"] or ["check" or "check-pack" or "validate-render", "--help" or "-h"])
        {
            Console.Out.WriteLine(Usage);
            return 0;
        }
        if (args.Length == 0)
            return ArgumentError("a command is required");

        var command = args[0];
        if (command is not ("check" or "check-pack" or "validate-render"))
            return ArgumentError($"unknown command '{command}'");

        string? input = null;
        string? chartId = null;
        var json = false;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    if (json)
                        return ArgumentError("--json may be given only once");
                    json = true;
                    break;
                case "--chart":
                    if (command == "check")
                        return ArgumentError("--chart is only supported by check-pack and validate-render");
                    if (chartId is not null)
                        return ArgumentError("--chart may be given only once");
                    if (i + 1 == args.Length || !IsOperand(args[i + 1]))
                        return ArgumentError("--chart requires a chart ID");
                    chartId = args[++i];
                    break;
                default:
                    if (input is not null || !IsOperand(args[i]))
                        return ArgumentError($"unexpected argument '{args[i]}'");
                    input = args[i];
                    break;
            }
        }
        if (input is null)
            return ArgumentError(command == "check" ? "a source path is required" : "a pack directory is required");

        var report = command == "check" ? CheckSource(input) : CheckPack(input, chartId);
        if (command == "validate-render")
        {
            var result = RenderValidator.Validate(input, report.Charts, report.Diagnostics);
            report = report with { Command = command, Scope = RenderValidator.Scope, Charts = result.Charts,
                Diagnostics = result.Diagnostics, IsValid = result.Diagnostics.All(d => d.Severity != StoryboardDiagnosticSeverity.Error) };
        }
        if (json)
            Console.Out.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
        else
            WriteText(report, Console.Out);
        return report.IsValid ? 0 : 1;
    }

    private static bool IsOperand(string value) =>
        !string.IsNullOrWhiteSpace(value) && !value.StartsWith('-');

    private static int ArgumentError(string message)
    {
        Console.Error.WriteLine($"argument error: {message}");
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static CheckReport CheckSource(string input)
    {
        var result = StoryboardValidation.CheckSource(input);
        return new("check", input, null, result.Value is not null, SourceScope, [],
            result.Diagnostic is { } diagnostic ? [diagnostic] : []);
    }

    private static CheckReport CheckPack(string input, string? chartId)
    {
        var result = StoryboardValidation.CheckPack(input, chartId);
        return new("check-pack", input, chartId, result.IsValid, PackScope, result.Charts, result.Diagnostics);
    }

    private static void WriteText(CheckReport report, TextWriter output)
    {
        var label = report.Command switch
        {
            "check" => "Source check", "validate-render" => "Godot render validation", _ => "Pack preflight"
        };
        output.WriteLine($"{label} {(report.IsValid ? "passed" : "failed")}: {report.Input}");
        foreach (var chart in report.Charts)
        {
            if (chart.Status == StoryboardChartCheckStatus.NotBound)
            {
                output.WriteLine($"  Chart '{chart.ChartId}': not bound (no Storyboard attachment checked)");
                continue;
            }
            var script = chart.ScriptPath is { } path ? $" ({path})" : "";
            output.WriteLine($"  Chart '{chart.ChartId}': {chart.Status}{script}");
            if (chart.RecordingDurationSeconds is { } recording && chart.PlaybackEndSeconds is { } end)
                output.WriteLine(FormattableString.Invariant($"    Recording: {recording:G} s; authored Storyboard end: {end:G} s."));
            if (chart.WorkingSet is { } workingSet)
            {
                output.WriteLine(FormattableString.Invariant(
                    $"    Estimated active texture working set: peak {workingSet.PeakSlots} slots at {workingSet.PeakSlotsAtSeconds:G} s; peak {workingSet.PeakBytes} bytes at {workingSet.PeakBytesAtSeconds:G} s."));
            }
        }
        if (report.Command == "check-pack" && report.IsValid && report.Charts.Count == 0)
            output.WriteLine("No Storyboard attachment was checked.");

        foreach (var diagnostic in report.Diagnostics)
        {
            var chart = diagnostic.ChartId is { } id ? $" [chart '{id}']" : "";
            var pointer = diagnostic.JsonPointer is { } location ? $" [JSON pointer '{location}']" : "";
            output.WriteLine($"  {diagnostic.Severity}{chart}{pointer}: {diagnostic}");
        }
        output.WriteLine(report.Scope);
    }

    private sealed record CheckReport(
        string Command,
        string Input,
        string? ChartId,
        bool IsValid,
        string Scope,
        IReadOnlyList<StoryboardChartCheck> Charts,
        IReadOnlyList<StoryboardDiagnostic> Diagnostics);
}
