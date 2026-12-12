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

        // Only the line under the header is the delimiter row: a body row of dashes is data, as in GFM.
        var delimiter = block.First + 1;
        if (line == delimiter)
        {
            line += reverse ? -1 : 1;
            if (line > block.Last)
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

            var nextLine = line + 1 == delimiter ? line + 2 : line + 1;
            if (nextLine <= block.Last)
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

        var previousLine = line - 1 == delimiter ? line - 2 : line - 1;
        if (previousLine < block.First)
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
                lines[i] = JoinTableRow(cells, i == first + 1, TableIndent(lines[i]));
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
                lines[i] = JoinTableRow(cells, i == first + 1, TableIndent(lines[i]));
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
                lines[i] = JoinTableRow(cells, i == first + 1, TableIndent(lines[i]));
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
        if (TableLineRange(map, line) is not { } block)
        {
            return null;
        }

        // Body rows start under the delimiter row; the header and the delimiter row stay where they are.
        var bodyFirst = block.First + 2;
        var target = line + direction;
        if (line < bodyFirst || target < bodyFirst || target > block.Last)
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
            var cells = SplitTableRow(lines[first + 1]);
            if (caret.Column >= cells.Count)
            {
                return new EditResult(text, start, length);
            }

            cells[caret.Column] = spec;
            lines[first + 1] = JoinTableRow(cells, separator: true, TableIndent(lines[first + 1]));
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
            var bodyStart = first + 2;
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
                parsed.Add((i, cells, i == first + 1));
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
}
