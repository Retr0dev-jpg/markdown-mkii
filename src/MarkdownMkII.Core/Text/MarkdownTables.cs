using System.Text;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownTables
{
    public static string FromRows(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (rows is null || rows.Count == 0)
        {
            return string.Empty;
        }

        var width = rows.Max(row => row.Count);
        if (width < 1)
        {
            return string.Empty;
        }

        var padded = rows.Select(row =>
        {
            var cells = row.Select(EscapeCell).ToList();
            while (cells.Count < width)
            {
                cells.Add(string.Empty);
            }

            return cells;
        }).ToList();

        var builder = new StringBuilder();
        AppendRow(builder, padded[0]);
        AppendRow(builder, Enumerable.Repeat("---", width));
        for (var i = 1; i < padded.Count; i++)
        {
            AppendRow(builder, padded[i]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Converts pasted text only when it looks like a spreadsheet copy: tab-separated rows with the same number of cells.
    /// Prose and code often have a comma on every line, so comma CSV needs the explicit Table from CSV command.
    /// </summary>
    public static bool TryFromDelimited(string text, out string markdown)
    {
        markdown = string.Empty;
        // Only line breaks: a leading tab is the empty top-left cell of a cross table.
        text = (text ?? string.Empty).Trim('\r', '\n');
        if (text.Length == 0 || LooksLikeMarkdownTable(text) || DelimitedText.Separator(text) != '\t')
        {
            return false;
        }

        return TryRows(DelimitedText.Parse(text), out markdown);
    }

    public static string FromHtml(string html)
    {
        html ??= string.Empty;
        var rows = new List<IReadOnlyList<string>>();
        foreach (Match row in Regex.Matches(
                     html,
                     @"<tr[\s\S]*?</tr>",
                     RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                     TimeSpan.FromMilliseconds(80)))
        {
            var cells = new List<string>();
            foreach (Match cell in Regex.Matches(
                         row.Value,
                         @"<t[hd][^>]*>([\s\S]*?)</t[hd]>",
                         RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                         TimeSpan.FromMilliseconds(80)))
            {
                cells.Add(HtmlToMarkdown.Convert(cell.Groups[1].Value).Replace('\n', ' ').Replace('\r', ' ').Trim());
            }

            if (cells.Count > 0)
            {
                rows.Add(cells);
            }
        }

        return rows.Count == 0 ? string.Empty : FromRows(rows);
    }

    private static bool TryRows(IReadOnlyList<IReadOnlyList<string>> rows, out string markdown)
    {
        markdown = string.Empty;
        if (rows.Count < 2 || rows[0].Count < 2 || rows.Any(row => row.Count != rows[0].Count || BlockMarker().IsMatch(row[0])) ||
            rows.All(row => string.IsNullOrWhiteSpace(row[0])))
        {
            // An empty first cell on every row is tab-indented text, such as code.
            return false;
        }

        markdown = FromRows(rows);
        return markdown.Length > 0;
    }

    /// <summary>A list item, quote, or heading marker: such lines are Markdown, not spreadsheet rows.</summary>
    [GeneratedRegex(@"^ {0,3}(?:[-*+>](?:\s|$)|#{1,6}(?:\s|$)|\d{1,9}[.)](?:\s|$))")]
    private static partial Regex BlockMarker();

    private static bool LooksLikeMarkdownTable(string text)
        => text.Contains('|', StringComparison.Ordinal) &&
           text.Contains("---", StringComparison.Ordinal);
    private static void AppendRow(StringBuilder builder, IEnumerable<string> cells)
        => builder.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");

    private static string EscapeCell(string cell)
        => EscapePipes((cell ?? string.Empty)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim());

    /// <summary>Escapes each pipe and doubles the backslashes before it, so none of them can end the cell.</summary>
    private static string EscapePipes(string cell)
    {
        var builder = new StringBuilder(cell.Length);
        var backslashes = 0;
        foreach (var ch in cell)
        {
            if (ch == '|')
            {
                builder.Append('\\', backslashes + 1);
            }

            builder.Append(ch);
            backslashes = ch == '\\' ? backslashes + 1 : 0;
        }

        return builder.ToString();
    }
}
