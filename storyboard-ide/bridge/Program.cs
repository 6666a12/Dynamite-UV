using System.Text;
using System.Text.Json;
using StoryboardIde.Bridge;

Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
Session? current = null;
// One bridge per open operation. Sampling and draft compilation are serialized.
while (Console.ReadLine() is { } message)
{
    try
    {
        var request = JsonSerializer.Deserialize<Request>(message, json)!;
        Messages.Select(request.Locale);
        object result = request.Method switch
        {
            "list" => Session.List(args[0]),
            "open" => (current = new Session(args[0], request.Id!, args.ElementAtOrDefault(1))).Info,
            "native" when current != null => current.Native(request.SceneId),
            "frame" when current != null => current.Frame(request.Time, request.Compare),
            "pin" when current != null => current.Pin(request.Compare),
            "uvsb" when current != null => current.CheckDraft(request.Source!),
            "compile" when current != null => current.Compile(request.Source),
            "snapshot" when current != null => current.Snapshot(request.Work!),
            "prepareGenerated" when current != null => current.PrepareGenerated(request.Work!),
            "publishGenerated" when current != null => current.PublishGenerated(),
            _ => throw new InvalidOperationException("Invalid preview request.")
        };
        Console.WriteLine(JsonSerializer.Serialize(new { result }, json));
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { error = error.Message }, json));
    }
}
record Request(string Method, string? Id, double Time, string? Source, bool Compare, string? Work, int SceneId, string Locale = "zh-CN");
