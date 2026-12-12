namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    /// <summary>A trailing <c> ^id</c> block ID; it accepts every letter and digit that <see cref="HeadingAnchor"/> keeps.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"\s\^([\p{L}\p{N}_-]+)\s*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BlockIdSuffix();

    public static string AsQuote(string text)
    {
        text ??= string.Empty;
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (normalized.Length == 0)
        {
            return "> ";
        }

        var lines = normalized.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = lines[i].Length == 0 ? ">" : "> " + lines[i];
        }

        return string.Join('\n', lines);
    }

    public static EditResult UpsertHeadingSection(string text, string heading, string body, int level = 2)
    {
        text ??= string.Empty;
        heading = (heading ?? string.Empty).Trim();
        body ??= string.Empty;
        level = Math.Clamp(level, 1, 6);
        if (heading.Length == 0)
        {
            return new EditResult(text, 0, 0);
        }

        var prefix = new string('#', level) + " " + heading;
        var block = prefix + "\n\n" + body.TrimEnd() + "\n";
        var outline = TocExtractor.Extract(text);
        var node = outline.FirstOrDefault(item =>
            item.Level == level &&
            string.Equals(item.Title, heading, StringComparison.OrdinalIgnoreCase));
        if (node is null)
        {
            var glue = text.Length == 0 ? string.Empty : text.EndsWith('\n') ? "\n" : "\n\n";
            var next = text + glue + block;
            return new EditResult(next, text.Length + glue.Length, 0);
        }

        var map = new LineMap(text);
        var start = map.OffsetOfLine(node.SourceLine);
        var end = map.OffsetOfLine(node.SourceEndLine + 1);
        return Replace(text, start, end - start, block, start, 0);
    }

    public static EditResult InsertBlockId(string text, int start, int length, string? id = null)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N")[..6] : id.Trim().TrimStart('^');
        if (id.Length == 0)
        {
            return new EditResult(text, start, 0);
        }

        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, Math.Max(0, text.Length)));
        var lineText = map.LineText(line);
        if (BlockIdSuffix().IsMatch(lineText) || ProtectedLines(text, map)[line])
        {
            return new EditResult(text, start, 0);
        }

        var span = map.LineSpan(line);
        var contentLength = lineText.Length;
        var next = lineText.TrimEnd() + " ^" + id;
        return Replace(text, span.Start, contentLength, next, span.Start + next.Length, 0);
    }

    public static EditResult? AssignMissingBlockIds(string text)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var protectedLines = ProtectedLines(text, map);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < map.LineCount; i++)
        {
            if (!protectedLines[i] && BlockIdSuffix().Match(map.LineText(i)) is { Success: true } match)
            {
                used.Add(match.Groups[1].Value);
            }
        }

        var changed = false;
        var result = TransformLines(text, 0, map.LineCount - 1, (i, line) =>
        {
            if (protectedLines[i] || HeadingLevel(line) == 0 || BlockIdSuffix().IsMatch(line))
            {
                return line;
            }

            var slug = HeadingAnchor(StripHeading(line));
            if (slug.Length == 0)
            {
                slug = "h" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            var unique = slug;
            var n = 2;
            while (!used.Add(unique))
            {
                unique = slug + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                n++;
            }

            changed = true;
            return line.TrimEnd() + " ^" + unique;
        }, 0, 0);
        return changed ? result : null;
    }

    public static EditResult? StripBlockIds(string text)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var protectedLines = ProtectedLines(text, map);
        var result = TransformLines(text, 0, map.LineCount - 1,
            (i, line) => protectedLines[i] ? line : BlockIdSuffix().Replace(line, string.Empty), 0, 0);
        return string.Equals(result.Text, text, StringComparison.Ordinal) ? null : result;
    }

    public static EditResult? UnwrapFence(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        if (FenceFold.At(FenceFold.Ranges(text), line) is not { } fence)
        {
            return null;
        }

        // Quote markers repeat on every body line, but a list marker on the opening line would go with it.
        var opener = map.LineText(fence.StartLine).TrimStart(' ', '\t', '>');
        if (opener.Length == 0 || opener[0] is not ('`' or '~'))
        {
            return null;
        }

        var body = Lines(map).Skip(fence.StartLine + 1).Take(fence.EndLine - fence.StartLine - 1).ToList();
        if (body.Count == 0)
        {
            var fenceStart = map.OffsetOfLine(fence.StartLine);
            return Replace(text, fenceStart, map.OffsetOfLine(fence.EndLine + 1) - fenceStart, string.Empty, fenceStart, 0);
        }

        var (rebuilt, bodyStart, _) = SpliceLines(text, map, fence.StartLine, fence.EndLine, body);
        return new EditResult(rebuilt, bodyStart, 0);
    }

    public static EditResult? SetFenceLanguage(string text, int start, string? language)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var fence = FenceFold.At(FenceFold.Ranges(text), line);
        if (fence is null)
        {
            return null;
        }

        var open = map.LineText(fence.Value.StartLine);
        var indentLength = 0;
        while (indentLength < open.Length && (open[indentLength] == ' ' || open[indentLength] == '\t'))
        {
            indentLength++;
        }

        var trimmed = open[indentLength..];
        if (trimmed.Length < 3 || trimmed[0] is not ('~' or '`'))
        {
            return null;
        }

        var markerLength = 1;
        while (markerLength < trimmed.Length && trimmed[markerLength] == trimmed[0])
        {
            markerLength++;
        }

        var marker = trimmed[..markerLength];
        var next = open[..indentLength] + marker + (language ?? string.Empty).Trim();
        if (string.Equals(next, open, StringComparison.Ordinal))
        {
            return null;
        }

        var openStart = map.OffsetOfLine(fence.Value.StartLine);
        return Replace(text, openStart, open.Length, next, openStart, next.Length);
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

    public static EditResult? StripHtmlComments(string text)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var code = ProtectedLines(text, map, html: false);
        var rebuilt = new System.Text.StringBuilder(text.Length);
        var copied = 0;
        var index = 0;
        while ((index = text.IndexOf("<!--", index, StringComparison.Ordinal)) >= 0)
        {
            // A comment written in code, inline code or the front matter is shown text, not a comment.
            var line = map.LineOfOffset(index);
            if (code[line] || InCodeSpan(map.LineText(line), index - map.OffsetOfLine(line)))
            {
                index += 4;
                continue;
            }

            var close = text.IndexOf("-->", index + 4, StringComparison.Ordinal);
            if (close < 0)
            {
                break;
            }

            if (Enumerable.Range(line, map.LineOfOffset(close) - line + 1).Any(item => code[item]))
            {
                index += 4;
                continue;
            }

            rebuilt.Append(text, copied, index - copied);
            copied = index = close + 3;
        }

        if (copied == 0)
        {
            return null;
        }

        rebuilt.Append(text, copied, text.Length - copied);
        return new EditResult(rebuilt.ToString(), 0, 0);
    }

    public static EditResult StripFrontMatter(string text)
    {
        text ??= string.Empty;
        var stripped = FrontMatter.Strip(text);
        return new EditResult(stripped, 0, 0);
    }
}
