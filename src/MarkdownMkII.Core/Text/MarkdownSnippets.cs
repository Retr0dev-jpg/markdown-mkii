using System.Globalization;

namespace MarkdownMkII.Core.Text;

public static class MarkdownSnippets
{
    public static EditResult? TryExpand(string text, int caret, DateTimeOffset? now = null, string? fileName = null)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        var start = caret;
        while (start > 0 && IsTokenChar(text[start - 1]))
        {
            start--;
        }

        if (start >= caret || text[start] != ':')
        {
            return null;
        }

        var token = text[start..caret];
        var stamp = now ?? DateTimeOffset.Now;
        var replacement = token.ToLowerInvariant() switch
        {
            ":date" => stamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ":time" => stamp.ToString("HH:mm", CultureInfo.InvariantCulture),
            ":now" => stamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            ":uuid" => Guid.NewGuid().ToString("N")[..8],
            ":year" => stamp.Year.ToString(CultureInfo.InvariantCulture),
            ":week" => MarkdownTemplates.WeeklyStem(stamp.DateTime),
            // Only the extension goes: a note's name is its title, which may contain '/' or '\'.
            ":filename" => string.IsNullOrWhiteSpace(fileName)
                ? null
                : fileName[..^Path.GetExtension(fileName).Length],
            _ => null
        };
        if (replacement is null)
        {
            return null;
        }

        var next = text[..start] + replacement + text[caret..];
        return new EditResult(next, start, replacement.Length);
    }

    private static bool IsTokenChar(char ch) => char.IsLetterOrDigit(ch) || ch is ':' or '_' or '-';
}
