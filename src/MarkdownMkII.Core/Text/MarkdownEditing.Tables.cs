namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    public static EditResult? AdvanceTableCell(string text, int start, int length, bool reverse)
    {
        text ??= string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (TableLineRange(map, line) is not { } block)
        {
            return null;
        }

        while (line >= 0 && IsSeparatorRow(map.LineText(line)))
        {
            line += reverse ? -1 : 1;
            if (line < 0 || line >= map.LineCount || !IsTableRow(map.LineText(line)))
            {
                return null;
            }
        }

        var lineText = map.LineText(line);
        var cells = TableCellRanges(lineText);
        if (cells.Count == 0)
        {
            return null;
        }

        var lineStart = map.OffsetOfLine(line);
        var index = TableColumnAt(lineText, start - lineStart);
        if (!reverse)
        {
            if (index < cells.Count - 1)
            {
                var next = cells[index + 1];
                return new EditResult(text, lineStart + next.Start, next.Length);
            }

            var nextLine = line + 1;
            while (nextLine < map.LineCount && IsSeparatorRow(map.LineText(nextLine)))
            {
                nextLine++;
            }

            if (nextLine < map.LineCount && IsTableRow(map.LineText(nextLine)))
            {
                var nextCells = TableCellRanges(map.LineText(nextLine));
                if (nextCells.Count == 0)
                {
                    return null;
                }

                return new EditResult(text, map.OffsetOfLine(nextLine) + nextCells[0].Start, nextCells[0].Length);
            }

            var newline = PreferredNewline(text);
            var inserted = EmptyTableRow(TableIndent(lineText), cells.Count) + newline;
            var prefixLength = 0;
            var insertAt = map.OffsetOfLine(Math.Max(line, block.First + 1) + 1);
            if (insertAt > text.Length)
            {
                insertAt = text.Length;
            }

            if (insertAt == text.Length && text.Length > 0 && text[^1] is not ('\r' or '\n'))
            {
                inserted = newline + inserted;
                prefixLength = newline.Length;
                insertAt = text.Length;
            }

            var rebuilt = text[..insertAt] + inserted + text[insertAt..];
            var newLineStart = insertAt + prefixLength;
            var newCells = TableCellRanges(inserted.Trim('\r', '\n'));
            var first = newCells.Count == 0 ? (Start: 1, Length: 0) : newCells[0];
            return new EditResult(rebuilt, newLineStart + first.Start, first.Length);
        }

        if (index > 0)
        {
            var previous = cells[index - 1];
            return new EditResult(text, lineStart + previous.Start, previous.Length);
        }

        var previousLine = line - 1;
        while (previousLine >= 0 && IsSeparatorRow(map.LineText(previousLine)))
        {
            previousLine--;
        }

        if (previousLine < 0 || !IsTableRow(map.LineText(previousLine)))
        {
            var first = cells[0];
            return new EditResult(text, lineStart + first.Start, first.Length);
        }

        var prevCells = TableCellRanges(map.LineText(previousLine));
        if (prevCells.Count == 0)
        {
            return null;
        }

        var last = prevCells[^1];
        return new EditResult(text, map.OffsetOfLine(previousLine) + last.Start, last.Length);
    }

    public static string HeadingAnchor(string title)
    {
        title ??= string.Empty;
        var chars = title.Trim().ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : ch is ' ' or '-' ? '-' : '\0')
            .Where(ch => ch != '\0');
        var slug = new string(chars.ToArray());
        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }

        return slug.Trim('-');
    }

    public static EditResult? AddTableRow(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (TableLineRange(map, line) is not { } block)
        {
            return null;
        }

        var header = map.LineText(block.First);
        var row = EmptyTableRow(TableIndent(header), TableCellRanges(header).Count);
        // From the header or the delimiter row, the new row becomes the first body row.
        var (rebuilt, rowStart) = InsertLineAfter(text, map, Math.Max(line, block.First + 1), row);
        var cells = TableCellRanges(row);
        var first = cells.Count == 0 ? (Start: 1, Length: 0) : cells[0];
        return new EditResult(rebuilt, rowStart + first.Start, first.Length);
    }

    /// <summary>Converts the LF line breaks of generated Markdown to the line ending of <paramref name="document"/>.</summary>
    private static string WithNewlines(string markdown, string document)
    {
        var newline = PreferredNewline(document);
        return newline == "\n" ? markdown : markdown.Replace("\n", newline, StringComparison.Ordinal);
    }

    /// <summary>Inserts <paramref name="content"/> as a new line after <paramref name="line"/>, with the document's line ending.</summary>
    private static (string Text, int LineStart) InsertLineAfter(string text, LineMap map, int line, string content)
    {
        var newline = PreferredNewline(text);
        var insertAt = map.OffsetOfLine(line + 1);
        var prefix = insertAt == text.Length && text.Length > 0 && text[^1] is not ('\r' or '\n') ? newline : string.Empty;
        return (text[..insertAt] + prefix + content + newline + text[insertAt..], insertAt + prefix.Length);
    }

    public static EditResult? DuplicateTableRow(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var raw = map.LineText(line);
        if (TableLineRange(map, line) is not { } block || line == block.First + 1)
        {
            return null;
        }

        // A copy of the header goes below the delimiter row, as the first body row.
        var (rebuilt, rowStart) = InsertLineAfter(text, map, line == block.First ? line + 1 : line, raw);
        return new EditResult(rebuilt, rowStart, raw.Length);
    }

    public static EditResult? DuplicateListItem(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var raw = map.LineText(line);
        if (!TryListPrefix(raw, out _, out _, out _, out _) || AnyCodeLine(map, line, line))
        {
            return null;
        }

        var (rebuilt, lineStart) = InsertLineAfter(text, map, line, raw);
        return new EditResult(rebuilt, lineStart, raw.Length);
    }

    public static EditResult? MoveListItem(string text, int start, int length, int direction)
    {
        if (direction == 0)
        {
            return new EditResult(text ?? string.Empty, start, length);
        }

        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var lines = Lines(map);
        if (line < 0 || line >= lines.Count || !TryListPrefix(lines[line], out var indent, out _, out _, out _))
        {
            return null;
        }

        var target = line + (direction < 0 ? -1 : 1);
        if (target < 0 || target >= lines.Count ||
            !TryListPrefix(lines[target], out var targetIndent, out _, out _, out _) ||
            indent != targetIndent || AnyCodeLine(map, Math.Min(line, target), Math.Max(line, target)))
        {
            return null;
        }

        (lines[line], lines[target]) = (lines[target], lines[line]);
        return RebuildLines(lines, text, RebuiltLineStart(lines, target, text), lines[target].Length);
    }

    public static EditResult? DeleteListItem(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (!TryListPrefix(map.LineText(line), out _, out _, out _, out _) || AnyCodeLine(map, line, line))
        {
            return null;
        }

        var span = map.LineSpan(line);
        var rebuilt = text[..span.Start] + (span.Start + span.Length < text.Length
            ? text[(span.Start + span.Length)..]
            : string.Empty);
        return new EditResult(rebuilt, Math.Min(span.Start, rebuilt.Length), 0);
    }

    public static EditResult? DeleteTableRow(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        // Only body rows: without its header or delimiter row the table stops rendering.
        if (TableLineRange(map, line) is not { } block || line <= block.First + 1)
        {
            return null;
        }

        var span = map.LineSpan(line);
        var rebuilt = text[..span.Start] + text[(span.Start + span.Length)..];
        var caret = Math.Min(span.Start, rebuilt.Length);
        return new EditResult(rebuilt, caret, 0);
    }

    public static EditResult? AddTableColumn(string text, int start, int length)
    {
        return MutateTable(text, start, (map, first, last, caret) =>
        {
            var lines = Lines(map);
            for (var i = first; i <= last; i++)
            {
                var cells = SplitTableRow(lines[i]);
                var separator = i == first + 1;
                cells.Insert(Math.Min(caret.Column + 1, cells.Count), separator ? "---" : string.Empty);
                lines[i] = JoinTableRow(cells, separator, TableIndent(lines[i]));
            }

            return RebuildTable(lines, text, caret, caret.Column + 1);
        });
    }

    public static EditResult? DuplicateTableColumn(string text, int start, int length)
    {
        return MutateTable(text, start, (map, first, last, caret) =>
        {
            var column = caret.Column;
            var lines = Lines(map);
            for (var i = first; i <= last; i++)
            {
                var cells = SplitTableRow(lines[i]);
                if (column >= cells.Count)
                {
                    return new EditResult(text, start, length);
                }

                cells.Insert(column + 1, cells[column]);
                lines[i] = JoinTableRow(cells, IsSeparatorRow(lines[i]), TableIndent(lines[i]));
            }

            return RebuildTable(lines, text, caret, column + 1, caret.Offset);
        });
    }

    public static EditResult? DeleteTableColumn(string text, int start, int length)
    {
        return MutateTable(text, start, (map, first, last, caret) =>
        {
            var column = caret.Column;
            var lines = Lines(map);
            for (var i = first; i <= last; i++)
            {
                var cells = SplitTableRow(lines[i]);
                if (cells.Count <= 1 || column >= cells.Count)
                {
                    continue;
                }

                cells.RemoveAt(column);
                lines[i] = JoinTableRow(cells, IsSeparatorRow(lines[i]), TableIndent(lines[i]));
            }

            return RebuildTable(lines, text, caret, column);
        });
    }

    public static EditResult? MoveTableColumn(string text, int start, int length, int direction)
    {
        if (direction == 0)
        {
            return new EditResult(text ?? string.Empty, start, length);
        }

        return MutateTable(text, start, (map, first, last, caret) =>
        {
            var column = caret.Column;
            var target = column + direction;
            if (target < 0)
            {
                return new EditResult(text, start, length);
            }

            var lines = Lines(map);
            for (var i = first; i <= last; i++)
            {
                var cells = SplitTableRow(lines[i]);
                if (column >= cells.Count || target >= cells.Count)
                {
                    return new EditResult(text, start, length);
                }

                (cells[column], cells[target]) = (cells[target], cells[column]);
                lines[i] = JoinTableRow(cells, IsSeparatorRow(lines[i]), TableIndent(lines[i]));
            }

            return RebuildTable(lines, text, caret, target, caret.Offset);
        });
    }

    public static EditResult? MoveTableRow(string text, int start, int length, int direction)
    {
        if (direction == 0)
        {
            return new EditResult(text ?? string.Empty, start, length);
        }

        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (!IsTableRow(map.LineText(line)) || IsSeparatorRow(map.LineText(line)))
        {
            return null;
        }

        var block = TableLineRange(map, line);
        if (block is null)
        {
            return null;
        }

        var sep = -1;
        for (var i = block.Value.First; i <= block.Value.Last; i++)
        {
            if (IsSeparatorRow(map.LineText(i)))
            {
                sep = i;
                break;
            }
        }

        var bodyFirst = sep >= 0 ? sep + 1 : block.Value.First + 1;
        if (line < bodyFirst || line > block.Value.Last)
        {
            return null;
        }

        var target = line + direction;
        if (target == sep)
        {
            target += direction;
        }

        if (target < bodyFirst || target > block.Value.Last)
        {
            return null;
        }

        var lines = Lines(map);
        var caretInLine = Math.Clamp(start - map.OffsetOfLine(line), 0, lines[line].Length);
        (lines[line], lines[target]) = (lines[target], lines[line]);
        return RebuildLines(lines, text, RebuiltLineStart(lines, target, text) + caretInLine, 0);
    }

    public static EditResult? AlignTableColumn(string text, int start, int length, string align)
    {
        align = (align ?? "left").Trim().ToLowerInvariant();
        var spec = align switch
        {
            "center" => ":---:",
            "right" => "---:",
            _ => ":---"
        };

        return MutateTable(text, start, (map, first, last, caret) =>
        {
            var lines = Lines(map);
            for (var i = first; i <= last; i++)
            {
                if (!IsSeparatorRow(lines[i]))
                {
                    continue;
                }

                var cells = SplitTableRow(lines[i]);
                if (caret.Column >= cells.Count)
                {
                    return new EditResult(text, start, length);
                }

                cells[caret.Column] = spec;
                lines[i] = JoinTableRow(cells, separator: true, TableIndent(lines[i]));
            }

            return RebuildTable(lines, text, caret, caret.Column, caret.Offset);
        });
    }

    public static EditResult? SortTableColumn(string text, int start, int length)
        => SortTableColumn(text, start, length, descending: false);

    public static EditResult? SortTableColumn(string text, int start, int length, bool descending)
    {
        return MutateTable(text, start, (map, first, last, caret) =>
        {
            var column = caret.Column;
            var lines = Lines(map);
            var bodyStart = first + 1;
            if (bodyStart <= last && IsSeparatorRow(lines[bodyStart]))
            {
                bodyStart++;
            }

            if (bodyStart > last)
            {
                return new EditResult(text, start, length);
            }

            var rows = new List<(string Line, string Key, double? Number)>();
            for (var i = bodyStart; i <= last; i++)
            {
                var cells = SplitTableRow(lines[i]);
                var key = column < cells.Count ? cells[column].Trim() : string.Empty;
                rows.Add((lines[i], key, TryParseSortNumber(key, out var number) ? number : null));
            }

            // As in spreadsheets, empty cells go last in both directions and do not make a column textual.
            var filled = rows.Where(row => row.Key.Length > 0).ToList();
            var numeric = filled.Count > 0 && filled.TrueForAll(row => row.Number is not null);
            var comparer = new NaturalComparer(System.Globalization.CultureInfo.CurrentCulture.CompareInfo);
            var ordered = numeric
                ? descending ? filled.OrderByDescending(row => row.Number) : filled.OrderBy(row => row.Number)
                : descending ? filled.OrderByDescending(row => row.Key, comparer) : filled.OrderBy(row => row.Key, comparer);

            var rebuilt = lines;
            var cursor = bodyStart;
            foreach (var row in ordered.Concat(rows.Where(row => row.Key.Length == 0)))
            {
                rebuilt[cursor++] = row.Line;
            }

            return RebuildTable(rebuilt, text, caret, column, caret.Offset);
        });
    }

    public static EditResult? TransposeTable(string text, int start, int length)
    {
        return MutateTable(text, start, (map, first, last, _) =>
        {
            var lines = Lines(map);
            var rows = new List<List<string>>();
            for (var i = first; i <= last; i++)
            {
                if (i != first + 1)
                {
                    rows.Add(SplitTableRow(lines[i]));
                }
            }

            var width = rows.Max(row => row.Count);
            if (width < 1)
            {
                return new EditResult(text, start, length);
            }

            foreach (var row in rows)
            {
                while (row.Count < width)
                {
                    row.Add(string.Empty);
                }
            }

            var indent = TableIndent(lines[first]);
            var transposed = new List<string>();
            for (var column = 0; column < width; column++)
            {
                transposed.Add(JoinTableRow(rows.Select(row => row[column]).ToList(), separator: false, indent));
            }

            transposed.Insert(1, JoinTableRow(Enumerable.Repeat("---", rows.Count).ToList(), separator: true, indent));
            var rebuilt = lines.Take(first).Concat(transposed).Concat(lines.Skip(last + 1)).ToList();
            return RebuildLines(rebuilt, text, map.OffsetOfLine(first), 0);
        });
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
            if (IsSeparatorRow(map.LineText(i)))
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
            if (IsSeparatorRow(map.LineText(i)))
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

    public static EditResult? FormatTable(string text, int start, int length)
    {
        return MutateTable(text, start, (map, first, last, caret) =>
        {
            var lines = Lines(map);
            var parsed = new List<(int Index, List<string> Cells, bool Separator)>();
            var width = 0;
            for (var i = first; i <= last; i++)
            {
                if (!IsTableRow(lines[i]))
                {
                    continue;
                }

                var cells = SplitTableRow(lines[i]);
                width = Math.Max(width, cells.Count);
                parsed.Add((i, cells, IsSeparatorRow(lines[i])));
            }

            if (parsed.Count == 0 || width == 0)
            {
                return new EditResult(text, start, length);
            }

            foreach (var row in parsed)
            {
                while (row.Cells.Count < width)
                {
                    row.Cells.Add(string.Empty);
                }
            }

            var colWidths = new int[width];
            foreach (var row in parsed)
            {
                for (var c = 0; c < width; c++)
                {
                    var cell = row.Separator ? PadSeparatorCell(row.Cells[c], 3) : row.Cells[c];
                    colWidths[c] = Math.Max(colWidths[c], Math.Max(3, DisplayWidth(cell)));
                }
            }

            foreach (var row in parsed)
            {
                for (var c = 0; c < width; c++)
                {
                    row.Cells[c] = row.Separator
                        ? PadSeparatorCell(row.Cells[c], colWidths[c])
                        : row.Cells[c] + new string(' ', Math.Max(0, colWidths[c] - DisplayWidth(row.Cells[c])));
                }

                lines[row.Index] = JoinTableRow(row.Cells, row.Separator, TableIndent(lines[row.Index]));
            }

            return RebuildTable(lines, text, caret, caret.Column, caret.Offset);
        });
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
            if (IsSeparatorRow(map.LineText(i)))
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

    /// <summary>The list item lines around <paramref name="line"/>, or just that line when it is not a list item.</summary>
    private static (int First, int Last) ListItemRun(LineMap map, bool[] code, int line)
    {
        bool IsItem(int index) => !code[index] && TryListPrefix(map.LineText(index), out _, out _, out _, out _);
        if (!IsItem(line))
        {
            return (line, line);
        }

        var first = line;
        while (first > 0 && IsItem(first - 1))
        {
            first--;
        }

        var last = line;
        while (last + 1 < map.LineCount && IsItem(last + 1))
        {
            last++;
        }

        return (first, last);
    }

    /// <summary>A number in the current or the invariant culture, ignoring a currency or percent sign at either end.</summary>
    private static bool TryParseSortNumber(string key, out double value)
    {
        var span = key.AsSpan().Trim();
        while (span.Length > 0 && IsUnitSign(span[0]))
        {
            span = span[1..].TrimStart();
        }

        while (span.Length > 0 && IsUnitSign(span[^1]))
        {
            span = span[..^1].TrimEnd();
        }

        const System.Globalization.NumberStyles style = System.Globalization.NumberStyles.Float;
        value = 0;
        return span.Length > 0 &&
               (double.TryParse(span, style, System.Globalization.CultureInfo.CurrentCulture, out value) ||
                double.TryParse(span, style, System.Globalization.CultureInfo.InvariantCulture, out value));

        static bool IsUnitSign(char ch)
            => ch == '%' || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.CurrencySymbol;
    }

    /// <summary>Case-insensitive culture order that compares runs of digits by value, so "item 2" comes before "item 10".</summary>
    private sealed class NaturalComparer(System.Globalization.CompareInfo compare) : IComparer<string>
    {
        public int Compare(string? x, string? y)
        {
            x ??= string.Empty;
            y ??= string.Empty;
            int i = 0, j = 0;
            while (i < x.Length && j < y.Length)
            {
                var digits = char.IsAsciiDigit(x[i]);
                var xEnd = RunEnd(x, i, digits);
                var yEnd = RunEnd(y, j, char.IsAsciiDigit(y[j]));
                int result;
                if (digits && char.IsAsciiDigit(y[j]))
                {
                    var a = x.AsSpan(i, xEnd - i).TrimStart('0');
                    var b = y.AsSpan(j, yEnd - j).TrimStart('0');
                    result = a.Length != b.Length ? a.Length.CompareTo(b.Length) : a.SequenceCompareTo(b);
                }
                else
                {
                    result = compare.Compare(x, i, xEnd - i, y, j, yEnd - j, System.Globalization.CompareOptions.IgnoreCase);
                }

                if (result != 0)
                {
                    return result;
                }

                i = xEnd;
                j = yEnd;
            }

            return (x.Length - i).CompareTo(y.Length - j);
        }

        private static int RunEnd(string value, int start, bool digits)
        {
            var end = start;
            while (end < value.Length && char.IsAsciiDigit(value[end]) == digits)
            {
                end++;
            }

            return end;
        }
    }

    /// <summary>The caret's row, its cell, and its offset inside the cell's trimmed content.</summary>
    private readonly record struct TableCaret(int Line, int Column, int Offset);

    private static EditResult? MutateTable(
        string text,
        int start,
        Func<LineMap, int, int, TableCaret, EditResult> mutate)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var block = TableLineRange(map, line);
        if (block is null)
        {
            return null;
        }

        var lineText = map.LineText(line);
        var caretInLine = Math.Clamp(start - map.OffsetOfLine(line), 0, lineText.Length);
        var column = TableColumnAt(lineText, caretInLine);
        var cells = TableCellRanges(lineText);
        var offset = cells.Count == 0 ? 0 : Math.Clamp(caretInLine - cells[column].Start, 0, cells[column].Length);
        return mutate(map, block.Value.First, block.Value.Last, new TableCaret(line, column, offset));
    }

    /// <summary>Rebuilds the text with the caret in <paramref name="column"/> of the caret's row, which may have moved.</summary>
    private static EditResult RebuildTable(List<string> lines, string source, TableCaret caret, int column, int offset = 0)
    {
        var position = RebuiltLineStart(lines, caret.Line, source);
        var cells = TableCellRanges(lines[caret.Line]);
        if (cells.Count > 0)
        {
            var cell = cells[Math.Clamp(column, 0, cells.Count - 1)];
            position += cell.Start + Math.Clamp(offset, 0, cell.Length);
        }

        return RebuildLines(lines, source, position, 0);
    }

    /// <summary>Offset of <paramref name="line"/> in the text that <see cref="RebuildLines"/> builds from <paramref name="lines"/>.</summary>
    private static int RebuiltLineStart(IReadOnlyList<string> lines, int line, string source)
    {
        var newline = PreferredNewline(source).Length;
        var position = 0;
        for (var i = 0; i < line; i++)
        {
            position += lines[i].Length + newline;
        }

        return position;
    }

    /// <summary>The cell holding the caret: the number of delimiters before it, not counting a leading pipe.</summary>
    private static int TableColumnAt(string line, int caretInLine)
    {
        var cells = TableCellRanges(line).Count;
        var delimiters = TableDelimiters(line);
        var column = 0;
        for (var i = 0; i < delimiters.Count && delimiters[i] < caretInLine; i++)
        {
            if (i > 0 || !string.IsNullOrWhiteSpace(line[..delimiters[0]]))
            {
                column++;
            }
        }

        return Math.Clamp(column, 0, Math.Max(0, cells - 1));
    }

    private static (int First, int Last)? TableLineRange(LineMap map, int line)
    {
        if (!IsTableRow(map.LineText(line)) || MarkdownFence.CodeLines(map)[line])
        {
            return null;
        }

        var first = line;
        while (first > 0 && IsTableRow(map.LineText(first - 1)))
        {
            first--;
        }

        var last = line;
        while (last + 1 < map.LineCount && IsTableRow(map.LineText(last + 1)))
        {
            last++;
        }

        // Without a delimiter row under the header, Markdig renders the lines as text.
        return last > first && IsSeparatorRow(map.LineText(first + 1)) ? (first, last) : null;
    }

    private static List<string> SplitTableRow(string line)
        => TableCellRanges(line).Select(cell => line.Substring(cell.Start, cell.Length)).ToList();

    /// <param name="indent">Leading whitespace of the row, which keeps a table nested in a list item.</param>
    private static string JoinTableRow(IReadOnlyList<string> cells, bool separator, string indent)
    {
        if (separator)
        {
            return indent + "| " + string.Join(" | ", cells.Select(cell => cell.Length == 0 ? "---" : cell)) + " |";
        }

        return indent + "| " + string.Join(" | ", cells) + " |";
    }

    private static string TableIndent(string line) => line[..(line.Length - line.TrimStart().Length)];

    private static string EmptyTableRow(string indent, int cells)
        => indent + "|" + string.Join(" | ", Enumerable.Repeat(" ", Math.Max(1, cells))) + "|";

    // East Asian wide and fullwidth characters and default emoji presentation take two monospace columns.
    private static readonly (int First, int Last)[] WideRanges =
    [
        (0x1100, 0x115F), (0x231A, 0x231B), (0x2329, 0x232A), (0x23E9, 0x23EC), (0x23F0, 0x23F0), (0x23F3, 0x23F3),
        (0x25FD, 0x25FE), (0x2614, 0x2615), (0x2648, 0x2653), (0x267F, 0x267F), (0x2693, 0x2693), (0x26A1, 0x26A1),
        (0x26AA, 0x26AB), (0x26BD, 0x26BE), (0x26C4, 0x26C5), (0x26CE, 0x26CE), (0x26D4, 0x26D4), (0x26EA, 0x26EA),
        (0x26F2, 0x26F3), (0x26F5, 0x26F5), (0x26FA, 0x26FA), (0x26FD, 0x26FD), (0x2705, 0x2705), (0x270A, 0x270B),
        (0x2728, 0x2728), (0x274C, 0x274C), (0x274E, 0x274E), (0x2753, 0x2755), (0x2757, 0x2757), (0x2795, 0x2797),
        (0x27B0, 0x27B0), (0x27BF, 0x27BF), (0x2B1B, 0x2B1C), (0x2B50, 0x2B50), (0x2B55, 0x2B55), (0x2E80, 0x303E),
        (0x3041, 0x33FF), (0x3400, 0x4DBF), (0x4E00, 0x9FFF), (0xA000, 0xA4CF), (0xA960, 0xA97F), (0xAC00, 0xD7A3),
        (0xF900, 0xFAFF), (0xFE10, 0xFE19), (0xFE30, 0xFE6F), (0xFF00, 0xFF60), (0xFFE0, 0xFFE6), (0x1F004, 0x1F004),
        (0x1F0CF, 0x1F0CF), (0x1F18E, 0x1F18E), (0x1F191, 0x1F19A), (0x1F200, 0x1F251), (0x1F300, 0x1F64F),
        (0x1F680, 0x1F6FF), (0x1F7E0, 0x1F7EB), (0x1F90C, 0x1F9FF), (0x1FA70, 0x1FAFF), (0x20000, 0x3FFFD)
    ];

    /// <summary>Monospace columns of the text, per user-perceived character: two for wide ones, none for combining marks.</summary>
    private static int DisplayWidth(string text)
    {
        var width = 0;
        var elements = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            System.Text.Rune.DecodeFromUtf16(element, out var rune, out _);
            if (element.Contains('️') || Array.Exists(WideRanges, range => rune.Value >= range.First && rune.Value <= range.Last))
            {
                width += 2;
            }
            else if (System.Text.Rune.GetUnicodeCategory(rune) is not (System.Globalization.UnicodeCategory.NonSpacingMark
                     or System.Globalization.UnicodeCategory.EnclosingMark or System.Globalization.UnicodeCategory.Format))
            {
                width++;
            }
        }

        return width;
    }

    /// <summary>Drops the backslash before each pipe, as GFM does before reading the cell (inverse of <c>MarkdownTables.EscapePipes</c>).</summary>
    private static string UnescapePipes(string cell) => cell.Replace("\\|", "|", StringComparison.Ordinal);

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

    private static bool IsTableRow(string line)
        => line.TrimStart().StartsWith('|') && TableCellRanges(line).Count > 0;

    private static bool IsSeparatorRow(string line)
    {
        if (!IsTableRow(line))
        {
            return false;
        }

        return SplitTableRow(line).All(IsDelimiterCell);
    }

    /// <summary>GFM delimiter cell: one or more '-', with an optional colon at either end.</summary>
    private static bool IsDelimiterCell(string cell)
    {
        var spec = cell.AsSpan().Trim();
        if (spec.StartsWith(":"))
        {
            spec = spec[1..];
        }

        if (spec.EndsWith(":"))
        {
            spec = spec[..^1];
        }

        return spec.Length > 0 && !spec.ContainsAnyExcept('-');
    }

    /// <summary>Unescaped pipes outside code spans: Markdig gives code spans priority over cell delimiters.</summary>
    private static List<int> TableDelimiters(string line)
    {
        var delimiters = new List<int>();
        for (var i = 0; i < line.Length; i++)
        {
            switch (line[i])
            {
                case '\\':
                    i++;
                    break;
                case '`':
                    var run = BacktickRun(line, i);
                    var close = ClosingBackticks(line, i + run, run);
                    i = (close < 0 ? i + run : close + run) - 1;
                    break;
                case '|':
                    delimiters.Add(i);
                    break;
            }
        }

        return delimiters;
    }

    private static int BacktickRun(string line, int start)
    {
        var end = start;
        while (end < line.Length && line[end] == '`')
        {
            end++;
        }

        return end - start;
    }

    /// <summary>Start of the next run of exactly <paramref name="run"/> backticks from <paramref name="from"/>, which closes a code span; -1 if none.</summary>
    private static int ClosingBackticks(string line, int from, int run)
    {
        var i = from;
        while (i < line.Length)
        {
            if (line[i] != '`')
            {
                i++;
                continue;
            }

            var length = BacktickRun(line, i);
            if (length == run)
            {
                return i;
            }

            i += length;
        }

        return -1;
    }

    /// <summary>Whether <paramref name="index"/> falls inside an inline code span of the line.</summary>
    private static bool InCodeSpan(string line, int index)
    {
        for (var i = 0; i < line.Length && i <= index; i++)
        {
            if (line[i] == '\\')
            {
                i++;
                continue;
            }

            if (line[i] != '`')
            {
                continue;
            }

            var run = BacktickRun(line, i);
            var close = ClosingBackticks(line, i + run, run);
            if (close < 0)
            {
                i += run - 1;
                continue;
            }

            if (index < close + run)
            {
                return true;
            }

            i = close + run - 1;
        }

        return false;
    }

    private static List<(int Start, int Length)> TableCellRanges(string line)
    {
        var delimiters = TableDelimiters(line);
        var ranges = new List<(int Start, int Length)>();
        if (delimiters.Count == 0)
        {
            return ranges;
        }

        var start = 0;
        foreach (var delimiter in delimiters)
        {
            if (delimiter == delimiters[0] && string.IsNullOrWhiteSpace(line[..delimiter]))
            {
                start = delimiter + 1;
                continue;
            }

            AddCell(start, delimiter);
            start = delimiter + 1;
        }

        if (!string.IsNullOrWhiteSpace(line[start..]))
        {
            AddCell(start, line.Length);
        }

        return ranges;

        void AddCell(int from, int to)
        {
            while (from < to && char.IsWhiteSpace(line[from]))
            {
                from++;
            }

            while (to > from && char.IsWhiteSpace(line[to - 1]))
            {
                to--;
            }

            ranges.Add((from, to - from));
        }
    }
}
