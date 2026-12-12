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

    /// <summary>The non-blank selected lines, leaving out code, front matter and HTML when <paramref name="protectedLines"/> is given.</summary>
    private static List<string> NonBlankLines(LineMap map, int first, int last, bool[]? protectedLines = null)
        => Enumerable.Range(first, last - first + 1).Where(line => protectedLines is null || !protectedLines[line])
            .Select(map.LineText).Where(line => line.Trim().Length > 0).ToList();

    /// <summary>
    /// Blank lines inside a selection stay blank; a caret on an empty line, or a selection of blank lines only, still
    /// gets the marker. Code and other protected lines count as text of the selection here.
    /// </summary>
    private static bool KeepBlank(string line, bool selectionHasText) => selectionHasText && line.Trim().Length == 0;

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

    private static bool AnyCodeLine(LineMap map, int first, int last)
    {
        var code = MarkdownFence.CodeLines(map);
        for (var line = first; line <= last && line < code.Length; line++)
            if (code[line]) return true;
        return false;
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

    /// <summary>Inserts <paramref name="content"/> as a new line after <paramref name="line"/>, with the document's line ending.</summary>
    private static (string Text, int LineStart) InsertLineAfter(string text, LineMap map, int line, string content)
    {
        var newline = PreferredNewline(text);
        var insertAt = map.OffsetOfLine(line + 1);
        var prefix = insertAt == text.Length && text.Length > 0 && text[^1] is not ('\r' or '\n') ? newline : string.Empty;
        return (text[..insertAt] + prefix + content + newline + text[insertAt..], insertAt + prefix.Length);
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
}
