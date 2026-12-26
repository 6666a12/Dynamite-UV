using System.Globalization;
using System.Text.Json;

internal static class Messages
{
    private static readonly Dictionary<string, Dictionary<string, string>> Catalogs = new();
    private static readonly HashSet<string> Embedded = new(typeof(Messages).Assembly.GetManifestResourceNames());
    private static string? selected;
    private static Dictionary<string, string> current = Read("zh-CN");

    private static Dictionary<string, string> Read(string locale)
    {
        if (Catalogs.TryGetValue(locale, out var found)) return found;
        using var stream = typeof(Messages).Assembly.GetManifestResourceStream(locale + ".json")!;
        return Catalogs[locale] = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    public static void Select(string locale)
    {
        if (selected == locale) return;
        var name = Embedded.Contains(locale + ".json") ? locale : "zh-CN";
        current = Read(name);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
        selected = name;
    }

    public static string Get(string key) => current[key];
}
