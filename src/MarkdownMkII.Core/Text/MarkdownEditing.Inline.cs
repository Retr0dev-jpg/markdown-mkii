namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    public static EditResult ToggleWrap(string text, int start, int length, string prefix, string suffix)
    {
        text ??= string.Empty;
        prefix ??= string.Empty;
        suffix ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length);

        if (prefix.Length > 0 && prefix == suffix && prefix.All(c => c == prefix[0]))
        {
            return ToggleRepeatedMarker(text, start, length, prefix[0], prefix.Length);
        }

        if (selected.StartsWith(prefix, StringComparison.Ordinal) &&
            selected.EndsWith(suffix, StringComparison.Ordinal) &&
            selected.Length >= prefix.Length + suffix.Length)
        {
            var inner = selected[prefix.Length..^suffix.Length];
            return Replace(text, start, length, inner, start, inner.Length);
        }

        var before = start >= prefix.Length ? text.Substring(start - prefix.Length, prefix.Length) : string.Empty;
        var afterEnd = start + length;
        var after = afterEnd + suffix.Length <= text.Length
            ? text.Substring(afterEnd, suffix.Length)
            : string.Empty;

        if (before == prefix && after == suffix)
        {
            return Replace(text, start - prefix.Length, length + prefix.Length + suffix.Length, selected, start - prefix.Length, selected.Length);
        }

        var wrapped = prefix + selected + suffix;
        return Replace(text, start, length, wrapped, start + prefix.Length, selected.Length);
    }

    /// <summary>
    /// Toggles <c>*</c>/<c>**</c> or <c>~</c>/<c>~~</c> by the length of the marker run around the text:
    /// a single marker is present on odd runs (1, 3), a double marker on runs of two or more.
    /// </summary>
    private static EditResult ToggleRepeatedMarker(string text, int start, int length, char marker, int size)
    {
        bool Present(int run) => size == 1 ? run % 2 == 1 : run >= size;

        var innerLeft = 0;
        while (innerLeft < length && text[start + innerLeft] == marker) innerLeft++;
        var innerRight = 0;
        while (innerRight < length - innerLeft && text[start + length - 1 - innerRight] == marker) innerRight++;
        if (innerLeft < length && Present(innerLeft) && Present(innerRight))
        {
            var selection = text.Substring(start, length);
            var runs = EmphasisRuns(selection, marker).Where(run => Present(run.Length)).ToList();
            if (runs.Count > 2)
            {
                // The selection starts in one span and ends in another: unwrap every span instead of pairing the ends.
                var unwrapped = new System.Text.StringBuilder(selection);
                for (var i = runs.Count - 1; i >= 0; i--)
                {
                    unwrapped.Remove(runs[i].Start, size);
                }

                return Replace(text, start, length, unwrapped.ToString(), start, unwrapped.Length);
            }

            var inner = text.Substring(start + size, length - 2 * size);
            return Replace(text, start, length, inner, start, inner.Length);
        }

        var outerLeft = 0;
        while (start - outerLeft - 1 >= 0 && text[start - outerLeft - 1] == marker) outerLeft++;
        var outerRight = 0;
        while (start + length + outerRight < text.Length && text[start + length + outerRight] == marker) outerRight++;
        if (Present(outerLeft) && Present(outerRight))
        {
            var selected = text.Substring(start, length);
            return Replace(text, start - size, length + 2 * size, selected, start - size, length);
        }

        var markers = new string(marker, size);
        return Replace(text, start, length, markers + text.Substring(start, length) + markers, start + size, length);
    }

    /// <summary>Runs of <paramref name="marker"/> that can open or close emphasis: not escaped, not in code, not between spaces.</summary>
    private static IEnumerable<(int Start, int Length)> EmphasisRuns(string value, char marker)
    {
        for (var i = 0; i < value.Length;)
        {
            if (value[i] != marker)
            {
                i++;
                continue;
            }

            var end = i;
            while (end < value.Length && value[end] == marker)
            {
                end++;
            }

            var start = i;
            var flanking = end < value.Length && !char.IsWhiteSpace(value[end]) || start > 0 && !char.IsWhiteSpace(value[start - 1]);
            var inCode = InCodeSpan(value, start);
            if (flanking && !inCode && (start == 0 || value[start - 1] != '\\'))
            {
                yield return (start, end - start);
            }

            i = end;
        }
    }

    private static EditResult ToggleDecoration(string text, int start, int length, string marker)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var end = start + length;
        var originalStart = start;
        var originalLength = length;
        while (start < end && char.IsWhiteSpace(text[start])) start++;
        while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
        if (originalLength > 0 && start == end) return new(text, originalStart, originalLength);
        return ToggleWrap(text, start, end - start, marker, marker);
    }

    public static EditResult ToggleBold(string text, int start, int length)
        => ToggleDecoration(text, start, length, "**");

    public static EditResult ToggleItalic(string text, int start, int length)
        => ToggleDecoration(text, start, length, "*");

    public static EditResult ToggleStrikethrough(string text, int start, int length)
        => ToggleDecoration(text, start, length, "~~");

    public static EditResult ToggleInlineCode(string text, int start, int length)
        => ToggleWrap(text, start, length, "`", "`");

    public static EditResult ToggleHighlight(string text, int start, int length)
        => ToggleDecoration(text, start, length, "==");

    public static EditResult ToggleSuperscript(string text, int start, int length)
        => ToggleDecoration(text, start, length, "^");

    public static EditResult ToggleSubscript(string text, int start, int length)
        => ToggleDecoration(text, start, length, "~");

    public static EditResult ToggleInserted(string text, int start, int length)
        => ToggleDecoration(text, start, length, "++");

    public static EditResult InsertMath(string text, int start, int length)
        => ToggleWrap(text, start, length, "$", "$");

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
}
