using System.Text;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

/// <summary>
/// Converts clipboard HTML to Markdown in one pass over the tags. Text is escaped, so whatever a page shows
/// literally, escaped markup included, stays text in the note.
/// </summary>
public static partial class HtmlToMarkdown
{
    public static bool LooksLikeMarkdown(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.Contains("**", StringComparison.Ordinal) ||
               text.Contains("](", StringComparison.Ordinal) ||
               text.Contains("```", StringComparison.Ordinal) ||
               text.Contains("[[", StringComparison.Ordinal) ||
               text.Contains("![", StringComparison.Ordinal) ||
               Regex.IsMatch(text, @"(?m)^#{1,6} ", RegexOptions.CultureInvariant);
    }

    public static string Convert(string html)
    {
        html ??= string.Empty;
        // Table cells arrive as bare fragments, whose leading text ExtractFragment would drop.
        if (html.StartsWith("Version:", StringComparison.OrdinalIgnoreCase) ||
            html.Contains("<!--StartFragment", StringComparison.OrdinalIgnoreCase))
        {
            html = ExtractFragment(html);
        }

        return string.IsNullOrWhiteSpace(html) ? string.Empty : new Converter(html).Run();
    }

    public static string ExtractFragment(string html)
    {
        html ??= string.Empty;
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";
        var markerStart = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        var markerEnd = html.IndexOf(endMarker, StringComparison.OrdinalIgnoreCase);
        if (markerStart >= 0 && markerEnd >= markerStart + startMarker.Length)
        {
            return html[(markerStart + startMarker.Length)..markerEnd];
        }

        // CF_HTML offsets count UTF-8 bytes, not UTF-16 string positions.
        var bytes = Encoding.UTF8.GetBytes(html);
        var start = ReadOffset(html, "StartFragment:");
        var end = ReadOffset(html, "EndFragment:");
        if (start >= 0 && end > start && end <= bytes.Length)
        {
            return Encoding.UTF8.GetString(bytes, start, end - start);
        }

        var htmlStart = ReadOffset(html, "StartHTML:");
        var htmlEnd = ReadOffset(html, "EndHTML:");
        if (htmlStart >= 0 && htmlEnd > htmlStart && htmlEnd <= bytes.Length)
        {
            return Encoding.UTF8.GetString(bytes, htmlStart, htmlEnd - htmlStart);
        }

        var firstTag = html.IndexOf('<');
        return firstTag >= 0 ? html[firstTag..] : html;
    }

    private static int ReadOffset(string html, string marker)
    {
        var index = html.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return -1;
        }

        index += marker.Length;
        var end = index;
        while (end < html.Length && char.IsDigit(html[end]))
        {
            end++;
        }

        return end > index && int.TryParse(html.AsSpan(index, end - index), out var offset) ? offset : -1;
    }
}
