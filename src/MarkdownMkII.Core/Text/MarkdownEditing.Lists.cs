namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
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

    public static EditResult? DuplicateListItem(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var raw = map.LineText(line);
        if (!TryListPrefix(raw, out _, out _, out _, out _) || AnyCodeLine(map, line, line))
        {
            return null;
        }

        var (rebuilt, lineStart) = InsertLineAfter(text, map, line, raw);
        return new EditResult(rebuilt, lineStart, raw.Length);
    }

    public static EditResult? MoveListItem(string text, int start, int length, int direction)
    {
        if (direction == 0)
        {
            return new EditResult(text ?? string.Empty, start, length);
        }

        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var lines = Lines(map);
        if (line < 0 || line >= lines.Count || !TryListPrefix(lines[line], out var indent, out _, out _, out _))
        {
            return null;
        }

        var target = line + (direction < 0 ? -1 : 1);
        if (target < 0 || target >= lines.Count ||
            !TryListPrefix(lines[target], out var targetIndent, out _, out _, out _) ||
            indent != targetIndent || AnyCodeLine(map, Math.Min(line, target), Math.Max(line, target)))
        {
            return null;
        }

        (lines[line], lines[target]) = (lines[target], lines[line]);
        return RebuildLines(lines, text, RebuiltLineStart(lines, target, text), lines[target].Length);
    }

    public static EditResult? DeleteListItem(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (!TryListPrefix(map.LineText(line), out _, out _, out _, out _) || AnyCodeLine(map, line, line))
        {
            return null;
        }

        var span = map.LineSpan(line);
        var rebuilt = text[..span.Start] + (span.Start + span.Length < text.Length
            ? text[(span.Start + span.Length)..]
            : string.Empty);
        return Selected(rebuilt, Math.Min(span.Start, rebuilt.Length), 0);
    }

    /// <summary>The list item lines around <paramref name="line"/>, or just that line when it is not a list item.</summary>
    private static (int First, int Last) ListItemRun(LineMap map, bool[] code, int line)
    {
        bool IsItem(int index) => !code[index] && TryListPrefix(map.LineText(index), out _, out _, out _, out _);
        if (!IsItem(line))
        {
            return (line, line);
        }

        var first = line;
        while (first > 0 && IsItem(first - 1))
        {
            first--;
        }

        var last = line;
        while (last + 1 < map.LineCount && IsItem(last + 1))
        {
            last++;
        }

        return (first, last);
    }
}
