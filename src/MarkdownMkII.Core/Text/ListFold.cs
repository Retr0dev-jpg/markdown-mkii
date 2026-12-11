namespace MarkdownMkII.Core.Text;

public static class ListFold
{
    public static IReadOnlyList<FenceRange> Ranges(string markdown)
        => Ranges(new LineMap(markdown ?? string.Empty));

    internal static List<FenceRange> Ranges(LineMap map)
    {
        var codeLines = MarkdownFence.CodeLines(map);
        var ranges = new List<FenceRange>();
        for (var line = 0; line < map.LineCount; line++)
        {
            if (codeLines[line])
            {
                continue;
            }

            if (!TryListItem(map.LineText(line), out var indent))
            {
                continue;
            }

            // Blank lines belong to the item only when indented content follows them.
            var end = line;
            for (var i = line + 1; i < map.LineCount; i++)
            {
                var raw = map.LineText(i);
                if (raw.Trim().Length == 0)
                {
                    continue;
                }

                if (Indentation(raw) > indent)
                {
                    end = i;
                    continue;
                }

                break;
            }

            if (end > line)
            {
                ranges.Add(new FenceRange(line, end));
            }
        }

        return ranges;
    }

    public static FenceRange? At(IReadOnlyList<FenceRange> ranges, int line)
        => FenceFold.Innermost(ranges, line);

    public static bool Toggle(ISet<int> foldedStarts, string markdown, int line)
    {
        var range = At(Ranges(markdown), line);
        if (range is null || range.Value.EndLine <= range.Value.StartLine)
        {
            return false;
        }

        if (!foldedStarts.Add(range.Value.StartLine))
        {
            foldedStarts.Remove(range.Value.StartLine);
        }

        return true;
    }

    public static bool IsLineHidden(string markdown, IReadOnlyCollection<int>? foldedStarts, int line)
    {
        if (foldedStarts is null || foldedStarts.Count == 0)
        {
            return false;
        }

        foreach (var range in Ranges(markdown))
        {
            if (!foldedStarts.Contains(range.StartLine))
            {
                continue;
            }

            if (line > range.StartLine && line <= range.EndLine)
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<(int Start, int Length)> HiddenRanges(string text, IReadOnlyCollection<int>? foldedStarts)
    {
        if (string.IsNullOrEmpty(text) || foldedStarts is null || foldedStarts.Count == 0)
        {
            return [];
        }

        var map = new LineMap(text);
        var ranges = new List<(int Start, int Length)>();
        foreach (var list in Ranges(text))
        {
            if (!foldedStarts.Contains(list.StartLine) || list.EndLine <= list.StartLine)
            {
                continue;
            }

            var from = map.OffsetOfLine(list.StartLine + 1);
            var to = map.OffsetOfLine(list.EndLine + 1);
            var length = to - from;
            if (length > 0)
            {
                ranges.Add((from, length));
            }
        }

        return ranges;
    }

    public static HashSet<int> Starts(string markdown)
        => Ranges(markdown).Select(range => range.StartLine).ToHashSet();

    private static bool TryListItem(string line, out int indent)
    {
        indent = Indentation(line);
        var trimmed = line.TrimStart(' ', '\t');
        if (trimmed.Length == 0 || IsThematicBreak(trimmed))
        {
            return false;
        }

        var marker = 0;
        if (trimmed[0] is '-' or '*' or '+')
        {
            marker = 1;
        }
        else
        {
            while (marker < trimmed.Length && marker < 9 && char.IsAsciiDigit(trimmed[marker]))
            {
                marker++;
            }

            if (marker == 0 || marker == trimmed.Length || trimmed[marker] is not ('.' or ')'))
            {
                return false;
            }

            marker++;
        }

        return marker == trimmed.Length || trimmed[marker] is ' ' or '\t';
    }

    private static bool IsThematicBreak(string trimmed)
    {
        var count = 0;
        foreach (var ch in trimmed)
        {
            if (ch == trimmed[0])
            {
                count++;
            }
            else if (ch is not (' ' or '\t'))
            {
                return false;
            }
        }

        return trimmed[0] is '-' or '*' or '_' && count >= 3;
    }

    /// <summary>Leading whitespace in columns; a tab advances to the next multiple of four.</summary>
    private static int Indentation(string line)
    {
        var columns = 0;
        foreach (var ch in line)
        {
            if (ch == ' ')
            {
                columns++;
            }
            else if (ch == '\t')
            {
                columns += 4 - (columns % 4);
            }
            else
            {
                break;
            }
        }

        return columns;
    }
}
