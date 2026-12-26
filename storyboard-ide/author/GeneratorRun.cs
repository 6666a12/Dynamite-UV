using System.Reflection;
using System.Runtime.Loader;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Sdk;
using Microsoft.CodeAnalysis.Emit;

namespace StoryboardIde.Author;

internal static class GeneratorRun
{
    internal static object Build(string root, Request request)
    {
        var project = Path.Combine(root, "author");
        var path = Path.Combine(project, "src", "Generator.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, request.Source);
        var compilation = LanguageService.Compile(request.Source, path);
        using var dll = new MemoryStream();
        using var symbols = new MemoryStream();
        var emitted = compilation.Emit(dll, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        var problems = LanguageService.Problems(emitted.Diagnostics).ToList();
        if (!emitted.Success) return new { ok = false, problems };
        dll.Position = symbols.Position = 0;
        var assembly = AssemblyLoadContext.Default.LoadFromStream(dll, symbols);
        var entry = assembly.GetType("__StoryboardEntry", true)!.GetMethod("Create")!
            .CreateDelegate<Func<StoryboardGenerator>>()();
        Dictionary<int, int>? lines = null;
        var result = StoryboardBuild.RunWithSources(new BuildRequest(project, Path.Combine(root, "output"), request.Seed,
            new ChartBinding(Path.Combine(root, "input"), request.Chart!)), entry,
            calls => lines = calls.Where(p => p.Value.File == "src/Generator.cs")
                .ToDictionary(p => p.Key, p => p.Value.Line));
        foreach (var diagnostic in result.Diagnostics)
        {
            var d = diagnostic.Detail;
            var call = diagnostic.AuthorCall;
            problems.Add(new(d.Severity == StoryboardDiagnosticSeverity.Warning ? "warning" : "error",
                d.Code, $"{diagnostic.Phase} · {d.Message}", call?.Line ?? d.Line, call == null ? d.Column : 1,
                1, call == null ? d.SourceName : "Generator.cs"));
        }
        return new { ok = result.Status == BuildStatus.Succeeded, problems, assets = result.Output?.Assets.Count, lines };
    }
}
