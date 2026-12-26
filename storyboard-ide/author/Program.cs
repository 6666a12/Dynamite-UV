using System.Text;
using System.Text.Json;
using StoryboardIde.Author;

Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
// A long-lived language service never loads an author's assembly. A build has its own process.
if (args is ["--build", var work])
{
    var input = JsonSerializer.Deserialize<Request>(Console.ReadLine()!, json)!;
    Messages.Select(input.Locale);
    var result = GeneratorRun.Build(work, input);
    File.WriteAllText(Path.Combine(work, "report.json"), JsonSerializer.Serialize(result, json));
    return;
}
while (Console.ReadLine() is { } line)
{
    try
    {
        var request = JsonSerializer.Deserialize<Request>(line, json)!;
        Messages.Select(request.Locale);
        var result = LanguageService.Query(request);
        Console.WriteLine(JsonSerializer.Serialize(new { result }, json));
    }
    catch (Exception e)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { error = e.Message }, json));
    }
}

internal record Request(string Method, string Source, int Position = 0, string? Chart = null, ulong Seed = 0, string Locale = "zh-CN");
