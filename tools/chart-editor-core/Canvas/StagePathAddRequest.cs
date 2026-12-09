using System.Text.Json;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>A visible path's ID and its resolved insertion time. The receiver must not snap it again.</summary>
public sealed record StagePathAddRequest(string NoteId, ExactBarTime Time)
{
    public void WriteFields(Utf8JsonWriter writer)
    {
        writer.WriteString("noteId", NoteId);
        writer.WritePropertyName("time");
        JsonSerializer.Serialize(writer, Time);
    }

    public static StagePathAddRequest Read(JsonElement data) => new(
        data.GetProperty("noteId").GetString() ?? throw new JsonException("Missing path note ID."),
        data.GetProperty("time").Deserialize<ExactBarTime>());
}
