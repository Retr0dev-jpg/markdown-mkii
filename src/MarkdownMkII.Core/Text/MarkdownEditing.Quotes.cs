namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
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
}
