namespace MarkdownMkII.Core.Text;

/// <summary>
/// Tracks Markdown code fences line by line. A fence may sit in a block quote, after its markers, or in a list
/// item, where it may be indented up to three columns past the item's content instead of past the margin.
/// </summary>
internal sealed class MarkdownFence
{
    private char marker;
    private int length;
    private int quotes;
    private int container;
    private int listColumn = -1;

    public bool IsOpen => length > 0;

    public static bool[] CodeLines(LineMap map) => Array.ConvertAll(QuoteDepths(map), depth => depth >= 0);

    /// <summary>For each line, the number of block quotes around the fence it belongs to, or -1 outside fenced code.</summary>
    public static int[] QuoteDepths(LineMap map)
    {
        var depths = new int[map.LineCount];
        var state = new MarkdownFence();
        for (var i = 0; i < depths.Length; i++)
        {
            depths[i] = state.Advance(map.LineText(i)) || state.IsOpen ? state.quotes : -1;
        }

        return depths;
    }

    /// <returns>
    /// True when this line opens or closes the active fence. A fence in a block quote also ends, without a closing
    /// line, where the quote ends; that line then reports only whether it opens a new fence.
    /// </returns>
    public bool Advance(string line)
    {
        var depth = SkipQuotes(line, IsOpen ? quotes : int.MaxValue, out var start);
        if (IsOpen && depth < quotes)
        {
            // Fenced code has no lazy continuation: a line without the quote's markers ends the quote and the code.
            length = 0;
            depth = SkipQuotes(line, int.MaxValue, out start);
        }

        var indent = Indentation(line, ref start);
        if (IsOpen)
        {
            if (indent > container + 3 || !Run(line, start, out var candidate, out var count, out var end) ||
                candidate != marker || count < length || !string.IsNullOrWhiteSpace(line[end..]))
            {
                return false;
            }

            length = 0;
            return true;
        }

        if (start == line.Length)
        {
            return false;
        }

        if (indent < listColumn)
        {
            listColumn = -1;
        }

        var column = Math.Max(0, listColumn);
        if (indent - column <= 3 && TryOpen(line, start, depth, column))
        {
            return true;
        }

        if (ListContent(line, start, indent) is not { } content)
        {
            return false;
        }

        listColumn = content.Column;
        return TryOpen(line, content.Index, depth, listColumn);
    }

    private bool TryOpen(string line, int start, int depth, int column)
    {
        if (!Run(line, start, out var candidate, out var count, out var end) || count < 3 ||
            candidate == '`' && line.AsSpan(end).Contains('`'))
        {
            return false;
        }

        marker = candidate;
        length = count;
        quotes = depth;
        container = column;
        return true;
    }

    private static bool Run(string line, int start, out char candidate, out int count, out int end)
    {
        candidate = start < line.Length ? line[start] : '\0';
        end = start;
        while (end < line.Length && line[end] == candidate)
        {
            end++;
        }

        count = end - start;
        return candidate is '`' or '~';
    }

    /// <summary>Skips at most <paramref name="max"/> block quote markers and returns how many it skipped.</summary>
    private static int SkipQuotes(string line, int max, out int index)
    {
        index = 0;
        var depth = 0;
        while (depth < max)
        {
            var i = index;
            while (i < line.Length && i - index < 3 && line[i] == ' ')
            {
                i++;
            }

            if (i == line.Length || line[i] != '>')
            {
                break;
            }

            i++;
            index = i < line.Length && line[i] == ' ' ? i + 1 : i;
            depth++;
        }

        return depth;
    }

    /// <summary>Columns of whitespace from <paramref name="index"/>, which moves past it; tabs stop every four.</summary>
    private static int Indentation(string line, ref int index)
    {
        var columns = 0;
        while (index < line.Length && line[index] is ' ' or '\t')
        {
            columns += line[index] == '\t' ? 4 - (columns % 4) : 1;
            index++;
        }

        return columns;
    }

    /// <summary>Where a list item's content starts, as an index in the line and as a column.</summary>
    private static (int Index, int Column)? ListContent(string line, int start, int indent)
    {
        if (ListFold.IsThematicBreak(line.AsSpan(start)))
        {
            return null;
        }

        var i = start;
        if (line[i] is '-' or '*' or '+')
        {
            i++;
        }
        else
        {
            while (i < line.Length && i - start < 9 && char.IsAsciiDigit(line[i]))
            {
                i++;
            }

            if (i == start || i == line.Length || line[i] is not ('.' or ')'))
            {
                return null;
            }

            i++;
        }

        var markerEnd = indent + i - start;
        if (i < line.Length && line[i] is not (' ' or '\t'))
        {
            return null;
        }

        var contentIndex = i;
        var spaces = Indentation(line, ref contentIndex);
        return contentIndex == line.Length || spaces > 4
            ? (Math.Min(i + 1, line.Length), markerEnd + 1)
            : (contentIndex, markerEnd + spaces);
    }
}
