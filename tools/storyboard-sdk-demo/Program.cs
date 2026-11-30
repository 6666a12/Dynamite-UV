using DynamiteUniverse.Storyboard.Sdk;
using StoryboardSdkDemo;

var help = args is ["--help" or "-h"];
if (help || args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--hud")
{
    Console.WriteLine("Usage: StoryboardSdkDemo <new-output-directory> [--hud]");
    Console.WriteLine("The destination's parent must exist. The demo creates its own chart, PCM audio and artwork.");
    Console.WriteLine("Use --hud to add opacity and tint cues for the six stock gameplay targets.");
    return help ? 0 : 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += OnCancel;
string? scratch = null;
try
{
    scratch = Directory.CreateTempSubdirectory("du-storyboard-sdk-demo-").FullName;
    scratch = BuildDirectories.PhysicalPath(scratch);
    var project = Directory.CreateDirectory(Path.Combine(scratch, "project")).FullName;
    var pack = Directory.CreateDirectory(Path.Combine(scratch, "pack")).FullName;
    DemoInput.Write(project, pack);
    var request = new BuildRequest(project, Path.GetFullPath(args[0]), Seed: 2026,
        Binding: new ChartBinding(pack, DemoInput.ChartId));
    var result = StoryboardBuild.Run(request, (context, scene) =>
    {
        Switchyard.Build(context, scene);
        if (args.Length == 2) SwitchyardHud.Add(scene);
    }, cancellation.Token);
    foreach (var diagnostic in result.Diagnostics)
        Console.Error.WriteLine($"{diagnostic.Phase}: {diagnostic.Detail}");
    if (result.Output is { } output)
    {
        Console.WriteLine($"{output.Scope} ({output.ChartId}): {Path.Combine(output.RootDirectory, output.ScriptRelativePath)}");
        return 0;
    }
    Console.Error.WriteLine(result.Status);
    return result.Status == BuildStatus.Cancelled ? 130 : 1;
}
catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
finally
{
    Console.CancelKeyPress -= OnCancel;
    if (scratch is not null)
    {
        try { BuildDirectories.Cleanup(scratch); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Console.Error.WriteLine($"Cannot remove demo scratch directory '{scratch}': {error.Message}"); }
    }
}

void OnCancel(object? sender, ConsoleCancelEventArgs e)
{
    e.Cancel = true;
    cancellation.Cancel();
}
