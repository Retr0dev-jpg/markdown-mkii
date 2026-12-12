using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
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
        next = WikiLinks.RewriteHeading(text, next, line, oldTitle, newTitle);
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

    private static string StripHeading(string line)
    {
        var level = HeadingLevel(line);
        return level == 0 ? line : line.TrimStart()[level..].TrimStart();
    }

    private static bool IsSetextUnderline(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length >= 3 && (trimmed.All(static c => c == '=') || trimmed.All(static c => c == '-'));
    }

    public static string HeadingAnchor(string title)
    {
        title ??= string.Empty;
        var chars = title.Trim().ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : ch is ' ' or '-' ? '-' : '\0')
            .Where(ch => ch != '\0');
        var slug = new string(chars.ToArray());
        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }

        return slug.Trim('-');
    }
}
