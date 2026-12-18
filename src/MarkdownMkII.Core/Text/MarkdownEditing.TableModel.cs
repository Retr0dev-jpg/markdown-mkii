namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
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

    private static string PadSeparatorCell(string spec, int width)
    {
        spec = (spec ?? string.Empty).Trim();
        var left = spec.StartsWith(':');
        var right = spec.EndsWith(':') && spec.Length > 1;
        var dashes = Math.Max(3, width - (left ? 1 : 0) - (right ? 1 : 0));
        return (left ? ":" : string.Empty) + new string('-', dashes) + (right ? ":" : string.Empty);
    }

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
