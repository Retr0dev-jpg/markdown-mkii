namespace MarkdownMkII.Core.Text;

public readonly record struct FenceRange(int StartLine, int EndLine);

public static class FenceFold
{
    public static IReadOnlyList<FenceRange> Ranges(string markdown)
        => Ranges(new LineMap(markdown ?? string.Empty));

    internal static List<FenceRange> Ranges(LineMap map)
    {
        var ranges = new List<FenceRange>();
        var state = new MarkdownFence();
        var open = -1;
        for (var line = 0; line < map.LineCount; line++)
        {
            var fenceLine = state.Advance(map.LineText(line));
            if (!state.IsOpen && !fenceLine)
            {
                // A quoted fence that ends with its quote has no closing line to fold to.
                open = -1;
            }

            if (!fenceLine)
            {
                continue;
            }

            if (open < 0 || state.IsOpen)
            {
                open = line;
                continue;
            }

            ranges.Add(new FenceRange(open, line));
            open = -1;
        }

        return ranges;
    }

    public static FenceRange? At(IReadOnlyList<FenceRange> ranges, int line)
    {
        foreach (var range in ranges)
        {
            if (line >= range.StartLine && line <= range.EndLine)
            {
                return range;
            }
        }

        return null;
    }

    /// <summary>The range around <paramref name="line"/> that starts last, i.e. the innermost of nested ranges.</summary>
    internal static FenceRange? Innermost(IEnumerable<FenceRange> ranges, int line)
    {
        FenceRange? best = null;
        foreach (var range in ranges)
        {
            if (line >= range.StartLine && line <= range.EndLine && (best is null || range.StartLine > best.Value.StartLine))
            {
                best = range;
            }
        }

        return best;
    }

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

    public static HashSet<int> Starts(string markdown)
        => Ranges(markdown).Select(range => range.StartLine).ToHashSet();
}
