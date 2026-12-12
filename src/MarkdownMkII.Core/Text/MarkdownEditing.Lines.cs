namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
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
}
