using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

/// <summary>
/// The text after an edit and the selection to show. A command that computes no selection reports (0, 0), and the
/// editor carries the previous selection through the edit (<see cref="MarkdownEditing.CarrySelection"/>).
/// </summary>
public readonly record struct EditResult(string Text, int SelectionStart, int SelectionLength)
{
    /// <summary>Set when a command put the caret at the very start itself, so that (0, 0) is kept.</summary>
    public bool CaretAtStart { get; init; }
}

/// <summary>UI-independent Markdown text transforms: wrapping, headings, lists, tables, fences.</summary>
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
    /// The result of a command run on the selection (<paramref name="start"/>, <paramref name="length"/>) of
    /// <paramref name="before"/>. A command that computes no selection reports (0, 0), and the previous selection is
    /// then carried through the edit instead of jumping to the start.
    /// </summary>
    public static EditResult CarrySelection(string before, EditResult result, int start, int length)
        => result is { SelectionStart: 0, SelectionLength: 0, CaretAtStart: false } && (start != 0 || length != 0)
            ? MapSelection(before, result.Text, start, length)
            : result;

    /// <summary>A selection the command computed, kept by <see cref="CarrySelection"/> even at (0, 0).</summary>
    private static EditResult Selected(string text, int start, int length)
        => new(text, start, length) { CaretAtStart = start == 0 && length == 0 };

    /// <summary>
    /// Carries a selection from <paramref name="before"/> into <paramref name="after"/>: it keeps its place
    /// when the change is elsewhere and shifts after it. Inside the changed span, which may hold several separate
    /// edits, each end keeps its line and moves with the text around it, collapsing to the start of an edit it falls in.
    /// </summary>
    public static EditResult MapSelection(string before, string after, int start, int length)
    {
        before ??= string.Empty;
        after ??= string.Empty;
        (start, length) = Clamp(before, start, length);
        var (prefix, suffix) = CommonEnds(before, after);
        if (start + length <= prefix) return new EditResult(after, start, length);
        var delta = after.Length - before.Length;
        if (start >= before.Length - suffix) return new EditResult(after, start + delta, length);

        var beforeLines = new LineMap(before);
        var afterLines = new LineMap(after);
        var partner = AlignLines(beforeLines, afterLines);
        int Map(int offset)
        {
            var line = beforeLines.LineOfOffset(offset);
            var oldText = beforeLines.LineText(line);
            var newText = afterLines.LineText(partner[line]);
            var lineStart = afterLines.OffsetOfLine(partner[line]);
            var column = Math.Min(offset - beforeLines.OffsetOfLine(line), oldText.Length);
            var (same, tail) = CommonEnds(oldText, newText);
            return lineStart + (column <= same ? column : column >= oldText.Length - tail ? column + newText.Length - oldText.Length : same);
        }

        var newStart = Map(start);
        return new EditResult(after, newStart, length == 0 ? 0 : Math.Max(0, Map(start + length) - newStart));
    }

    /// <summary>Lengths of the common prefix and suffix, never splitting a surrogate pair or a CRLF.</summary>
    private static (int Prefix, int Suffix) CommonEnds(string before, string after)
    {
        static bool Splits(string text, int index) => index > 0 && index < text.Length &&
            (char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]) || text[index] == '\n' && text[index - 1] == '\r');

        var limit = Math.Min(before.Length, after.Length);
        var prefix = 0;
        while (prefix < limit && before[prefix] == after[prefix]) prefix++;
        if (Splits(before, prefix) || Splits(after, prefix)) prefix--;
        var suffix = 0;
        while (suffix < limit - prefix && before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        if (suffix > 0 && (Splits(before, before.Length - suffix) || Splits(after, after.Length - suffix))) suffix--;
        return (prefix, suffix);
    }

    /// <summary>
    /// The line of <paramref name="after"/> that corresponds to each line of <paramref name="before"/>. With the same
    /// line count lines correspond one to one; otherwise lines found exactly once in both texts anchor the alignment
    /// and the lines between anchors keep their distance from the previous one.
    /// </summary>
    private static int[] AlignLines(LineMap before, LineMap after)
    {
        var partner = new int[before.LineCount];
        if (before.LineCount == after.LineCount)
        {
            for (var i = 0; i < partner.Length; i++) partner[i] = i;
            return partner;
        }

        var counts = new Dictionary<string, (int Before, int After, int AfterLine)>(StringComparer.Ordinal);
        for (var i = 0; i < before.LineCount; i++)
        {
            var key = before.LineText(i);
            counts[key] = counts.TryGetValue(key, out var count) ? count with { Before = count.Before + 1 } : (1, 0, -1);
        }

        for (var j = 0; j < after.LineCount; j++)
        {
            if (counts.TryGetValue(after.LineText(j), out var count))
            {
                counts[after.LineText(j)] = count with { After = count.After + 1, AfterLine = j };
            }
        }

        var anchors = new List<(int Before, int After)>();
        for (var i = 0; i < before.LineCount; i++)
        {
            if (counts[before.LineText(i)] is { Before: 1, After: 1, AfterLine: var j } && (anchors.Count == 0 || j > anchors[^1].After))
            {
                anchors.Add((i, j));
            }
        }

        var next = 0;
        var previous = (Before: -1, After: -1);
        for (var i = 0; i < partner.Length; i++)
        {
            if (next < anchors.Count && anchors[next].Before == i)
            {
                previous = anchors[next++];
                partner[i] = previous.After;
                continue;
            }

            var upper = next < anchors.Count ? anchors[next].After - 1 : after.LineCount - 1;
            partner[i] = Math.Max(0, Math.Min(previous.After + i - previous.Before, upper));
        }

        return partner;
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

    public static EditResult ToggleHeading(string text, int start, int length, int level)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var protectedLines = ProtectedLines(text, map);
        level = Math.Clamp(level, 0, 6);
        var content = NonBlankLines(map, first, last, protectedLines);
        if (level > 0 && content.Count > 0 && content.All(line => HeadingLevel(line) == level))
        {
            level = 0;
        }

        var prefix = level == 0 ? string.Empty : new string('#', level) + " ";
        var hasText = NonBlankLines(map, first, last).Count > 0;
        return TransformLines(text, first, last,
            (index, line) => protectedLines[index] || KeepBlank(line, hasText) ? line : prefix + StripHeading(line), start, length);
    }

    /// <summary>The non-blank selected lines, leaving out code, front matter and HTML when <paramref name="protectedLines"/> is given.</summary>
    private static List<string> NonBlankLines(LineMap map, int first, int last, bool[]? protectedLines = null)
        => Enumerable.Range(first, last - first + 1).Where(line => protectedLines is null || !protectedLines[line])
            .Select(map.LineText).Where(line => line.Trim().Length > 0).ToList();

    /// <summary>
    /// Blank lines inside a selection stay blank; a caret on an empty line, or a selection of blank lines only, still
    /// gets the marker. Code and other protected lines count as text of the selection here.
    /// </summary>
    private static bool KeepBlank(string line, bool selectionHasText) => selectionHasText && line.Trim().Length == 0;

    public static EditResult CycleHeading(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var current = HeadingLevel(map.LineText(line));
        var next = current >= 6 ? 0 : current + 1;
        return ToggleHeading(text, start, length, next);
    }

    public static EditResult ShiftHeadingLevel(string text, int start, int length, int delta)
    {
        text ??= string.Empty;
        if (delta == 0 || text.Length == 0)
        {
            return new EditResult(text, start, length);
        }

        var map = new LineMap(text);
        var (firstLine, lastLine) = SelectedLines(map, start, length);
        return TransformTextLines(text, firstLine, lastLine, lineText =>
        {
            var level = HeadingLevel(lineText);
            if (level is < 1 or > 6)
            {
                return lineText;
            }

            var next = Math.Clamp(level + delta, 1, 6);
            if (next == level)
            {
                return lineText;
            }

            var indent = lineText.Length - lineText.TrimStart().Length;
            return lineText[..indent] + new string('#', next) + " " + StripHeading(lineText).TrimStart();
        }, start, length);
    }

    public static (string? OldTitle, EditResult Result)? RenameHeading(string text, int start, string newTitle)
    {
        text ??= string.Empty;
        newTitle = (newTitle ?? string.Empty).Trim();
        if (newTitle.Length == 0)
        {
            return null;
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var raw = map.LineText(line);
        var level = HeadingLevel(raw);
        if (level is < 1 or > 6 || ProtectedLines(text, map)[line])
        {
            return null;
        }

        // A trailing block ID and a closing hash sequence are not part of the title, and the renamed heading keeps them.
        var oldTitle = raw.TrimStart()[level..].Trim();
        var suffix = string.Empty;
        if (BlockIdSuffix().Match(oldTitle) is { Success: true } id)
        {
            suffix = " ^" + id.Groups[1].Value;
            oldTitle = oldTitle[..id.Index].TrimEnd();
        }

        var closing = oldTitle.Length;
        while (closing > 0 && oldTitle[closing - 1] == '#')
        {
            closing--;
        }

        if (closing < oldTitle.Length && (closing == 0 || oldTitle[closing - 1] is ' ' or '\t'))
        {
            suffix = " " + oldTitle[closing..] + suffix;
            oldTitle = oldTitle[..closing].TrimEnd();
        }

        if (oldTitle.Length == 0 || string.Equals(oldTitle, newTitle, StringComparison.Ordinal))
        {
            return null;
        }

        var hashes = new string('#', level);
        var replacement = hashes + " " + newTitle + suffix;
        var span = map.LineSpan(line);
        var contentLength = map.LineText(line).Length;
        var next = text[..span.Start] + replacement + text[(span.Start + contentLength)..];
        next = WikiLinks.RewriteHeading(next, string.Empty, oldTitle, newTitle);
        return (oldTitle, new EditResult(next, span.Start, replacement.Length));
    }

    /// <summary>ATX heading level; CommonMark allows up to three spaces of indentation.</summary>
    public static int HeadingLevel(string line)
    {
        line ??= string.Empty;
        var indent = 0;
        while (indent < 3 && indent < line.Length && line[indent] == ' ')
        {
            indent++;
        }

        var i = indent;
        while (i < line.Length && line[i] == '#')
        {
            i++;
        }

        var hashes = i - indent;
        if (hashes > 0 && hashes <= 6 && (i == line.Length || line[i] == ' '))
        {
            return hashes;
        }

        return 0;
    }

    public static EditResult ToggleList(string text, int start, int length, bool ordered)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var protectedLines = ProtectedLines(text, map);
        var content = NonBlankLines(map, first, last, protectedLines);
        var allListed = content.Count > 0 && content.All(line => IsListLine(line, ordered));
        var hasText = NonBlankLines(map, first, last).Count > 0;
        var nesting = new ListNesting();
        return TransformLines(text, first, ProtectedBlockEnd(protectedLines, last), (index, line) =>
        {
            if (protectedLines[index]) return allListed ? line : nesting.Shift(line);
            if (KeepBlank(line, hasText)) return line;
            return allListed ? StripList(line) : nesting.Mark(line, number => ordered ? $"{number}. " : "- ");
        }, start, length);
    }

    /// <summary>The last line of the code or other protected block that <paramref name="last"/> falls in.</summary>
    private static int ProtectedBlockEnd(bool[] protectedLines, int last)
    {
        while (last + 1 < protectedLines.Length && protectedLines[last] && protectedLines[last + 1])
        {
            last++;
        }

        return last;
    }

    /// <summary>
    /// Adds list markers after each line's indentation, keeping nesting: a line indented deeper than the previous
    /// item is its child, moved to that item's content column when the new marker is wider, and numbering restarts
    /// at every level.
    /// </summary>
    private sealed class ListNesting
    {
        private readonly List<(int Indent, string NewIndent, int Next, int Content, int OldContent)> levels = [];

        /// <param name="contentWidth">Columns of the marker that belong to the list syntax, when not all of them do.</param>
        public string Mark(string line, Func<int, string> marker, int? contentWidth = null)
        {
            var stripped = StripList(line);
            var indent = stripped.Length - stripped.TrimStart().Length;
            while (levels.Count > 0 && levels[^1].Indent > indent)
            {
                levels.RemoveAt(levels.Count - 1);
            }

            string newIndent;
            var number = 1;
            if (levels.Count > 0 && levels[^1].Indent == indent)
            {
                (_, newIndent, number, _, _) = levels[^1];
                levels.RemoveAt(levels.Count - 1);
            }
            else
            {
                newIndent = levels.Count > 0 && indent < levels[^1].Content ? new string(' ', levels[^1].Content) : stripped[..indent];
            }

            var text = marker(number);
            // Only a line that already was an item can hold nested blocks, which start at its content column.
            var oldContent = TryListPrefix(line, out var oldIndent, out var oldMarker, out _, out _)
                ? IndentWidth(oldIndent) + (oldMarker.Contains('[') ? 2 : oldMarker.Length)
                : int.MaxValue;
            levels.Add((indent, newIndent, number + 1, newIndent.Length + (contentWidth ?? text.Length), oldContent));
            return newIndent + text + stripped[indent..];
        }

        /// <summary>
        /// Moves a line that gets no marker, such as code nested in an item, as far as the content column of that item
        /// moved, so the block stays inside it.
        /// </summary>
        public string Shift(string line)
        {
            if (line.Trim().Length == 0)
            {
                return line;
            }

            var indent = IndentWidth(line);
            for (var i = levels.Count - 1; i >= 0; i--)
            {
                if (indent < levels[i].OldContent)
                {
                    continue;
                }

                var delta = levels[i].Content - levels[i].OldContent;
                return delta >= 0 ? new string(' ', delta) + line
                    : line.StartsWith(new string(' ', -delta), StringComparison.Ordinal) ? line[-delta..] : line;
            }

            return line;
        }
    }

    public static EditResult ToggleQuote(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (firstLine, lastLine) = SelectedLines(map, start, length);
        // A quote may contain code, but only whole blocks: a selection that starts or ends inside one is left alone.
        var protectedLines = ProtectedLines(text, map);
        if (firstLine > 0 && protectedLines[firstLine] && protectedLines[firstLine - 1] ||
            lastLine + 1 < map.LineCount && protectedLines[lastLine] && protectedLines[lastLine + 1])
        {
            return new EditResult(text, start, length);
        }

        // Blank lines inside a quote may be a bare ">" or nothing at all.
        var content = NonBlankLines(map, firstLine, lastLine);
        var allQuoted = content.Count > 0 && content.All(line => line.TrimStart(' ').StartsWith('>'));
        return TransformLines(text, firstLine, lastLine, lineText =>
        {
            if (!allQuoted)
            {
                return "> " + lineText;
            }

            var indent = lineText.Length - lineText.TrimStart(' ').Length;
            if (indent == lineText.Length)
            {
                return lineText;
            }

            var rest = lineText[(indent + 1)..];
            return lineText[..indent] + (rest.StartsWith(' ') ? rest[1..] : rest);
        }, start, length);
    }

    public static EditResult NestQuote(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (firstLine, lastLine) = SelectedLines(map, start, length);
        return TransformLines(text, firstLine, lastLine, static line => "> " + line, start, length);
    }

    public static EditResult UnnestQuote(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (firstLine, lastLine) = SelectedLines(map, start, length);
        // Code outside quotes keeps a leading '>' as text; inside the quote being unnested it loses the marker too.
        var protectedLines = ProtectedLines(text, map, quoted: false);
        return TransformLines(text, firstLine, lastLine, (index, line) =>
        {
            if (protectedLines[index])
            {
                return line;
            }

            var indentEnd = 0;
            while (indentEnd < line.Length && (line[indentEnd] == ' ' || line[indentEnd] == '\t'))
            {
                indentEnd++;
            }

            var rest = line[indentEnd..];
            if (rest.StartsWith("> ", StringComparison.Ordinal))
            {
                return line[..indentEnd] + rest[2..];
            }

            if (rest.StartsWith('>'))
            {
                return line[..indentEnd] + rest[1..];
            }

            return line;
        }, start, length);
    }

    public static EditResult ToggleTaskItem(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (firstLine, lastLine) = SelectedLines(map, start, length);
        var protectedLines = ProtectedLines(text, map);
        var content = NonBlankLines(map, firstLine, lastLine, protectedLines);
        var allTasks = content.Count > 0 && content.All(IsTaskLine);
        var hasText = NonBlankLines(map, firstLine, lastLine).Count > 0;
        var nesting = new ListNesting();
        return TransformLines(text, firstLine, ProtectedBlockEnd(protectedLines, lastLine), (index, lineText) =>
        {
            if (protectedLines[index])
            {
                return allTasks ? lineText : nesting.Shift(lineText);
            }

            if (KeepBlank(lineText, hasText))
            {
                return lineText;
            }

            if (allTasks)
            {
                return StripList(lineText);
            }

            // The checkbox is part of the item content: children stay two columns in.
            return nesting.Mark(lineText, _ => "- [ ] ", 2);
        }, start, length);
    }

    public static EditResult SetTasksChecked(string text, int start, int length, bool isChecked)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        return TransformTextLines(text, first, last, line => SetTaskMarker(line, isChecked), start, length);
    }

    /// <summary>A task item, also quoted or ordered: group 1 is everything before the checkbox, group 2 its state.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^((?>[ \t]*)(?:>(?>[ \t]?))*(?>[ \t]*)(?:[-*+]|[0-9]{1,9}[.)])[ \t]+)\[([ xX])\](?=[ \t]|$)",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TaskMarker();

    private static string SetTaskMarker(string line, bool isChecked)
        => TaskMarker().Replace(line, match => match.Groups[1].Value + (isChecked ? "[x]" : "[ ]"), 1);

    public static EditResult SetTaskChecked(string text, int sourceLine, bool isChecked)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        if (sourceLine < 0 || sourceLine >= map.LineCount)
        {
            return new EditResult(text, 0, 0);
        }

        var line = map.LineText(sourceLine);
        var span = map.LineSpan(sourceLine);
        var updated = ProtectedLines(text, map)[sourceLine] ? line : SetTaskMarker(line, isChecked);

        if (updated == line)
        {
            return new EditResult(text, span.Start, 0);
        }

        var newText = text[..span.Start] + updated + text[(span.Start + line.Length)..];
        return new EditResult(newText, span.Start, 0);
    }

    public static EditResult? ToggleTaskAtCaret(string text, int caret)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        var map = new LineMap(text);
        var line = map.LineOfOffset(caret);
        var lineText = map.LineText(line);
        var match = TaskMarker().Match(lineText);
        if (!match.Success || ProtectedLines(text, map)[line])
        {
            return null;
        }

        // The checkbox keeps its length, so the caret stays where it was.
        var lineStart = map.OffsetOfLine(line);
        var updated = SetTaskMarker(lineText, match.Groups[2].Value == " ");
        return new EditResult(text[..lineStart] + updated + text[(lineStart + lineText.Length)..], caret, 0);
    }

    public static EditResult DeleteLines(string text, int start, int length)
    {
        text ??= string.Empty;
        if (text.Length == 0)
        {
            return new EditResult(text, 0, 0);
        }

        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var spanStart = map.OffsetOfLine(first);
        var spanEnd = last + 1 < map.LineCount ? map.OffsetOfLine(last + 1) : text.Length;
        var rebuilt = text[..spanStart] + text[spanEnd..];
        var caret = Math.Min(spanStart, rebuilt.Length);
        return Selected(rebuilt, caret, 0);
    }

    public static (int Start, int Length) LineSelection(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var selStart = map.OffsetOfLine(first);
        var selEnd = last + 1 < map.LineCount ? map.OffsetOfLine(last + 1) : text.Length;
        return (selStart, Math.Max(0, selEnd - selStart));
    }

    public static EditResult InsertMath(string text, int start, int length)
        => ToggleWrap(text, start, length, "$", "$");

    public static EditResult InsertMathBlock(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var body = length > 0 ? text.Substring(start, length).Trim('\r', '\n') : string.Empty;
        return InsertFencedBlock(text, start, length, "$$", "$$", body);
    }

    public static EditResult TitleCase(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        if (length == 0)
        {
            var (wordStart, wordLength) = CurrentWord(text, start);
            start = wordStart;
            length = wordLength;
        }

        if (length == 0)
        {
            return new EditResult(text, start, 0);
        }

        var selected = text.Substring(start, length);
        var updated = CaseOutsideCode(selected, ToTitleCase);
        return Replace(text, start, length, updated, start, updated.Length);
    }

    public static EditResult SentenceCase(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        if (length == 0)
        {
            var (wordStart, wordLength) = CurrentWord(text, start);
            start = wordStart;
            length = wordLength;
        }

        if (length == 0)
        {
            return new EditResult(text, start, 0);
        }

        var selected = text.Substring(start, length);
        var updated = CaseOutsideCode(selected, ToSentenceCase);
        return Replace(text, start, length, updated, start, updated.Length);
    }

    /// <summary>
    /// Applies a length-preserving case transform everywhere except inline code, URLs, autolinks and
    /// link destinations, which are masked with inert characters and restored afterwards.
    /// </summary>
    internal static string CaseOutsideCode(string value, Func<string, string> transform)
    {
        System.Text.RegularExpressions.MatchCollection matches;
        try
        {
            matches = System.Text.RegularExpressions.Regex.Matches(value, @"(`+).*?\1|https?://\S+|<[^<>\s]+>|\]\([^)\s]*\)",
                System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(100));
            _ = matches.Count;
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return transform(value);
        }

        var masked = value.ToCharArray();
        foreach (System.Text.RegularExpressions.Match match in matches)
            Array.Fill(masked, '\u0001', match.Index, match.Length);
        var result = transform(new string(masked)).ToCharArray();
        if (result.Length != value.Length)
            return transform(value);
        foreach (System.Text.RegularExpressions.Match match in matches)
            value.CopyTo(match.Index, result, match.Index, match.Length);
        return new string(result);
    }

    private static string ToSentenceCase(string value)
    {
        var chars = value.ToCharArray();
        var capitalize = true;
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = capitalize ? char.ToUpperInvariant(chars[i]) : char.ToLowerInvariant(chars[i]);
                capitalize = false;
            }
            else if (chars[i] is '.' or '!' or '?')
            {
                capitalize = true;
            }
        }

        return new string(chars);
    }

    private static string ToTitleCase(string value)
    {
        var chars = value.ToCharArray();
        var newWord = true;
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = newWord ? char.ToUpperInvariant(chars[i]) : char.ToLowerInvariant(chars[i]);
                newWord = false;
            }
            else if (char.IsWhiteSpace(chars[i]) || chars[i] is '-' or '_' or '/')
            {
                newWord = true;
            }
        }

        return new string(chars);
    }

    /// <param name="title">Optional link title, written in quotes after the URL.</param>
    /// <param name="label">Link text used when nothing is selected; without it the URL's host is used.</param>
    public static EditResult InsertLink(string text, int start, int length, string url, string? title = null, string? label = null)
    {
        text ??= string.Empty;
        url ??= "https://";
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length);
        // A selection is Markdown already and keeps balanced brackets; other text is escaped so it cannot end the label.
        var linkText = length > 0 && HasBalancedBrackets(selected) ? selected
            : EscapeLinkText(length > 0 ? selected : string.IsNullOrEmpty(label) ? SuggestLinkLabel(url) : label);
        var titlePart = string.IsNullOrWhiteSpace(title)
            ? string.Empty
            : " \"" + title.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        var inserted = $"[{linkText}]({url}{titlePart})";
        return Replace(text, start, length, inserted, start + 1, linkText.Length);
    }

    private static string EscapeLinkText(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length + 4);
        foreach (var ch in value)
        {
            if (ch is '\\' or '[' or ']')
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static bool HasBalancedBrackets(string value)
    {
        var depth = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\')
            {
                // A final backslash would escape the closing bracket of the label.
                if (++i == value.Length) return false;
            }
            else if (value[i] == '[')
            {
                depth++;
            }
            else if (value[i] == ']' && --depth < 0)
            {
                return false;
            }
        }

        return depth == 0;
    }

    private static string SuggestLinkLabel(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return "link";
        }

        if (uri.Scheme != Uri.UriSchemeMailto)
        {
            return uri.Host;
        }

        // The host of a mailto URL is only the mail domain: show the whole address.
        var address = url[(url.IndexOf(':') + 1)..];
        var query = address.IndexOf('?');
        return Uri.UnescapeDataString(query < 0 ? address : address[..query]);
    }

    public static bool LooksLikeWebUrl(string value)
    {
        value = (value ?? string.Empty).Trim();
        // Uri escapes spaces and line breaks after the host instead of rejecting them, so text around a URL would pass.
        if (value.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return false;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               uri.Host.Length > 0 &&
               (uri.Scheme == Uri.UriSchemeHttp ||
                uri.Scheme == Uri.UriSchemeHttps ||
                uri.Scheme == Uri.UriSchemeMailto);
    }

    public static EditResult InsertImage(string text, int start, int length, string path, string? alt = null)
    {
        text ??= string.Empty;
        path ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length);
        // As in InsertLink: a given alt text (often a file name) is escaped, a selection only when its brackets do not balance.
        var label = alt is null && length > 0 && HasBalancedBrackets(selected)
            ? selected
            : EscapeLinkText(alt ?? (length > 0 ? selected : "image"));
        var inserted = $"![{label}]({path})";
        return Replace(text, start, length, inserted, start, inserted.Length);
    }

    public static EditResult InsertText(string text, int start, int length, string insertion)
    {
        text ??= string.Empty;
        insertion ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        return Replace(text, start, length, insertion, start + insertion.Length, 0);
    }

    public static EditResult Unindent(string text, int start, int length, int tabSize)
    {
        text ??= string.Empty;
        tabSize = Math.Clamp(tabSize, 2, 8);
        var map = new LineMap(text);
        var (firstLine, lastLine) = SelectedLines(map, start, length);
        return TransformLines(text, firstLine, lastLine, line => StripIndent(line, tabSize), start, length);
    }

    public static EditResult Indent(string text, int start, int length, int tabSize)
    {
        text ??= string.Empty;
        tabSize = Math.Clamp(tabSize, 2, 8);
        var pad = new string(' ', tabSize);
        var map = new LineMap(text);
        var (firstLine, lastLine) = SelectedLines(map, start, length);
        return TransformLines(text, firstLine, lastLine, line => pad + line, start, length);
    }

    private static string StripIndent(string line, int tabSize)
    {
        if (line.StartsWith('\t'))
        {
            return line[1..];
        }

        var removed = 0;
        while (removed < line.Length && removed < tabSize && line[removed] == ' ')
        {
            removed++;
        }

        return removed == 0 ? line : line[removed..];
    }

    public static EditResult InsertCodeFence(string text, int start, int length, string? language = "csharp")
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length);
        language ??= string.Empty;
        var body = selected.Length == 0 ? string.Empty : selected.Trim('\r', '\n');
        var marker = FenceMarker(body);
        return InsertFencedBlock(text, start, length, marker + language, marker, body);
    }

    /// <summary>A backtick fence longer than any backtick run in <paramref name="body"/>.</summary>
    private static string FenceMarker(string body)
    {
        var longest = 0;
        var run = 0;
        foreach (var ch in body)
        {
            run = ch == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return new string('`', Math.Max(3, longest + 1));
    }

    private static EditResult InsertFencedBlock(string text, int start, int length, string opening, string closing, string body)
    {
        var newline = PreferredNewline(text);
        var before = start > 0 && text[start - 1] is not ('\r' or '\n') ? newline : string.Empty;
        var after = start + length < text.Length && text[start + length] is not ('\r' or '\n') ? newline : string.Empty;
        var block = before + opening + newline + body + newline + closing + after;
        return Replace(text, start, length, block, start + before.Length + opening.Length + newline.Length, body.Length);
    }

    public static EditResult InsertTable(string text, int caret, int rows, int columns)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        rows = Math.Clamp(rows, 1, 20);
        columns = Math.Clamp(columns, 1, 12);

        var header = string.Join(" | ", Enumerable.Range(1, columns).Select(i => $"Col{i}"));
        var separator = string.Join(" | ", Enumerable.Repeat("---", columns));
        var body = string.Join(
            "\n",
            Enumerable.Range(0, rows).Select(_ => string.Join(" | ", Enumerable.Repeat(" ", columns))));
        var table = $"| {header} |\n| {separator} |\n" +
                    string.Join("\n", body.Split('\n').Select(r => $"|{r}|"));

        if (caret > 0 && text[caret - 1] != '\n')
        {
            table = "\n" + table;
        }

        table += "\n";
        var result = text.Insert(caret, table);
        return new EditResult(result, caret + table.Length, 0);
    }

    public static EditResult InsertTableOfContents(string text, int caret, string heading)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        heading = string.IsNullOrWhiteSpace(heading) ? "TOC" : heading.Trim();
        // An earlier table of contents is not part of the outline; indentation counts from the shallowest heading, so
        // a note of ### headings does not start with an indented code block.
        var outline = TocExtractor.Extract(text).Where(node => !string.Equals(node.Title, heading, StringComparison.OrdinalIgnoreCase)).ToList();
        var minLevel = outline.Count == 0 ? 1 : outline.Min(node => node.Level);
        var lines = outline.Select(node =>
        {
            var indent = new string(' ', (node.Level - minLevel) * 2);
            return $"{indent}- [{node.Title}](#{node.Id})";
        });
        var body = outline.Count == 0
            ? $"## {heading}\n\n"
            : $"## {heading}\n\n" + string.Join('\n', lines) + "\n";
        if (caret > 0 && text[caret - 1] != '\n')
        {
            body = "\n" + body;
        }

        if (caret < text.Length && text[caret] != '\n')
        {
            body += "\n";
        }

        var rebuilt = text.Insert(caret, body);
        return new EditResult(rebuilt, caret + body.Length, 0);
    }

    public static EditResult InsertHorizontalRule(string text, int caret)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        var newline = PreferredNewline(text);
        var map = new LineMap(text);
        var line = map.LineOfOffset(caret);
        string inserted;
        if (caret == 0)
        {
            // "---" on the first line would open a front matter block with any later "---" line.
            inserted = "***" + newline;
        }
        else
        {
            // Directly under a paragraph line "---" is a setext heading underline, so a blank line goes first.
            var before = caret > map.OffsetOfLine(line) ? newline + newline
                : map.LineText(line - 1).Trim().Length > 0 ? newline : string.Empty;
            inserted = before + "---" + newline;
        }

        return new EditResult(text.Insert(caret, inserted), caret + inserted.Length, 0);
    }

    public static EditResult InsertDefinitionList(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var term = length == 0 ? "Term" : text.Substring(start, length).Trim();
        if (string.IsNullOrWhiteSpace(term))
        {
            term = "Term";
        }

        var block = $"{term}\n: Definition";
        if (start > 0 && text[start - 1] != '\n')
        {
            block = "\n" + block;
        }

        if (start + length < text.Length && text[start + length] != '\n')
        {
            block += "\n";
        }

        var caret = start + block.LastIndexOf("Definition", StringComparison.Ordinal);
        return Replace(text, start, length, block, Math.Max(start, caret), "Definition".Length);
    }

    public static EditResult MoveLines(string text, int start, int length, int direction)
    {
        text ??= string.Empty;
        if (text.Length == 0 || direction == 0)
        {
            return new EditResult(text, start, length);
        }

        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        // After a final newline LineMap reports one more, empty line: it is not content to move.
        var lastLine = text[^1] is '\r' or '\n' ? map.LineCount - 2 : map.LineCount - 1;
        if (first > lastLine)
        {
            return new EditResult(text, start, length);
        }

        last = Math.Min(last, lastLine);
        if (direction < 0 ? first == 0 : last >= lastLine)
        {
            return new EditResult(text, start, length);
        }

        // The block swaps with the neighbouring line; each position keeps its line ending.
        var lines = Lines(map);
        var moved = direction < 0
            ? lines.Skip(first).Take(last - first + 1).Append(lines[first - 1]).ToList()
            : lines.Skip(first).Take(last - first + 1).Prepend(lines[last + 1]).ToList();
        var (rebuilt, _, _) = direction < 0
            ? SpliceLines(text, map, first - 1, last, moved)
            : SpliceLines(text, map, first, last + 1, moved);
        var shift = direction < 0 ? -1 : 1;
        var rebuiltMap = new LineMap(rebuilt);
        int Moved(int offset)
        {
            var line = map.LineOfOffset(offset);
            return rebuiltMap.OffsetOfLine(line + shift) + offset - map.OffsetOfLine(line);
        }

        (start, length) = Clamp(text, start, length);
        var newStart = Moved(start);
        return Selected(rebuilt, newStart, length == 0 ? 0 : Moved(start + length) - newStart);
    }

    /// <summary>
    /// Wraps a selection with any pairable character. Without a selection only brackets and backticks
    /// are paired, and only at a word boundary, so apostrophes and emphasis markers type normally.
    /// </summary>
    public static EditResult? TryAutoPair(string text, int start, int length, char typed)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var next = start < text.Length ? text[start] : '\0';
        if (length == 0 && typed is ')' or ']' or '}' && next == typed)
            return new EditResult(text, start + 1, 0);

        var closing = PairCloser(typed);
        if (closing is null)
            return null;
        if (length > 0)
        {
            var selected = text.Substring(start, length);
            var wrapped = typed + selected + closing;
            return Replace(text, start, length, wrapped, start + 1, selected.Length);
        }

        if (typed is not ('(' or '[' or '{' or '`'))
            return null;
        if (typed == '`' && next == '`')
            return new EditResult(text, start + 1, 0);
        var previous = start > 0 ? text[start - 1] : '\0';
        var boundaryAfter = next is '\0' or ')' or ']' or '}' or ',' or '.' or ';' or ':' || char.IsWhiteSpace(next);
        var boundaryBefore = typed != '`' || previous is '\0' or '(' or '[' or '{' || char.IsWhiteSpace(previous);
        if (!boundaryAfter || !boundaryBefore)
            return null;
        return Replace(text, start, 0, typed.ToString() + closing, start + 1, 0);
    }

    public static bool IsAutoPairKey(char typed) => typed is ')' or ']' or '}' || PairCloser(typed) is not null;

    public static char? PairCloser(char opening) => opening switch
    {
        '(' => ')',
        '[' => ']',
        '{' => '}',
        '"' => '"',
        '\'' => '\'',
        '`' => '`',
        '*' => '*',
        '_' => '_',
        '~' => '~',
        '$' => '$',
        _ => null
    };

    public static EditResult InsertTimestamp(string text, int start, int length, DateTimeOffset now)
        => InsertText(text, start, length, now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture));

    public static EditResult? ContinueBlockOnEnter(string text, int caret)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        var map = new LineMap(text);
        var line = map.LineOfOffset(caret);
        var lineText = map.LineText(line);
        var span = map.LineSpan(line);
        if (caret < span.Start + lineText.Length)
        {
            return null;
        }

        if (MarkdownFence.QuoteDepths(map)[line] is >= 0 and var depth)
        {
            // Code continues with the markers of its quotes alone: a line without them would end the quote and the code.
            var markers = lineText[..QuotePrefixLength(lineText, depth)];
            if (markers.Length == 0)
            {
                return null;
            }

            var codeInsert = PreferredNewline(text) + markers;
            return Replace(text, caret, 0, codeInsert, caret + codeInsert.Length, 0);
        }

        // A quote prefix is every '>' marker with its indentation; a list inside the quote continues after it.
        var quote = QuotePrefixLength(lineText);
        var prefix = lineText[..quote];
        if (!TryListPrefix(lineText[quote..], out var indent, out var marker, out var rest, out var orderedNumber))
        {
            if (quote == 0)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(lineText[quote..]))
            {
                // An empty innermost level ends only that level.
                var outer = prefix[..prefix.TrimEnd().LastIndexOf('>')];
                return Replace(text, span.Start, lineText.Length, outer, span.Start + outer.Length, 0);
            }

            var quoteInsert = PreferredNewline(text) + prefix;
            return Replace(text, caret, 0, quoteInsert, caret + quoteInsert.Length, 0);
        }

        if (string.IsNullOrWhiteSpace(rest))
        {
            return Replace(text, span.Start, lineText.Length, prefix + indent, span.Start + prefix.Length + indent.Length, 0);
        }

        var nextMarker = orderedNumber is { } number ? $"{number + 1}{marker[^2]} " :
            marker.Contains('[') ? marker[..3] + " ] " : marker;
        var insertion = PreferredNewline(text) + prefix + indent + nextMarker;
        return Replace(text, caret, 0, insertion, caret + insertion.Length, 0);
    }

    /// <summary>
    /// Length of the leading <c>&gt;</c> markers of a quote line, at most <paramref name="max"/> of them, with their
    /// indentation and optional space.
    /// </summary>
    private static int QuotePrefixLength(string line, int max = int.MaxValue)
    {
        var i = 0;
        while (i < line.Length && line[i] is ' ' or '\t')
        {
            i++;
        }

        var end = 0;
        for (var markers = 0; markers < max && i < line.Length && line[i] == '>'; markers++)
        {
            i++;
            if (i < line.Length && line[i] is ' ' or '\t')
            {
                i++;
            }

            end = i;
            while (i < line.Length && line[i] == ' ')
            {
                i++;
            }
        }

        return end;
    }

    public static EditResult ToggleHtmlComment(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        if (length > 0)
        {
            var selected = text.Substring(start, length);
            var comment = selected.TrimEnd();
            if (IsHtmlComment(comment))
            {
                var inner = UnwrapHtmlComment(comment) + selected[comment.Length..];
                return Replace(text, start, length, inner, start, inner.Length);
            }

            var wrapped = "<!-- " + selected + " -->";
            return Replace(text, start, length, wrapped, start, wrapped.Length);
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(start);
        var lineText = map.LineText(line);
        var span = map.LineSpan(line);
        if (IsHtmlComment(lineText.Trim()))
        {
            var indent = lineText[..(lineText.Length - lineText.TrimStart().Length)];
            var unwrapped = indent + UnwrapHtmlComment(lineText.Trim());
            return Replace(text, span.Start, lineText.Length, unwrapped, span.Start, unwrapped.Length);
        }

        var commented = "<!-- " + lineText + " -->";
        return Replace(text, span.Start, lineText.Length, commented, span.Start, commented.Length);
    }

    public static EditResult SortSelectedLines(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var slice = Lines(map).Skip(first).Take(last - first + 1).OrderBy(line => line, StringComparer.OrdinalIgnoreCase).ToList();
        var (rebuilt, blockStart, blockLength) = SpliceLines(text, map, first, last, slice);
        return new EditResult(rebuilt, blockStart, blockLength);
    }

    public static EditResult ReverseSelectedLines(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        if (first >= last)
        {
            return new EditResult(text, start, length);
        }

        var slice = Lines(map).Skip(first).Take(last - first + 1).Reverse().ToList();
        var (rebuilt, blockStart, blockLength) = SpliceLines(text, map, first, last, slice);
        return new EditResult(rebuilt, blockStart, blockLength);
    }

    private static (int Start, int Length) CurrentWord(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var start = caret;
        while (start > 0 && IsWordChar(text[start - 1]))
        {
            start--;
        }

        var end = caret;
        while (end < text.Length && IsWordChar(text[end]))
        {
            end++;
        }

        return (start, end - start);
    }

    private static bool IsWordChar(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '\'';

    private static bool IsHtmlComment(string value)
        => value.Length >= 7 && value.StartsWith("<!--", StringComparison.Ordinal) && value.EndsWith("-->", StringComparison.Ordinal);

    /// <summary>Removes the markers and the one space on each side that wrapping added, so toggling twice is lossless.</summary>
    private static string UnwrapHtmlComment(string comment)
    {
        var inner = comment[4..^3];
        if (inner.StartsWith(' '))
        {
            inner = inner[1..];
        }

        return inner.EndsWith(' ') ? inner[..^1] : inner;
    }

    private static bool TryListPrefix(string line, out string indent, out string marker, out string rest, out int? orderedNumber)
    {
        indent = string.Empty;
        marker = string.Empty;
        rest = line;
        orderedNumber = null;
        var i = 0;
        while (i < line.Length && (line[i] == ' ' || line[i] == '\t'))
        {
            i++;
        }

        indent = line[..i];
        var body = line[i..];
        if (body.StartsWith("- [ ] ", StringComparison.Ordinal) ||
            body.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase) ||
            body.StartsWith("* [ ] ", StringComparison.Ordinal) ||
            body.StartsWith("* [x] ", StringComparison.OrdinalIgnoreCase) ||
            body.StartsWith("+ [ ] ", StringComparison.Ordinal) ||
            body.StartsWith("+ [x] ", StringComparison.OrdinalIgnoreCase))
        {
            marker = body[..6];
            rest = body[6..];
            return true;
        }

        if (body.StartsWith("- ", StringComparison.Ordinal) ||
            body.StartsWith("* ", StringComparison.Ordinal) ||
            body.StartsWith("+ ", StringComparison.Ordinal))
        {
            marker = body[..2];
            rest = body[2..];
            return true;
        }

        var n = 0;
        var digits = 0;
        while (digits < body.Length && digits < 9 && char.IsAsciiDigit(body[digits]))
        {
            n = (n * 10) + (body[digits] - '0');
            digits++;
        }

        if (digits > 0 && digits + 1 < body.Length && body[digits] is '.' or ')' && body[digits + 1] == ' ')
        {
            orderedNumber = n;
            marker = body[..(digits + 2)];
            rest = body[(digits + 2)..];
            return true;
        }

        return false;
    }

    private static EditResult TransformLines(
        string text,
        int firstLine,
        int lastLine,
        Func<string, string> transform,
        int start,
        int length)
        => TransformLines(text, firstLine, lastLine, (_, line) => transform(line), start, length);

    /// <summary>Rewrites lines that are not code, front matter or HTML; the others stay as they are.</summary>
    private static EditResult TransformTextLines(string text, int firstLine, int lastLine, Func<string, string> transform, int start, int length)
    {
        var protectedLines = ProtectedLines(text, new LineMap(text));
        return TransformLines(text, firstLine, lastLine, (index, line) => protectedLines[index] ? line : transform(line), start, length);
    }

    private static EditResult TransformLines(
        string text,
        int firstLine,
        int lastLine,
        Func<int, string, string> transform,
        int start,
        int length)
    {
        (start, length) = Clamp(text, start, length);
        var map = new LineMap(text);
        firstLine = Math.Clamp(firstLine, 0, map.LineCount - 1);
        lastLine = Math.Clamp(lastLine, firstLine, map.LineCount - 1);
        var builder = new System.Text.StringBuilder(text.Length + 16);
        builder.Append(text, 0, map.OffsetOfLine(firstLine));
        var newStart = start;
        var newEnd = start + length;

        for (var line = firstLine; line <= lastLine; line++)
        {
            var span = map.LineSpan(line);
            var original = map.LineText(line);
            var updated = transform(line, original);
            var prefix = 0;
            while (prefix < original.Length && prefix < updated.Length && original[prefix] == updated[prefix])
            {
                prefix++;
            }

            var suffix = 0;
            while (suffix < original.Length - prefix && suffix < updated.Length - prefix &&
                   original[^(suffix + 1)] == updated[^(suffix + 1)])
            {
                suffix++;
            }

            var changeStart = span.Start + prefix;
            var removed = original.Length - prefix - suffix;
            var inserted = updated.Length - prefix - suffix;
            newStart += PositionDelta(start, changeStart, removed, inserted, length == 0);
            newEnd += PositionDelta(start + length, changeStart, removed, inserted, true);
            builder.Append(updated);
            builder.Append(text, span.Start + original.Length, span.Length - original.Length);
        }

        var end = map.OffsetOfLine(lastLine + 1);
        builder.Append(text, end, text.Length - end);
        return new EditResult(builder.ToString(), newStart, Math.Max(0, newEnd - newStart));
    }

    private static int PositionDelta(int position, int changeStart, int removed, int inserted, bool rightAffinity)
    {
        if (position < changeStart || position == changeStart && !rightAffinity)
        {
            return 0;
        }

        if (position >= changeStart + removed)
        {
            return inserted - removed;
        }

        return changeStart + (rightAffinity ? inserted : 0) - position;
    }

    private static string StripHeading(string line)
    {
        var level = HeadingLevel(line);
        return level == 0 ? line : line.TrimStart()[level..].TrimStart();
    }

    private static bool AnyCodeLine(LineMap map, int first, int last)
    {
        var code = MarkdownFence.CodeLines(map);
        for (var line = first; line <= last && line < code.Length; line++)
            if (code[line]) return true;
        return false;
    }

    private static string NormalizeListLine(string line)
    {
        var i = 0;
        while (i < line.Length && (line[i] == ' ' || line[i] == '\t'))
        {
            i++;
        }

        var indent = line[..i];
        var body = line[i..];
        if (body.Length >= 6 &&
            (body[0] == '*' || body[0] == '+') &&
            body[1] == ' ' &&
            body[2] == '[' &&
            body[4] == ']' &&
            body[5] == ' ' &&
            body[3] is ' ' or 'x' or 'X')
        {
            return indent + "- [" + body[3] + "] " + body[6..];
        }

        if (body.StartsWith("* ", StringComparison.Ordinal) || body.StartsWith("+ ", StringComparison.Ordinal))
        {
            return indent + "- " + body[2..];
        }

        return line;
    }

    private static bool IsSetextUnderline(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length >= 3 && (trimmed.All(static c => c == '=') || trimmed.All(static c => c == '-'));
    }

    private static string PadSeparatorCell(string spec, int width)
    {
        spec = (spec ?? string.Empty).Trim();
        var left = spec.StartsWith(':');
        var right = spec.EndsWith(':') && spec.Length > 1;
        var dashes = Math.Max(3, width - (left ? 1 : 0) - (right ? 1 : 0));
        return (left ? ":" : string.Empty) + new string('-', dashes) + (right ? ":" : string.Empty);
    }

    private static bool IsListLine(string line, bool ordered)
    {
        var trimmed = line.TrimStart();
        if (ordered)
        {
            var i = 0;
            while (i < trimmed.Length && char.IsDigit(trimmed[i]))
            {
                i++;
            }

            return i > 0 && i < trimmed.Length && trimmed[i] is '.' or ')' && (i + 1 == trimmed.Length || trimmed[i + 1] == ' ');
        }

        return trimmed.StartsWith("- ", StringComparison.Ordinal) ||
               trimmed.StartsWith("* ", StringComparison.Ordinal) ||
               trimmed.StartsWith("+ ", StringComparison.Ordinal);
    }

    private static bool IsTaskLine(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.Length >= 5 && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ' &&
               (trimmed[2..].StartsWith("[ ]", StringComparison.Ordinal) || trimmed[2..].StartsWith("[x]", StringComparison.OrdinalIgnoreCase));
    }

    private static string StripList(string line)
    {
        var trimmed = line.TrimStart();
        var indent = line.Length - trimmed.Length;
        var rest = trimmed;

        if (IsTaskLine(rest) && rest.Length >= 6 && rest[5] == ' ')
        {
            rest = rest[6..];
        }
        else if (rest.StartsWith("- ", StringComparison.Ordinal) ||
                 rest.StartsWith("* ", StringComparison.Ordinal) ||
                 rest.StartsWith("+ ", StringComparison.Ordinal))
        {
            rest = rest[2..];
        }
        else
        {
            var i = 0;
            while (i < rest.Length && char.IsDigit(rest[i]))
            {
                i++;
            }

            if (i > 0 && i + 1 < rest.Length && rest[i] is '.' or ')' && rest[i + 1] == ' ')
            {
                rest = rest[(i + 2)..];
            }
        }

        return line[..indent] + rest;
    }

    private static (int Start, int Length) Clamp(string text, int start, int length)
    {
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);
        return (start, length);
    }

    private static EditResult Replace(string text, int start, int length, string replacement, int newStart, int newLength)
        => new(text[..start] + replacement + text[(start + length)..], newStart, newLength);

    /// <summary>
    /// Replaces lines <paramref name="first"/> to <paramref name="last"/> with <paramref name="lines"/> and returns
    /// the new text and the range of the new lines. Everything outside the range keeps its line endings; inside it,
    /// each position keeps its original ending and added lines take the first one.
    /// </summary>
    private static (string Text, int Start, int Length) SpliceLines(string text, LineMap map, int first, int last, IReadOnlyList<string> lines)
    {
        string Ending(int line) => text.Substring(map.OffsetOfLine(line) + map.LineText(line).Length,
            map.LineSpan(line).Length - map.LineText(line).Length);

        var start = map.OffsetOfLine(first);
        var end = map.OffsetOfLine(last) + map.LineText(last).Length;
        var fallback = Ending(first) is { Length: > 0 } ending ? ending : PreferredNewline(text);
        var builder = new System.Text.StringBuilder(text.Length + 16);
        builder.Append(text, 0, start);
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(first + i - 1 < last ? Ending(first + i - 1) : fallback);
            }

            builder.Append(lines[i]);
        }

        var length = builder.Length - start;
        builder.Append(text, end, text.Length - end);
        return (builder.ToString(), start, length);
    }
}
