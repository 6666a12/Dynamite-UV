using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
namespace DynamiteUniverse.Ui;

// Visible row metadata is advisory only. Never reuse it for score identity or launching a chart.
// Queue at most one small chart read, then re-evaluate visibility to avoid chasing a scroll.
internal sealed class TempoList(Action<Task> watch) : IDisposable
{
    private readonly Dictionary<ChartDiff, string> _known = new();
    private readonly SongDetailRequest<string> _request = new();
    private ChartDiff? _reading;
    internal bool Busy => _reading != null;
    internal string For(ChartDiff d) => _known.GetValueOrDefault(d, "");
    internal bool Queue(ChartPack pack, ChartDiff diff)
    {
        if (Busy || _known.ContainsKey(diff)) return false;
        _reading = diff;
        watch(_request.Start(new(_request.Begin(), pack.LibraryId, diff.ChartId), () => Read(pack, diff)));
        return true;
    }
    internal void Poll()
    {
        if (_reading == null || !_request.TryTakeCompleted(out var result)) return;
        _known[_reading] = result.Value ?? "";
        _reading = null;
    }
    private static string Read(ChartPack pack, ChartDiff diff)
    {
        if (pack.IsV3) pack.RequireV3LocalApproval();
        var path = pack.ChartPathFor(diff);
        string source;
        if (path.StartsWith("res://", StringComparison.Ordinal))
        {
            if (pack.IsV3 && !ChartPack.IsUnlinkedV3Resource(path)) return "";
            source = Res.WithVirtualFileAccess(() => Godot.FileAccess.GetFileAsString(path));
        }
        else
        {
            var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ProjectSettings.GlobalizePath(pack.DirPath)));
            var file = new FileInfo(ProjectSettings.GlobalizePath(path));
            if (!file.FullName.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
               !file.Exists || file.Length > 16 * 1024 * 1024 || (file.Attributes & FileAttributes.ReparsePoint) != 0) return "";
            DirectoryInfo? node = file.Directory;
            while (node != null && (node.Attributes & FileAttributes.ReparsePoint) == 0)
            {
                if (node.FullName == dir) break;
                node = node.Parent;
            }
            if (node?.FullName != dir || (node.Attributes & FileAttributes.ReparsePoint) != 0) return "";
            source = File.ReadAllText(file.FullName);
        }
        if (pack.HasStrictFormat)
        {
            var chart = V2JsonDecoder.DecodeChart(source, path);
            return Format(chart.Bpms.Select(b => b.Bpm));
        }
        return Format(DynamixChartLoader.Load(source).Sections.Select(s => s.Bpm));
    }
    internal static string Format(IEnumerable<double> bpms)
    {
        double min = double.PositiveInfinity, max = 0;
        foreach (double bpm in bpms)
            if (bpm > 0 && double.IsFinite(bpm)) { min = Math.Min(min, bpm); max = Math.Max(max, bpm); }
        return max == 0 ? "" : min == max ? $"{min:0.##}" : $"{min:0.##}–{max:0.##}";
    }
    public void Dispose() => _request.Dispose();
}
