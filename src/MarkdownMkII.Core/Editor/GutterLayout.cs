namespace MarkdownMkII.Core.Editor;

/// <summary>A line number and its top relative to the viewport.</summary>
public readonly record struct GutterLabel(int Line, double Top);

/// <summary>
/// Chooses which logical lines get a number. <c>top(line)</c> is the top of the line's first row in the
/// text's own coordinates, unaffected by scrolling; it never decreases from one line to the next
/// (hidden lines collapse onto the next visible one).
/// </summary>
public static class GutterLayout
{
    /// <summary>
    /// The last line whose first row starts at or above <paramref name="y"/>. The search widens from
    /// <paramref name="hint"/>, so nearby queries (scrolling) only read lines close to the answer.
    /// </summary>
    public static int LineAt(int lineCount, Func<int, double> top, double y, int hint = 0)
    {
        if (lineCount <= 1) return 0;
        var low = Math.Clamp(hint, 0, lineCount - 1);
        int high;
        if (top(low) <= y)
        {
            var step = 1;
            high = low + step;
            while (high < lineCount && top(high) <= y)
            {
                low = high;
                step *= 2;
                high = low + step;
            }
            high = Math.Min(high, lineCount);
        }
        else
        {
            high = low;
            var step = 1;
            low = high - step;
            while (low > 0 && top(low) > y)
            {
                high = low;
                step *= 2;
                low = high - step;
            }
            if (low <= 0)
            {
                low = 0;
                if (top(0) > y) return 0;
            }
        }
        while (high - low > 1)
        {
            var middle = low + (high - low) / 2;
            if (top(middle) <= y) low = middle;
            else high = middle;
        }
        return low;
    }

    /// <summary>A test for text offsets inside any of the (possibly overlapping) hidden ranges.</summary>
    public static Func<int, bool> HiddenOffsets(IEnumerable<(int Start, int Length)> ranges)
    {
        var merged = new List<(int Start, int End)>();
        foreach (var (start, length) in ranges.Where(range => range.Length > 0).OrderBy(range => range.Start))
        {
            var end = start + length;
            if (merged.Count > 0 && start <= merged[^1].End)
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, end));
            else
                merged.Add((start, end));
        }
        if (merged.Count == 0) return static _ => false;
        return offset =>
        {
            int low = 0, high = merged.Count - 1;
            while (low <= high)
            {
                var middle = low + (high - low) / 2;
                if (offset < merged[middle].Start) high = middle - 1;
                else if (offset >= merged[middle].End) low = middle + 1;
                else return true;
            }
            return false;
        };
    }

    /// <summary>
    /// Labels for the visible lines whose first row is at least partly inside the viewport, in order.
    /// Wrapped continuation rows and hidden lines get no number.
    /// </summary>
    public static IReadOnlyList<GutterLabel> Labels(
        int lineCount,
        Func<int, double> top,
        Func<int, bool> hidden,
        double scrollOffset,
        double viewportHeight,
        double rowHeight,
        int hint = 0,
        int maxLabels = 200)
    {
        var labels = new List<GutterLabel>();
        if (lineCount <= 0 || viewportHeight <= 0) return labels;
        var previous = double.NegativeInfinity;
        for (var line = LineAt(lineCount, top, scrollOffset, hint); line < lineCount && labels.Count < maxLabels; line++)
        {
            if (hidden(line)) continue;
            var y = top(line) - scrollOffset;
            if (y >= viewportHeight) break;
            if (y + rowHeight <= 0 || y <= previous + 0.5) continue;
            labels.Add(new(line, y));
            previous = y;
        }
        return labels;
    }
}
