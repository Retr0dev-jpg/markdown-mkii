using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    public static EditResult? MoveHeadingSection(string text, int start, int direction)
    {
        text ??= string.Empty;
        if (text.Length == 0 || direction == 0)
        {
            return null;
        }

        var outline = TocExtractor.Extract(text);
        if (outline.Count == 0)
        {
            return null;
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var range = TocExtractor.RangeAt(outline, line);
        if (range is null)
        {
            return null;
        }

        var current = outline.LastOrDefault(node => node.SourceLine == range.Value.StartLine);
        if (current is null)
        {
            return null;
        }

        var index = 0;
        for (var i = 0; i < outline.Count; i++)
        {
            if (outline[i].SourceLine == current.SourceLine && outline[i].Level == current.Level)
            {
                index = i;
                break;
            }
        }

        OutlineNode? sibling = null;
        if (direction < 0)
        {
            for (var i = index - 1; i >= 0; i--)
            {
                if (outline[i].Level < current.Level)
                {
                    break;
                }

                if (outline[i].Level == current.Level)
                {
                    sibling = outline[i];
                    break;
                }
            }
        }
        else
        {
            for (var i = index + 1; i < outline.Count; i++)
            {
                if (outline[i].Level < current.Level)
                {
                    break;
                }

                if (outline[i].Level == current.Level)
                {
                    sibling = outline[i];
                    break;
                }
            }
        }

        // Inside a section, null would make Alt+Up/Down move the heading line alone out of its section.
        var unchanged = new EditResult(text, Math.Clamp(start, 0, text.Length), 0);
        if (sibling is null)
        {
            return unchanged;
        }

        var first = current.SourceLine <= sibling.SourceLine ? current : sibling;
        var second = current.SourceLine <= sibling.SourceLine ? sibling : current;
        var aStart = map.OffsetOfLine(first.SourceLine);
        var aEnd = map.OffsetOfLine(first.SourceEndLine + 1);
        var bStart = map.OffsetOfLine(second.SourceLine);
        var bEnd = map.OffsetOfLine(second.SourceEndLine + 1);
        if (aEnd > bStart)
        {
            return unchanged;
        }

        var newline = PreferredNewline(text);
        var blockA = EnsureTrailingNewline(text[aStart..aEnd], newline);
        var blockB = EnsureTrailingNewline(text[bStart..bEnd], newline);
        var middle = text[aEnd..bStart];
        var rebuilt = text[..aStart] + blockB + middle + blockA + text[bEnd..];
        var caret = direction < 0 ? aStart : aStart + blockB.Length + middle.Length;
        return new EditResult(rebuilt, Math.Clamp(caret, 0, rebuilt.Length), 0);
    }

    public static EditResult? SelectHeadingSection(string text, int start)
    {
        text ??= string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        var outline = TocExtractor.Extract(text);
        if (outline.Count == 0)
        {
            return null;
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var range = TocExtractor.RangeAt(outline, line);
        if (range is null)
        {
            return null;
        }

        var from = map.OffsetOfLine(range.Value.StartLine);
        var to = map.OffsetOfLine(range.Value.EndLine + 1);
        return new EditResult(text, from, Math.Max(0, to - from));
    }

    public static EditResult? DuplicateHeadingSection(string text, int start)
    {
        var selected = SelectHeadingSection(text, start);
        if (selected is null || selected.Value.SelectionLength <= 0)
        {
            return null;
        }

        var block = text.Substring(selected.Value.SelectionStart, selected.Value.SelectionLength);
        var insertAt = selected.Value.SelectionStart + selected.Value.SelectionLength;
        // The last section of a note often has no final line break: the copy then starts on a new line.
        var separator = block.EndsWith('\n') || block.EndsWith('\r') ? string.Empty : PreferredNewline(text);
        var rebuilt = text[..insertAt] + separator + block + text[insertAt..];
        return new EditResult(rebuilt, insertAt + separator.Length, block.Length);
    }

    public static EditResult WrapDetails(string text, int start, int length, string? summary = null)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length).Trim('\r', '\n');
        if (selected.Length == 0)
        {
            selected = "…";
        }

        var title = (summary ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            var first = selected.Split('\n')[0].Trim().TrimStart('#', '-', '*', ' ');
            title = first.Length == 0 ? "Details" : first;
            var characters = new System.Globalization.StringInfo(title);
            if (characters.LengthInTextElements > 80)
            {
                title = characters.SubstringByTextElements(0, 80).Trim();
            }

            // The text becomes HTML element content.
            title = title.Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal);
        }

        var newline = PreferredNewline(text);
        // An HTML block starts only at a line start and ends at a blank line, so text after it needs one.
        var (before, after) = BlockLineBreaks(text, start, start + length, newline);
        var wrapped = "<details>" + newline + "<summary>" + title + "</summary>" + newline + newline + selected + newline + "</details>" + newline;
        return Replace(text, start, length, before + wrapped + after, start + before.Length, wrapped.Length);
    }

    public static EditResult? UnwrapDetails(string text, int start)
    {
        text ??= string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        start = Math.Clamp(start, 0, text.Length);
        var map = new LineMap(text);
        var code = MarkdownFence.CodeLines(map);
        var opened = new Stack<(int Start, int InnerStart)>();
        (int Open, int InnerStart, int Close, int End)? block = null;
        foreach (Match tag in DetailsTag().Matches(text))
        {
            var line = map.LineOfOffset(tag.Index);
            if (code[line] || InCodeSpan(map.LineText(line), tag.Index - map.OffsetOfLine(line)))
            {
                continue;
            }

            if (tag.Value[1] != '/')
            {
                opened.Push((tag.Index, tag.Index + tag.Length));
                continue;
            }

            if (opened.Count == 0)
            {
                continue;
            }

            // Pairs close inner first, so the innermost block around the caret has the latest opening tag.
            var (open, innerStart) = opened.Pop();
            var close = tag.Index + tag.Length;
            if (start >= open && start <= close && (block is null || open > block.Value.Open))
            {
                block = (open, innerStart, tag.Index, close);
            }
        }

        if (block is not { } found)
        {
            return null;
        }

        var inner = text[found.InnerStart..found.Close];
        var content = inner.Length - inner.TrimStart().Length;
        if (inner.AsSpan(content).StartsWith("<summary", StringComparison.OrdinalIgnoreCase))
        {
            var summaryClose = inner.IndexOf("</summary>", content, StringComparison.OrdinalIgnoreCase);
            if (summaryClose >= 0)
            {
                inner = inner[(summaryClose + "</summary>".Length)..];
            }
        }

        inner = inner.Trim('\r', '\n');
        if (inner.Length > 0)
        {
            inner += PreferredNewline(text);
        }

        var end = found.End;
        if (end < text.Length && text[end] is '\n' or '\r')
        {
            end += text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1;
        }

        return Replace(text, found.Open, end - found.Open, inner, found.Open, inner.Length);
    }

    [GeneratedRegex(@"<details(?=[\s>/])[^>]*>|</details\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DetailsTag();

    /// <summary>A thematic break such as <c>* * *</c>, which is not a list item.</summary>
    [GeneratedRegex(@"^ {0,3}([-*_])(?:[ \t]*\1){2,}[ \t]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ThematicBreak();

    /// <summary>The optional closing run of '#' of an ATX heading, which must follow a space (or be the whole title).</summary>
    [GeneratedRegex(@"(?:^|\s+)#+\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex AtxClosingSequence();

    public static EditResult NormalizeListMarkers(string text)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        // CodeLines also covers a fence left open, which runs to the end of the note.
        var code = MarkdownFence.CodeLines(map);
        var rebuilt = new System.Text.StringBuilder(text.Length);
        for (var line = 0; line < map.LineCount; line++)
        {
            var raw = map.LineText(line);
            var span = map.LineSpan(line);
            rebuilt.Append(code[line] || ThematicBreak().IsMatch(raw) ? raw : NormalizeListLine(raw));
            rebuilt.Append(text, span.Start + raw.Length, span.Length - raw.Length);
        }

        return new EditResult(rebuilt.ToString(), 0, 0);
    }

    public static EditResult? ToSetextHeading(string text, int start)
    {
        text ??= string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        // Before the first heading the line can be front matter or code that only looks like a heading.
        if (TocExtractor.RangeAt(TocExtractor.Extract(text), line) is not { } range)
        {
            return null;
        }

        line = range.StartLine;

        var raw = map.LineText(line);
        var level = HeadingLevel(raw);
        if (level is not 1 and not 2)
        {
            return null;
        }

        var next = line + 1;
        if (next < map.LineCount && IsSetextUnderline(map.LineText(next)))
        {
            return null;
        }

        var title = AtxClosingSequence().Replace(StripHeading(raw).Trim(), string.Empty);
        if (title.Length == 0)
        {
            return null;
        }

        var underline = new string(level == 1 ? '=' : '-', Math.Max(3, title.Length));
        var lines = Lines(map);
        lines[line] = title;
        lines.Insert(line + 1, underline);
        // A setext heading takes in the paragraph lines right above it.
        if (line > 0 && !string.IsNullOrWhiteSpace(lines[line - 1]))
        {
            lines.Insert(line++, string.Empty);
        }

        return RebuildLines(lines, text, RebuiltLineStart(lines, line, text), title.Length);
    }

    public static EditResult? FromSetextHeading(string text, int start)
    {
        text ??= string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        // Before the first heading the line can be front matter or code that only looks like a heading.
        if (TocExtractor.RangeAt(TocExtractor.Extract(text), line) is not { } range)
        {
            return null;
        }

        line = range.StartLine;

        var raw = map.LineText(line);
        if (HeadingLevel(raw) is >= 1 and <= 6)
        {
            return null;
        }

        var next = line + 1;
        if (next >= map.LineCount || !IsSetextUnderline(map.LineText(next)))
        {
            return null;
        }

        var title = raw.Trim();
        if (title.Length == 0)
        {
            return null;
        }

        var underline = map.LineText(next).Trim();
        var level = underline[0] == '=' ? 1 : 2;
        var atx = new string('#', level) + " " + title;
        var lines = Lines(map);
        lines[line] = atx;
        lines.RemoveAt(next);
        return RebuildLines(lines, text, map.OffsetOfLine(line), atx.Length);
    }

    private static string EnsureTrailingNewline(string block, string newline)
        => block.Length == 0 || block.EndsWith('\n') || block.EndsWith('\r') ? block : block + newline;

    public static EditResult DuplicateLines(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        if (text.Length == 0)
        {
            return new EditResult(text, start, length);
        }

        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        var newline = PreferredNewline(text);
        var block = string.Join(newline, Lines(map).Skip(first).Take(last - first + 1));
        var insertAt = map.OffsetOfLine(last + 1);
        string insertion;
        if (insertAt >= text.Length && text.Length > 0 && text[^1] is not ('\r' or '\n'))
        {
            insertion = newline + block;
        }
        else
        {
            insertion = block + newline;
        }

        var rebuilt = text[..insertAt] + insertion + text[insertAt..];
        return new EditResult(rebuilt, start + insertion.Length, length);
    }

    private static List<string> Lines(LineMap map)
    {
        var lines = new List<string>(map.LineCount);
        for (var i = 0; i < map.LineCount; i++)
        {
            lines.Add(map.LineText(i));
        }

        return lines;
    }

    private static (int First, int Last) SelectedLines(LineMap map, int start, int length)
    {
        (start, length) = Clamp(map.Text, start, length);
        return (map.LineOfOffset(start), map.LineOfOffset(length == 0 ? start : start + length - 1));
    }

    private static EditResult RebuildLines(IReadOnlyList<string> lines, string source, int start, int length)
    {
        var newline = PreferredNewline(source);
        var rebuilt = string.Join(newline, lines);
        if (source.EndsWith('\n') || source.EndsWith('\r'))
        {
            if (!rebuilt.EndsWith(newline, StringComparison.Ordinal))
            {
                rebuilt += newline;
            }
        }

        (start, length) = Clamp(rebuilt, start, length);
        return new EditResult(rebuilt, start, length);
    }

    private static string PreferredNewline(string text)
    {
        var index = text.AsSpan().IndexOfAny('\r', '\n');
        return index < 0 || text[index] == '\n' ? "\n" :
            index + 1 < text.Length && text[index + 1] == '\n' ? "\r\n" : "\r";
    }
}
