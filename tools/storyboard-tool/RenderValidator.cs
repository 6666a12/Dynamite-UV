using System.Diagnostics;
using System.Text.Json;
using DynamiteUniverse.Shared.Storyboard;

namespace StoryboardTool;

internal static class RenderValidator
{
    internal const string Scope = "Pack preflight and Godot stage preparation with representative draws. " +
        "Coverage excludes full playback, video decoding and target device performance.";

    internal static (StoryboardChartCheck[] Charts, List<StoryboardDiagnostic> Diagnostics) Validate(string pack,
        IReadOnlyList<StoryboardChartCheck> checks, IReadOnlyList<StoryboardDiagnostic> diagnostics)
    {
        var issues = diagnostics.ToList();
        var charts = checks.ToArray();
        if (charts.All(c => c.Status != StoryboardChartCheckStatus.Valid))
        {
            if (issues.All(d => d.Severity != StoryboardDiagnosticSeverity.Error))
                issues.Add(new("UVSB_RENDER", "storyboard", 1, 1, null, "No bound storyboard to render."));
            return (charts, issues);
        }

        string project, godot;
        try
        {
            project = CaptureProject();
            godot = Environment.GetEnvironmentVariable("GODOT_BIN") ?? DefaultExecutable(project);
            var build = Run("dotnet", "build", project, "--nologo", "-v:q");
            if (build.ExitCode != 0) throw new IOException("Cannot build Godot validation project. " + build.Log);
        }
        catch (Exception error) when (LaunchError(error))
        {
            issues.Add(new("UVSB_RENDER", "storyboard", 1, 1, null, error.Message));
            return (charts, issues);
        }

        for (int i = 0; i < charts.Length; i++)
        {
            var chart = charts[i];
            if (chart.Status != StoryboardChartCheckStatus.Valid) continue;
            StoryboardDiagnostic? issue;
            try { issue = Draw(project, godot, Path.GetFullPath(pack), chart.ChartId); }
            catch (Exception error) when (LaunchError(error))
            {
                issue = new("UVSB_RENDER", chart.ScriptPath!, 1, 1, null, error.Message) { ChartId = chart.ChartId };
            }
            if (issue == null) continue;
            issues.Add(issue);
            charts[i] = chart with
            {
                Status = StoryboardChartCheckStatus.Invalid,
                RecordingDurationSeconds = null,
                PlaybackEndSeconds = null
            };
        }
        return (charts, issues);
    }

    private static bool LaunchError(Exception error) => error is IOException or UnauthorizedAccessException
        or System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or JsonException;

    private static string CaptureProject()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
        {
            var project = Path.Combine(dir.FullName, "tools", "storyboard-demo", "particles", "capture");
            if (File.Exists(Path.Combine(project, "ParticlesCapture.csproj"))) return project;
        }
        throw new IOException("Run validate-render from the source checkout with the capture project.");
    }

    private static string DefaultExecutable(string project)
    {
        const string name = "Godot_v4.7.1-stable_mono_win64";
        var local = Path.GetFullPath(Path.Combine(project, "../../../../../godot", name, name + "_console.exe"));
        return File.Exists(local) ? local : "godot";
    }

    private static StoryboardDiagnostic? Draw(string project, string godot, string pack, string chartId)
    {
        var report = Path.GetTempFileName();
        try
        {
            var run = Run(godot, "--path", project, "--resolution", "640x360", "--quit-after", "240",
                "--", "--validate-render", pack, chartId, report);
            var payload = File.ReadAllText(report);
            if (payload.Length > 0)
            {
                var issue = JsonSerializer.Deserialize<StoryboardDiagnostic>(payload);
                if (issue != null && issue.ChartId == chartId && run.ExitCode == 1) return issue;
                if (issue == null && run.ExitCode == 0) return null;
            }
            throw new IOException($"Godot exited without a matching validation report ({run.ExitCode}). {run.Log}");
        }
        finally { File.Delete(report); }
    }

    private static (int ExitCode, string Log) Run(string executable, params string[] args)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException($"Cannot start {executable}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(entireProcessTree: true);
            throw new IOException($"Timed out waiting for {executable}.");
        }
        var log = stderr.GetAwaiter().GetResult() + stdout.GetAwaiter().GetResult();
        return (process.ExitCode, log[..Math.Min(log.Length, 4096)]);
    }
}
