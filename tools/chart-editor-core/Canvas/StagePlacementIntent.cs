using System.Text.Json;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Resolved stage placement, not a request to snap again using the Shell's current grid.
/// RequestId matches a receipt within the current stage load; it is never written to a chart.</summary>
public sealed record StagePlacementIntent(long RequestId, int Type, int Track, ExactBarTime Time,
    double Center, double Width, ExactBarTime TailTime)
{
    public void WriteFields(Utf8JsonWriter writer)
    {
        writer.WriteNumber("requestId", RequestId);
        writer.WriteNumber("type", Type);
        writer.WriteNumber("track", Track);
        writer.WritePropertyName("time");
        JsonSerializer.Serialize(writer, Time);
        writer.WriteNumber("center", Center);
        writer.WriteNumber("width", Width);
        writer.WritePropertyName("tailTime");
        JsonSerializer.Serialize(writer, TailTime);
    }

    public static StagePlacementIntent Read(JsonElement data) => new(
        data.GetProperty("requestId").GetInt64(), data.GetProperty("type").GetInt32(),
        data.GetProperty("track").GetInt32(), data.GetProperty("time").Deserialize<ExactBarTime>(),
        data.GetProperty("center").GetDouble(), data.GetProperty("width").GetDouble(),
        data.GetProperty("tailTime").Deserialize<ExactBarTime>());
}
