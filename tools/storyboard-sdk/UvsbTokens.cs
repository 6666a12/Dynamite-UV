using System.Globalization;
using System.Text;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

internal static class UvsbTokens
{
    internal static bool FitsQuotedToken(string value, int rawPrefixLength) => QuotedLength(value, rawPrefixLength) >= 0;

    private static int QuotedLength(string value, int rawPrefixLength)
    {
        var length = 2 + rawPrefixLength; // Include both quotes; KDL counts UTF-16 code units, not UTF-8 bytes.
        if (value.Length > StoryboardLimits.MaxTokenLength - length) return -1;
        foreach (var c in value)
        {
            var escape = Escape(c);
            length += escape == '\0' ? 1 : escape == 'u' ? 4 + (c < 0x10 ? 1 : c < 0x100 ? 2 : c < 0x1000 ? 3 : 4) : 2;
            if (length > StoryboardLimits.MaxTokenLength) return -1;
        }
        return length;
    }

    internal static string Quote(string value, SourceCall? call = null, string? id = null)
    {
        var length = QuotedLength(value, 0);
        if (length < 0)
            throw AuthorErrors.Create(BuildPhase.Serialize,
                $"KDL token length exceeds {StoryboardLimits.MaxTokenLength} including quotes and escapes.", call, objectId: id);
        var text = new StringBuilder(length).Append('"');
        foreach (var c in value)
        {
            var escape = Escape(c);
            if (escape == '\0') text.Append(c);
            else if (escape == 'u') text.Append("\\u{").Append(((int)c).ToString("X", CultureInfo.InvariantCulture)).Append('}');
            else text.Append('\\').Append(escape);
        }
        return text.Append('"').ToString();
    }

    private static char Escape(char c) => c switch
    {
        '"' or '\\' => c,
        '\b' => 'b', '\f' => 'f', '\n' => 'n', '\r' => 'r', '\t' => 't',
        _ when char.IsControl(c) || c is '\u2028' or '\u2029' or '\u200E' or '\u200F' or >= '\u202A' and <= '\u202E'
            or >= '\u2066' and <= '\u2069' or '\uFEFF' => 'u',
        _ => '\0',
    };
}
