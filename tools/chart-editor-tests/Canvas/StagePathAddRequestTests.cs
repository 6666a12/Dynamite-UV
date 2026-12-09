using System.Text.Json;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;
using static EditorTestSupport;

internal static class StagePathAddRequestTests
{
    internal static void Run()
    {
        var free = EditorStagePlacement.ResolveTarget(1.375, 4, snap: false);
        var snapped = EditorStagePlacement.ResolveTarget(1.375, 4, snap: true);
        var triplet = EditorStagePlacement.ResolveTarget(4d / 3, 3, snap: true);
        Check(free == ExactBarTime.FromFraction(11, 8) && snapped == ExactBarTime.FromFraction(3, 2) &&
            triplet == ExactBarTime.FromFraction(4, 3), "stage resolves free and grid insertion times once");
        foreach (var time in new[] { free, snapped, triplet, ExactBarTime.FromFraction(42_000_001, 23_000_003) })
        {
            var request = new StagePathAddRequest("path-head", time);
            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                request.WriteFields(writer);
                writer.WriteEndObject();
            }
            using var json = JsonDocument.Parse(buffer.ToArray());
            Check(StagePathAddRequest.Read(json.RootElement) == request && !json.RootElement.TryGetProperty("bar", out _),
                $"PATH wire transports exact {time}, with no scalar-bar fallback");
        }
    }
}
