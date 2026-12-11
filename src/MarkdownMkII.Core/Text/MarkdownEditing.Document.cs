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
        if (map.LineCount == 0)
        {
            return Replace(text, 0, 0, " ^" + id, 1, id.Length + 1);
        }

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
        var lines = Lines(map);
        var fences = FenceFold.Ranges(text);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < lines.Count; i++)
        {
            if (FenceFold.At(fences, i) is { } fence && i > fence.StartLine && i < fence.EndLine)
            {
                continue;
            }

            var match = BlockIdSuffix().Match(lines[i]);
            if (match.Success)
            {
                used.Add(match.Groups[1].Value);
            }
        }

        var changed = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (FenceFold.At(fences, i) is { } fence && i > fence.StartLine && i < fence.EndLine)
            {
                continue;
            }

            var level = HeadingLevel(lines[i]);
            if (level == 0)
            {
                continue;
            }

            if (BlockIdSuffix().IsMatch(lines[i]))
            {
                continue;
            }

            var title = StripHeading(lines[i]);
            var slug = HeadingAnchor(title);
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

            lines[i] = lines[i].TrimEnd() + " ^" + unique;
            changed = true;
        }

        if (!changed)
        {
            return null;
        }

        return RebuildLines(lines, text, 0, 0);
    }

    public static EditResult? StripBlockIds(string text)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var lines = Lines(map);
        var fences = FenceFold.Ranges(text);
        var changed = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (FenceFold.At(fences, i) is { } fence && i > fence.StartLine && i < fence.EndLine)
            {
                continue;
            }

            var next = BlockIdSuffix().Replace(lines[i], string.Empty);
            if (!string.Equals(next, lines[i], StringComparison.Ordinal))
            {
                changed = true;
                lines[i] = next;
            }
        }

        if (!changed)
        {
            return null;
        }

        return RebuildLines(lines, text, 0, 0);
    }

    public static EditResult? UnwrapFence(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var line = map.LineOfOffset(Math.Clamp(start, 0, text.Length));
        var fence = FenceFold.At(FenceFold.Ranges(text), line);
        if (fence is null || fence.Value.EndLine <= fence.Value.StartLine)
        {
            return null;
        }

        var lines = Lines(map);
        if (fence.Value.EndLine >= lines.Count)
        {
            return null;
        }

        lines.RemoveAt(fence.Value.EndLine);
        lines.RemoveAt(fence.Value.StartLine);
        return RebuildLines(lines, text, map.OffsetOfLine(fence.Value.StartLine), 0);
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

        var lines = Lines(map);
        var open = lines[fence.Value.StartLine];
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

        lines[fence.Value.StartLine] = next;
        return RebuildLines(lines, text, map.OffsetOfLine(fence.Value.StartLine), next.Length);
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

    private static bool InCodeSpan(string line, int column)
        => CodeSpan().Matches(line).Any(span => column >= span.Index && column < span.Index + span.Length);

    [System.Text.RegularExpressions.GeneratedRegex(@"(`+).*?\1", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex CodeSpan();

    public static EditResult StripFrontMatter(string text)
    {
        text ??= string.Empty;
        var stripped = FrontMatter.Strip(text);
        return new EditResult(stripped, 0, 0);
    }
}
