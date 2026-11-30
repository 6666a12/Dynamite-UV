using System.Globalization;
using DynamiteUniverse.Storyboard.Sdk;
using DynamiteUniverse.Storyboard.Sdk.CppHost;

const string Usage = "Usage: StoryboardCppHost <worker-executable> <project-directory> <new-output-directory> [--pack <directory> --chart <exact-id>] [--seed <uint64>] [--timeout-ms <1..300000>]";
if (args is ["--help" or "-h"]) { Console.WriteLine(Usage); return 0; }
if (args.Length < 3) { Console.Error.WriteLine(Usage); return 2; }
string? pack = null, chart = null;
ulong seed = 0;
int timeout = 30_000;
var seen = new HashSet<string>(StringComparer.Ordinal);
for (var i = 3; i < args.Length; i += 2)
{
    if (i + 1 >= args.Length || !seen.Add(args[i])) return Invalid(args[i]);
    var value = args[i + 1];
    switch (args[i])
    {
        case "--pack" when !string.IsNullOrWhiteSpace(value): pack = value; break;
        case "--chart" when !string.IsNullOrWhiteSpace(value): chart = value; break;
        case "--seed" when ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out seed): break;
        case "--timeout-ms" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out timeout)
            && timeout is > 0 and <= 300_000: break;
        default: return Invalid(args[i]);
    }
}
if ((pack is null) != (chart is null)) return Invalid("--pack and --chart must be supplied together");
string exe;
BuildRequest request;
try
{
    exe = Path.GetFullPath(args[0]);
    if (!File.Exists(exe)) return Invalid("worker must be an existing explicitly selected executable");
    request = new(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), seed,
        pack is null ? null : new ChartBinding(Path.GetFullPath(pack), chart!));
}
catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
{
    return Invalid(error.Message);
}

using var cancelled = new CancellationTokenSource();
Console.CancelKeyPress += Cancel;
try
{
    var result = StoryboardBuild.RunSource(request, context =>
        CppWorker.Run(exe, request.ProjectDirectory, seed, timeout, context, cancelled.Token), cancelled.Token);
    foreach (var entry in result.Diagnostics)
    {
        var author = entry.AuthorCall is { } call ? $" ({call.File}:{call.Line})" : "";
        Console.Error.WriteLine($"{entry.Phase}: {entry.Detail}{author}");
    }
    if (result.Output is { } output)
    {
        Console.WriteLine($"{output.Scope}: {Path.Combine(output.RootDirectory, output.ScriptRelativePath)}");
        return 0;
    }
    return result.Status == BuildStatus.Cancelled ? 130 : 1;
}
finally { Console.CancelKeyPress -= Cancel; }

void Cancel(object? _, ConsoleCancelEventArgs e) { e.Cancel = true; cancelled.Cancel(); }
static int Invalid(string why) { Console.Error.WriteLine($"Invalid C++ host arguments: {why}"); return 2; }
