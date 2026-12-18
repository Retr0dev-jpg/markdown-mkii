namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    /// <summary>
    /// Sorts the items of the caret's list (or the selected ones) at that indentation. Each item moves with the
    /// lines under it, blank lines between items stay in place, and ordered items keep the numbers of their positions.
    /// </summary>
    public static EditResult? SortListItems(string text, int start, int length, bool descending = false)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var lines = Lines(map);
        var code = MarkdownFence.CodeLines(map);
        var anchor = FirstListItem(lines, code, first, last);
        var items = anchor < 0 ? [] : ListSiblings(lines, code, anchor, length == 0 ? null : last);
        if (items.Count < 2)
        {
            return null;
        }

        var keys = items.ConvertAll(item => TryListPrefix(lines[item.Start], out _, out _, out var rest, out _) ? rest.Trim() : string.Empty);
        var numbers = items.ConvertAll(item => OrderedNumber(lines[item.Start]));
        var comparer = new NaturalComparer(System.Globalization.CultureInfo.CurrentCulture.CompareInfo);
        var positions = Enumerable.Range(0, items.Count);
        var order = (descending ? positions.OrderByDescending(i => keys[i], comparer) : positions.OrderBy(i => keys[i], comparer)).ToList();

        var rebuilt = lines.Take(items[0].Start).ToList();
        for (var k = 0; k < items.Count; k++)
        {
            var item = items[order[k]];
            var block = lines.GetRange(item.Start, item.End - item.Start + 1);
            block[0] = WithOrderedNumber(block[0], numbers[k]);
            rebuilt.AddRange(block);
            if (k + 1 < items.Count)
            {
                rebuilt.AddRange(lines.GetRange(items[k].End + 1, items[k + 1].Start - items[k].End - 1));
            }
        }

        rebuilt.AddRange(lines.Skip(items[^1].End + 1));
        return RebuildLines(rebuilt, text, map.OffsetOfLine(items[0].Start), 0);
    }

    /// <summary>Indentation in columns, with tabs stopping at multiples of four.</summary>
    private static int IndentWidth(string line)
    {
        var width = 0;
        foreach (var ch in line)
        {
            if (ch == ' ')
            {
                width++;
            }
            else if (ch == '\t')
            {
                width += 4 - (width % 4);
            }
            else
            {
                break;
            }
        }

        return width;
    }

    private static int FirstListItem(List<string> lines, bool[] code, int first, int last)
    {
        for (var i = first; i <= last && i < lines.Count; i++)
        {
            if (!code[i] && TryListPrefix(lines[i], out _, out _, out _, out _))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Bullet character, or the delimiter of an ordered marker: a different one starts a new list.</summary>
    private static char ListKind(string marker, int? number)
        => number is null ? marker[0] : marker[marker.TakeWhile(char.IsAsciiDigit).Count()];

    /// <summary>
    /// The items of the list holding <paramref name="anchor"/> at its indentation, from the item line to the last
    /// non-blank line under it. With <paramref name="lastItem"/> the items start at the anchor and end there.
    /// </summary>
    private static List<(int Start, int End)> ListSiblings(List<string> lines, bool[] code, int anchor, int? lastItem)
    {
        TryListPrefix(lines[anchor], out _, out var anchorMarker, out _, out var anchorNumber);
        var indent = IndentWidth(lines[anchor]);
        var kind = ListKind(anchorMarker, anchorNumber);
        bool IsSibling(int i) => !code[i] && TryListPrefix(lines[i], out _, out var marker, out _, out var number) &&
                                 IndentWidth(lines[i]) == indent && ListKind(marker, number) == kind;
        bool IsBlank(int i) => string.IsNullOrWhiteSpace(lines[i]);
        bool IsUnder(int i) => !IsBlank(i) && IndentWidth(lines[i]) > indent;

        var start = anchor;
        for (var i = anchor - 1; lastItem is null && i >= 0; i--)
        {
            if (IsSibling(i))
            {
                start = i;
            }
            else if (!IsBlank(i) && !IsUnder(i))
            {
                break;
            }
        }

        var items = new List<(int Start, int End)>();
        var (itemStart, itemEnd) = (start, start);
        for (var i = start + 1; i < lines.Count; i++)
        {
            if (IsSibling(i))
            {
                if (i > (lastItem ?? int.MaxValue))
                {
                    break;
                }

                items.Add((itemStart, itemEnd));
                (itemStart, itemEnd) = (i, i);
            }
            else if (IsUnder(i))
            {
                itemEnd = i;
            }
            else if (!IsBlank(i))
            {
                break;
            }
        }

        items.Add((itemStart, itemEnd));
        return items;
    }

    private static string? OrderedNumber(string line)
        => TryListPrefix(line, out _, out var marker, out _, out var number) && number is not null
            ? marker[..marker.TakeWhile(char.IsAsciiDigit).Count()]
            : null;

    private static string WithOrderedNumber(string line, string? number)
    {
        if (number is null || !TryListPrefix(line, out var indent, out var marker, out var rest, out var current) || current is null)
        {
            return line;
        }

        return indent + number + marker[marker.TakeWhile(char.IsAsciiDigit).Count()..] + rest;
    }

    public static EditResult? ConvertList(string text, int start, int length, bool ordered)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var lines = Lines(map);
        var code = MarkdownFence.CodeLines(map);
        if (length == 0)
        {
            (first, last) = ListItemRun(map, code, first);
        }
        else
        {
            last = ProtectedBlockEnd(code, last);
        }

        var converted = false;
        // Open list levels: a child stays nested only if it starts at its parent's content column or deeper.
        var levels = new List<(int OldIndent, int NewIndent, int Number, int OldContent, int NewContent)>();
        for (var i = first; i <= last && i < lines.Count; i++)
        {
            if (code[i] || !TryListPrefix(lines[i], out var indent, out var marker, out var rest, out _))
            {
                if (!code[i] && !string.IsNullOrWhiteSpace(lines[i]))
                {
                    while (levels.Count > 0 && IndentWidth(lines[i]) < levels[^1].OldContent)
                    {
                        levels.RemoveAt(levels.Count - 1);
                    }
                }

                lines[i] = ShiftNestedLine(lines[i], levels);
                continue;
            }

            var oldIndent = IndentWidth(lines[i]);
            while (levels.Count > 0 && levels[^1].OldIndent > oldIndent)
            {
                levels.RemoveAt(levels.Count - 1);
            }

            int number, newIndent;
            if (levels.Count > 0 && levels[^1].OldIndent == oldIndent)
            {
                (number, newIndent) = (levels[^1].Number + 1, levels[^1].NewIndent);
                levels.RemoveAt(levels.Count - 1);
            }
            else
            {
                number = 1;
                newIndent = levels.Count == 0
                    ? oldIndent
                    : Math.Max(levels[^1].NewContent, oldIndent + levels[^1].NewContent - levels[^1].OldContent);
            }

            var checkbox = string.Empty;
            var boxAt = marker.IndexOf('[');
            if (boxAt >= 0)
            {
                checkbox = marker[boxAt..];
                marker = marker[..boxAt];
            }
            else if (rest.StartsWith("[ ] ", StringComparison.Ordinal) ||
                     rest.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
            {
                checkbox = rest[..4];
                rest = rest[4..];
            }

            var nextMarker = ordered ? $"{number}. " : "- ";
            lines[i] = (newIndent == oldIndent ? indent : new string(' ', newIndent)) + nextMarker + checkbox + rest;
            levels.Add((oldIndent, newIndent, number, oldIndent + marker.Length, newIndent + nextMarker.Length));
            converted = true;
        }

        if (!converted)
        {
            return null;
        }

        return RebuildLines(lines, text, map.OffsetOfLine(first), 0);
    }

    /// <summary>
    /// Moves a line nested in an item (code, a continuation paragraph) as far as that item's content column moved,
    /// so the block stays inside the item when the marker width changes.
    /// </summary>
    private static string ShiftNestedLine(string line, List<(int OldIndent, int NewIndent, int Number, int OldContent, int NewContent)> levels)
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

            var delta = levels[i].NewContent - levels[i].OldContent;
            return delta >= 0 ? new string(' ', delta) + line
                : line.StartsWith(new string(' ', -delta), StringComparison.Ordinal) ? line[-delta..] : line;
        }

        return line;
    }

    public static EditResult? CycleBulletMarker(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var lines = Lines(map);
        var code = MarkdownFence.CodeLines(map);
        // A different bullet starts a new list, so without a selection every sibling item changes.
        var targets = length > 0 ? Enumerable.Range(first, last - first + 1).Where(i => !code[i]).ToList()
            : FirstListItem(lines, code, first, first) < 0 ? []
            : ListSiblings(lines, code, first, null).ConvertAll(item => item.Start);
        var changed = false;
        foreach (var i in targets)
        {
            if (!TryListPrefix(lines[i], out var indent, out var marker, out var rest, out var ordered) ||
                ordered is not null ||
                marker.Length == 0)
            {
                continue;
            }

            var next = marker[0] switch
            {
                '-' => '*',
                '*' => '+',
                '+' => '-',
                _ => '\0'
            };
            if (next == '\0')
            {
                continue;
            }

            lines[i] = indent + next + marker[1..] + rest;
            changed = true;
        }

        if (!changed)
        {
            return null;
        }

        return RebuildLines(lines, text, map.OffsetOfLine(first), 0);
    }

    public static EditResult? IndentList(string text, int start, int length)
        => ShiftListIndent(text, start, length, indent: true);

    public static EditResult? OutdentList(string text, int start, int length)
        => ShiftListIndent(text, start, length, indent: false);

    /// <summary>
    /// Moves the caret's item (or the selected items) with the lines under it: indenting nests it at the content
    /// column of the previous sibling, outdenting moves it to its parent's indentation.
    /// </summary>
    private static EditResult? ShiftListIndent(string text, int start, int length, bool indent)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var lines = Lines(map);
        var code = MarkdownFence.CodeLines(map);
        var anchor = FirstListItem(lines, code, first, last);
        if (anchor < 0)
        {
            return null;
        }

        var anchorIndent = IndentWidth(lines[anchor]);
        bool IsBlank(int i) => string.IsNullOrWhiteSpace(lines[i]);
        bool IsItem(int i) => !code[i] && TryListPrefix(lines[i], out _, out _, out _, out _);
        for (var i = first; i <= last; i++)
        {
            // Only blank lines may precede the first item, and every other line must belong to the list.
            if (!IsBlank(i) && (i < anchor || (!IsItem(i) && IndentWidth(lines[i]) <= anchorIndent)))
            {
                return null;
            }
        }

        var tailLine = last;
        while (tailLine > anchor && IsBlank(tailLine))
        {
            tailLine--;
        }

        var end = last;
        var tail = IndentWidth(lines[tailLine]);
        for (var i = last + 1; i < lines.Count && (IsBlank(i) || IndentWidth(lines[i]) > tail); i++)
        {
            end = IsBlank(i) ? end : i;
        }

        int delta;
        int? number = null;
        if (indent)
        {
            var sibling = NeighbourItem(lines, code, anchor, anchorIndent, parent: false);
            if (sibling < 0)
            {
                return null;
            }

            TryListPrefix(lines[sibling], out _, out var marker, out _, out _);
            var box = marker.IndexOf('[');
            delta = IndentWidth(lines[sibling]) + (box >= 0 ? box : marker.Length) - anchorIndent;
            if (OrderedNumber(lines[anchor]) is not null)
            {
                // An ordered list can interrupt a paragraph only from 1, so a new child list restarts there.
                number = 1;
                for (var i = anchor - 1; i > sibling; i--)
                {
                    if (IndentWidth(lines[i]) == anchorIndent + delta && int.TryParse(OrderedNumber(lines[i]), out var previous))
                    {
                        number = previous + 1;
                        break;
                    }
                }
            }
        }
        else
        {
            var parent = NeighbourItem(lines, code, anchor, anchorIndent, parent: true);
            delta = (parent >= 0 ? IndentWidth(lines[parent]) : 0) - anchorIndent;
        }

        if (delta == 0)
        {
            return null;
        }

        return TransformLines(text, anchor, end, line =>
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return line;
            }

            var shifted = new string(' ', Math.Max(0, IndentWidth(line) + delta)) + line.TrimStart(' ', '\t');
            return number is not null && IndentWidth(line) == anchorIndent && OrderedNumber(line) is not null
                ? WithOrderedNumber(shifted, (number++).Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
                : shifted;
        }, start, length);
    }

    /// <summary>The previous item at the same indentation, or with <paramref name="parent"/> the nearest shallower one; -1 when the list ends first.</summary>
    private static int NeighbourItem(List<string> lines, bool[] code, int anchor, int indent, bool parent)
    {
        for (var i = anchor - 1; i >= 0; i--)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            var width = IndentWidth(lines[i]);
            var item = !code[i] && TryListPrefix(lines[i], out _, out _, out _, out _);
            if (item && (parent ? width < indent : width == indent))
            {
                return i;
            }

            if (width < indent || (width == indent && !(parent && item)))
            {
                return -1;
            }
        }

        return -1;
    }

    public static EditResult? QuoteToCallout(string text, int start, int length, string kind = "info")
    {
        text ??= string.Empty;
        kind = string.IsNullOrWhiteSpace(kind) ? "info" : kind.Trim();
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var lines = Lines(map);
        // Code inside the quote belongs to it, but code outside quotes ends it, even on a line that starts with '>'.
        var code = MarkdownFence.QuoteDepths(map);
        if (length == 0)
        {
            while (first > 0 && code[first - 1] != 0 && lines[first - 1].TrimStart().StartsWith('>'))
            {
                first--;
            }

            while (last + 1 < lines.Count && code[last + 1] != 0 && lines[last + 1].TrimStart().StartsWith('>'))
            {
                last++;
            }
        }

        // As in ToggleQuote, quoted code moves only as a whole block.
        if (Enumerable.Range(first, last - first + 1).Any(line => code[line] == 0) ||
            first > 0 && code[first] > 0 && code[first - 1] > 0 || last + 1 < lines.Count && code[last] > 0 && code[last + 1] > 0)
        {
            return null;
        }

        var body = new List<string>();
        for (var i = first; i <= last && i < lines.Count; i++)
        {
            var raw = lines[i];
            var trimmed = raw.TrimStart();
            if (trimmed.StartsWith('>'))
            {
                var rest = trimmed[1..];
                if (rest.StartsWith(' '))
                {
                    rest = rest[1..];
                }

                body.Add(rest);
                continue;
            }

            if (trimmed.Length == 0)
            {
                body.Add(string.Empty);
                continue;
            }

            return null;
        }

        if (body.Count == 0 || body.All(static line => line.Length == 0))
        {
            return null;
        }

        var callout = new List<string> { ":::" + kind };
        callout.AddRange(body);
        callout.Add(":::");
        var rebuilt = lines.Take(first).Concat(callout).Concat(lines.Skip(last + 1)).ToList();
        return RebuildLines(rebuilt, text, map.OffsetOfLine(first), 0);
    }

    public static EditResult? CalloutToQuote(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var lines = Lines(map);
        var code = MarkdownFence.CodeLines(map);
        var open = CalloutOpener(lines, code, map.LineOfOffset(Math.Clamp(start, 0, text.Length)));
        if (open < 0)
        {
            return null;
        }

        var close = -1;
        for (var i = open + 1; i < lines.Count; i++)
        {
            if (!code[i] && IsCalloutCloser(lines[i]))
            {
                close = i;
                break;
            }
        }

        if (close < 0)
        {
            return null;
        }

        var quoted = new List<string>();
        for (var i = open + 1; i < close; i++)
        {
            quoted.Add(lines[i].Length == 0 ? ">" : "> " + lines[i]);
        }

        if (quoted.Count == 0 || quoted.All(static line => line is ">" or "> "))
        {
            return null;
        }

        var rebuilt = lines.Take(open).Concat(quoted).Concat(lines.Skip(close + 1)).ToList();
        return RebuildLines(rebuilt, text, map.OffsetOfLine(open), 0);
    }

    public static EditResult? CycleCalloutKind(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var lines = Lines(map);
        var open = CalloutOpener(lines, MarkdownFence.CodeLines(map), map.LineOfOffset(Math.Clamp(start, 0, text.Length)));
        if (open < 0)
        {
            return null;
        }

        var raw = lines[open];
        var lead = raw.Length - raw.TrimStart().Length;
        var fence = raw.Trim();
        var colons = fence.TakeWhile(ch => ch == ':').Count();
        var info = fence[colons..].Trim();
        var space = info.IndexOfAny([' ', '\t']);
        var kind = space < 0 ? info : info[..space];
        if (kind.Length == 0)
        {
            return null;
        }

        var index = CalloutKinds.ToList().FindIndex(item => string.Equals(item, kind, StringComparison.OrdinalIgnoreCase));
        var next = CalloutKinds[(index + 1) % CalloutKinds.Count];
        // Text after the kind is the callout title.
        lines[open] = raw[..lead] + fence[..colons] + next + (space < 0 ? string.Empty : info[space..]);
        return RebuildLines(lines, text, map.OffsetOfLine(open), 0);
    }

    /// <summary>Callout kinds in picker and cycling order.</summary>
    public static IReadOnlyList<string> CalloutKinds { get; } = ["info", "warning", "danger", "tip", "note", "abstract"];

    /// <summary>The opening fence of the callout holding the caret line, or -1; fences inside code do not count.</summary>
    private static int CalloutOpener(List<string> lines, bool[] code, int caretLine)
    {
        if (code[caretLine])
        {
            return -1;
        }

        for (var i = caretLine; i >= 0; i--)
        {
            if (code[i])
            {
                continue;
            }

            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith(":::", StringComparison.Ordinal) && !IsCalloutCloser(trimmed))
            {
                return i;
            }

            if (i != caretLine && IsCalloutCloser(trimmed))
            {
                return -1;
            }
        }

        return -1;
    }

    private static bool IsCalloutCloser(string line)
    {
        var trimmed = line.AsSpan().Trim();
        return trimmed.Length >= 3 && !trimmed.ContainsAnyExcept(':');
    }

    public static EditResult InsertCallout(string text, int start, int length, string kind = "info")
    {
        text ??= string.Empty;
        kind = string.IsNullOrWhiteSpace(kind) ? "info" : kind.Trim();
        (start, length) = Clamp(text, start, length);
        var newline = PreferredNewline(text);
        var body = length > 0 ? text.Substring(start, length).Trim('\r', '\n') : string.Empty;
        // Container fences must have lines of their own, or the callout never closes.
        var (before, after) = BlockLineBreaks(text, start, start + length, newline);
        var block = before + ":::" + kind + newline + body + newline + ":::" + after;
        var inner = start + before.Length + 3 + kind.Length + newline.Length;
        return Replace(text, start, length, block, inner, body.Length);
    }

    /// <summary>Line breaks that put a block replacing [start, end) on lines of its own.</summary>
    private static (string Before, string After) BlockLineBreaks(string text, int start, int end, string newline)
        => (start > 0 && text[start - 1] is not ('\n' or '\r') ? newline : string.Empty,
            end < text.Length && text[end] is not ('\n' or '\r') ? newline : string.Empty);

    public static EditResult? LinesToTaskList(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        if (AnyCodeLine(map, first, last))
        {
            return null;
        }

        var lines = Lines(map);
        var changed = false;
        for (var i = first; i <= last && i < lines.Count; i++)
        {
            var next = ToTaskLine(lines[i]);
            if (!string.Equals(next, lines[i], StringComparison.Ordinal))
            {
                changed = true;
            }

            lines[i] = next;
        }

        if (!changed)
        {
            return null;
        }

        return RebuildLines(lines, text, map.OffsetOfLine(first), 0);
    }

    private static string ToTaskLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return line;
        }

        if (TryListPrefix(line, out var indent, out var marker, out var rest, out _))
        {
            if (marker.Contains('[', StringComparison.Ordinal))
            {
                return line;
            }

            var restTrim = rest.TrimStart();
            if (restTrim.StartsWith("[ ] ", StringComparison.Ordinal) ||
                restTrim.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
            {
                return indent + "- " + restTrim;
            }

            return indent + "- [ ] " + rest;
        }

        var i = 0;
        while (i < line.Length && (line[i] == ' ' || line[i] == '\t'))
        {
            i++;
        }

        return line[..i] + "- [ ] " + line[i..];
    }

    public static EditResult? TaskListToLines(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        if (AnyCodeLine(map, first, last))
        {
            return null;
        }

        var lines = Lines(map);
        var changed = false;
        for (var i = first; i <= last && i < lines.Count; i++)
        {
            var next = FromTaskLine(lines[i]);
            if (!string.Equals(next, lines[i], StringComparison.Ordinal))
            {
                changed = true;
            }

            lines[i] = next;
        }

        if (!changed)
        {
            return null;
        }

        return RebuildLines(lines, text, map.OffsetOfLine(first), 0);
    }

    private static string FromTaskLine(string line)
    {
        if (!TryListPrefix(line, out var indent, out var marker, out var rest, out _))
        {
            return line;
        }

        if (marker.Contains('[', StringComparison.Ordinal))
        {
            return indent + rest;
        }

        var restTrim = rest.TrimStart();
        if (restTrim.StartsWith("[ ] ", StringComparison.Ordinal) ||
            restTrim.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
        {
            return indent + restTrim[4..];
        }

        return line;
    }
}
