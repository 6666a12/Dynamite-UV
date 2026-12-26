using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace StoryboardIde.Bridge;

// Snapshot only the resolved chart and recording captured at open. The SDK requires a new,
// unbound pack. No reads of live package paths are allowed during generation.
internal sealed class GenerationInput(V2Pack pack, V2ResolvedChart chart, byte[] source, byte[] audio)
{
    public string ChartId => chart.Entry.Id;

    public object StageChart() => new
    {
        pack.Title, chart.Entry.Level, chart.Entry.Id,
        difficulty = chart.Entry.Difficulty.ToString(), chart.Entry.DifficultyKey,
        data = source
    };

    public object Write(string work)
    {
        StoryboardLocalFiles.CheckDirectoryChain(work);
        var dir = Path.Combine(work, "input");
        Directory.CreateDirectory(dir);
        StoryboardLocalFiles.CheckDirectoryChain(dir);
        var recording = "track" + Path.GetExtension(chart.ResolvedAudio);
        var entry = chart.Entry with { File = "chart.json", Audio = null };
        var isolated = pack with { Charts = [entry], Audio = recording, Cover = null };
        Save("meta.json", V2JsonEncoder.EncodePack(isolated));
        Save("chart.json", source);
        Save(recording, audio);
        return new { chart = ChartId, pack = pack.Id };

        void Save(string name, byte[] bytes)
        {
            using var stream = new FileStream(Path.Combine(dir, name), FileMode.CreateNew, FileAccess.Write);
            stream.Write(bytes);
        }
    }
}
