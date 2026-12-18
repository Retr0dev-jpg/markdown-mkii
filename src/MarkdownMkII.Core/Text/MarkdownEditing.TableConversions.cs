namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    /// <summary>Converts the LF line breaks of generated Markdown to the line ending of <paramref name="document"/>.</summary>
    private static string WithNewlines(string markdown, string document)
    {
        var newline = PreferredNewline(document);
        return newline == "\n" ? markdown : markdown.Replace("\n", newline, StringComparison.Ordinal);
    }

    public static string? TableToDelimited(string text, int start, char separator = ',')
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (!IsTableRow(map.LineText(line)))
        {
            return null;
        }

        var block = TableLineRange(map, line);
        if (block is null)
        {
            return null;
        }

        var rows = new List<string>();
        for (var i = block.Value.First; i <= block.Value.Last; i++)
        {
            if (i == block.Value.First + 1)
            {
                continue;
            }

            var cells = SplitTableRow(map.LineText(i));
            rows.Add(string.Join(separator, cells.Select(cell => QuoteDelimited(UnescapePipes(cell), separator))));
        }

        return rows.Count == 0 ? null : string.Join('\n', rows) + "\n";
    }

    public static string? TableToHtml(string text, int start)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (!IsTableRow(map.LineText(line)))
        {
            return null;
        }

        var block = TableLineRange(map, line);
        if (block is null)
        {
            return null;
        }

        var rows = new List<List<string>>();
        for (var i = block.Value.First; i <= block.Value.Last; i++)
        {
            if (i == block.Value.First + 1)
            {
                continue;
            }

            rows.Add(SplitTableRow(map.LineText(i)));
        }

        if (rows.Count == 0)
        {
            return null;
        }

        var builder = new System.Text.StringBuilder();
        builder.AppendLine("<table>");
        for (var i = 0; i < rows.Count; i++)
        {
            if (i == 0)
            {
                builder.AppendLine("<thead>");
            }
            else if (i == 1)
            {
                builder.AppendLine("<tbody>");
            }

            var tag = i == 0 ? "th" : "td";
            builder.Append("<tr>");
            foreach (var cell in rows[i])
            {
                builder.Append('<').Append(tag).Append('>')
                    .Append(System.Net.WebUtility.HtmlEncode(UnescapePipes(cell)))
                    .Append("</").Append(tag).Append('>');
            }

            builder.AppendLine("</tr>");
            if (i == 0)
            {
                builder.AppendLine("</thead>");
            }
        }

        if (rows.Count > 1)
        {
            builder.AppendLine("</tbody>");
        }

        builder.AppendLine("</table>");
        return builder.ToString();
    }

    public static EditResult InsertTableFromDelimited(string text, int start, int length, string source)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var rows = ParseDelimited(source);
        return rows.Count == 0 ? new EditResult(text, start, length) :
            InsertText(text, start, length, WithNewlines(MarkdownTables.FromRows(rows), text));
    }

    public static EditResult? TableToList(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (!IsTableRow(map.LineText(line)))
        {
            return null;
        }

        var block = TableLineRange(map, line);
        if (block is null)
        {
            return null;
        }

        var bullets = new List<string>();
        for (var i = block.Value.First; i <= block.Value.Last; i++)
        {
            if (i == block.Value.First + 1)
            {
                continue;
            }

            var cells = SplitTableRow(map.LineText(i));
            if (i == block.Value.First)
            {
                continue;
            }

            var body = string.Join(" — ", cells.Where(cell => cell.Length > 0));
            if (body.Length == 0)
            {
                continue;
            }

            bullets.Add("- " + body);
        }

        if (bullets.Count == 0)
        {
            return null;
        }

        var first = map.LineSpan(block.Value.First);
        var last = map.LineSpan(block.Value.Last);
        var newline = PreferredNewline(text);
        var markdown = string.Join(newline, bullets) + newline;
        return InsertText(text, first.Start, last.Start + last.Length - first.Start, markdown);
    }

    public static EditResult? ListToTable(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var code = MarkdownFence.CodeLines(map);
        if (length == 0)
        {
            (first, last) = ListItemRun(map, code, first);
        }

        var rows = new List<IReadOnlyList<string>>();
        int firstItem = -1, lastItem = -1;
        for (var i = first; i <= last; i++)
        {
            var line = map.LineText(i);
            if (code[i] || !TryListPrefix(line, out _, out _, out var rest, out _))
            {
                // The table replaces the selected lines, so anything else in them would be lost.
                if (!string.IsNullOrWhiteSpace(line))
                {
                    return null;
                }

                continue;
            }

            firstItem = firstItem < 0 ? i : firstItem;
            lastItem = i;
            rows.Add(SplitListCells(rest));
        }

        if (rows.Count == 0)
        {
            return null;
        }

        var width = rows.Max(row => row.Count);
        IReadOnlyList<string> header = width <= 1
            ? ["Item"]
            : Enumerable.Range(1, width).Select(index => "Col" + index).ToList();
        rows.Insert(0, header);
        var table = WithNewlines(MarkdownTables.FromRows(rows), text);
        var firstSpan = map.LineSpan(firstItem);
        var lastSpan = map.LineSpan(lastItem);
        return InsertText(text, firstSpan.Start, lastSpan.Start + lastSpan.Length - firstSpan.Start, table);
    }

    /// <summary>Cells of a list item: split on unescaped pipes (keeping empty cells), otherwise on tabs or commas.</summary>
    private static List<string> SplitListCells(string rest)
    {
        rest = (rest ?? string.Empty).Trim();
        List<string> cells;
        if (TableDelimiters(rest).Count > 0)
        {
            cells = SplitTableRow(rest);
        }
        else if (rest.Contains('\t') || rest.Contains(','))
        {
            var parsed = DelimitedText.Parse(rest, rest.Contains('\t') ? '\t' : ',', trimCells: true);
            cells = parsed.Count == 0 ? [rest] : parsed[0];
        }
        else
        {
            cells = [rest];
        }

        // FromRows escapes pipes again.
        return cells.ConvertAll(UnescapePipes);
    }

    private static string QuoteDelimited(string cell, char separator)
    {
        cell ??= string.Empty;
        if (cell.IndexOfAny(['"', '\n', '\r', separator]) < 0)
        {
            return cell;
        }

        return "\"" + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static List<List<string>> ParseDelimited(string source)
        => DelimitedText.Parse(source, trimCells: true);
}
