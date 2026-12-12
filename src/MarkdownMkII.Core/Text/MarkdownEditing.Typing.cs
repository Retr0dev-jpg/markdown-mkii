namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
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
}
