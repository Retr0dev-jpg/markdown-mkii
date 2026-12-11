using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    public static EditResult FormatDocument(string text)
    {
        text ??= string.Empty;
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = normalized.Split('\n');
        var code = MarkdownFence.CodeLines(new LineMap(normalized));
        var formatted = new List<string>(lines.Length);
        var blank = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            var raw = lines[index];
            if (code[index])
            {
                formatted.Add(raw);
                blank = 0;
                continue;
            }

            var line = TrimTrailingWhitespace(raw, index + 1 < lines.Length && !code[index + 1] ? lines[index + 1] : null);
            blank = line.Length == 0 ? blank + 1 : 0;
            if (blank <= 2)
            {
                formatted.Add(line);
            }
        }

        // Mixed line endings become the document's first one.
        var newline = PreferredNewline(text);
        var result = string.Join(newline, formatted);
        if (result.Length > 0 && !result.EndsWith(newline, StringComparison.Ordinal))
        {
            result += newline;
        }

        return new EditResult(RenumberOrderedLists(result), 0, 0);
    }

    public static string StripTrailingWhitespace(string markdown)
    {
        markdown ??= string.Empty;
        var map = new LineMap(markdown);
        var code = MarkdownFence.CodeLines(map);
        var rebuilt = new System.Text.StringBuilder(markdown.Length);
        for (var line = 0; line < map.LineCount; line++)
        {
            var raw = map.LineText(line);
            var next = line + 1 < map.LineCount && !code[line + 1] ? map.LineText(line + 1) : null;
            rebuilt.Append(code[line] ? raw : TrimTrailingWhitespace(raw, next));
            var span = map.LineSpan(line);
            rebuilt.Append(markdown, span.Start + raw.Length, span.Length - raw.Length);
        }

        return rebuilt.ToString();
    }

    /// <summary>
    /// Trims the end of a line but keeps two trailing spaces before <paramref name="next"/> paragraph text: they are a
    /// hard line break. <paramref name="next"/> is null when no line follows or it is code.
    /// </summary>
    private static string TrimTrailingWhitespace(string raw, string? next)
    {
        var line = raw.TrimEnd();
        return line.Length > 0 && raw.EndsWith("  ", StringComparison.Ordinal) && next is not null && next.Trim().Length > 0
            ? line + "  "
            : line;
    }

    public static EditResult NumberHeadings(string text)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var protectedLines = ProtectedLines(text, map);
        var levels = new int[map.LineCount];
        for (var line = 0; line < map.LineCount; line++)
        {
            levels[line] = protectedLines[line] ? 0 : HeadingLevel(map.LineText(line));
        }

        // Numbers count from the shallowest level present, so sections that start at ## get 1, 2 and not 0.1, 0.2.
        var baseLevel = levels.Where(level => level > 0).DefaultIfEmpty(1).Min();
        var counters = new int[7];
        var headings = new List<(int Line, int[] Number, string Title, int[]? Old, int OldLength)>();
        for (var line = 0; line < map.LineCount; line++)
        {
            var level = levels[line];
            if (level == 0)
            {
                continue;
            }

            Array.Clear(counters, level + 1, counters.Length - level - 1);
            for (var parent = baseLevel; parent < level; parent++)
            {
                // A skipped level counts as present instead of producing a 0 component.
                counters[parent] = Math.Max(counters[parent], 1);
            }

            counters[level]++;
            var number = counters[baseLevel..(level + 1)];
            var title = map.LineText(line).TrimStart()[level..].TrimStart();
            headings.Add((line, number, title, LeadingNumber(title, number.Length, out var oldLength), oldLength));
        }

        // In a note numbered before, every title that starts with a digit has a number of the generated form and a top
        // heading is 1: all those numbers are replaced, also after sections moved or were deleted. Otherwise only numbers
        // at most one above the new ones are, so titles like "2024 review" or "3 reasons" keep their own numbers.
        var numbered = headings.TrueForAll(heading => heading.Old is not null || heading.Title.Length == 0 || !char.IsAsciiDigit(heading.Title[0])) &&
                       headings.Exists(heading => heading.Number.Length == 1 && heading.Old is [1]);
        var rebuilt = new System.Text.StringBuilder(text.Length + 64);
        var next = 0;
        for (var line = 0; line < map.LineCount; line++)
        {
            var raw = map.LineText(line);
            if (next < headings.Count && headings[next].Line == line)
            {
                var (_, number, title, old, oldLength) = headings[next++];
                if (old is not null && (numbered || Enumerable.Range(0, old.Length).All(part => old[part] <= number[part] + 1)))
                {
                    title = title[oldLength..].TrimStart();
                }

                rebuilt.Append('#', levels[line]).Append(' ').AppendJoin('.', number);
                if (title.Length > 0)
                {
                    rebuilt.Append(' ').Append(title);
                }
            }
            else
            {
                rebuilt.Append(raw);
            }

            var span = map.LineSpan(line);
            rebuilt.Append(text, span.Start + raw.Length, span.Length - raw.Length);
        }

        return new EditResult(rebuilt.ToString(), 0, 0);
    }

    /// <summary>
    /// The number this command writes, at the start of <paramref name="title"/>: <paramref name="components"/> dotted parts
    /// without leading zeros, an optional final dot, then a space or the end. Null when the title does not start with one.
    /// </summary>
    private static int[]? LeadingNumber(string title, int components, out int length)
    {
        length = 0;
        var values = new int[components];
        var i = 0;
        for (var part = 0; part < components; part++)
        {
            if (part > 0)
            {
                if (i >= title.Length || title[i] != '.')
                {
                    return null;
                }

                i++;
            }

            var digits = i;
            while (i < title.Length && char.IsAsciiDigit(title[i]) && i - digits < 9)
            {
                i++;
            }

            if (i == digits || title[digits] == '0')
            {
                return null;
            }

            values[part] = int.Parse(title.AsSpan(digits, i - digits), System.Globalization.CultureInfo.InvariantCulture);
        }

        if (i < title.Length && title[i] == '.')
        {
            i++;
        }

        if (i < title.Length && title[i] != ' ')
        {
            return null;
        }

        length = i;
        return values;
    }

    /// <summary>
    /// Renumbers each ordered list from its first number, keeping its delimiter. Continuation lines,
    /// indented code and blank lines inside items keep the list open; a margin paragraph after a blank
    /// line, a margin heading, rule, quote or fence, or a bullet at the same depth end it.
    /// </summary>
    private static string RenumberOrderedLists(string text)
    {
        var map = new LineMap(text);
        var lines = Lines(map);
        var counters = new Dictionary<int, (int Next, char Delimiter)>();
        var codeLines = MarkdownFence.CodeLines(map);
        var previousBlank = true;
        static bool Indented(string line) => line.Length > 0 && line[0] is ' ' or '\t';
        void DropFrom(int depth)
        {
            foreach (var key in counters.Keys.Where(key => key >= depth).ToList()) counters.Remove(key);
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (codeLines[i])
            {
                if ((i == 0 || !codeLines[i - 1]) && !Indented(line)) counters.Clear();
                previousBlank = false;
                continue;
            }

            if (line.Trim().Length == 0)
            {
                previousBlank = true;
                continue;
            }

            var isItem = TryListPrefix(line, out var indent, out var marker, out var rest, out var number);
            if (!isItem)
            {
                // A heading, rule or quote at the margin ends the list; other text is a lazy continuation.
                if (!Indented(line) && (previousBlank || HeadingLevel(line) > 0 || IsThematicBreak(line) || line.StartsWith('>'))) counters.Clear();
                previousBlank = false;
                continue;
            }

            var depth = indent.Length;
            if (number is null)
            {
                DropFrom(depth);
                previousBlank = false;
                continue;
            }

            DropFrom(depth + 1);
            var delimiter = marker.TrimEnd()[^1];
            if (!counters.TryGetValue(depth, out var state) || state.Delimiter != delimiter)
            {
                state = (number.Value, delimiter);
            }

            lines[i] = indent + state.Next + delimiter + " " + rest;
            counters[depth] = (state.Next + 1, delimiter);
            previousBlank = false;
        }

        return string.Join(PreferredNewline(text), lines);
    }

    /// <summary>
    /// Lines that text commands must not rewrite: code (fenced, also unclosed, and indented), the front matter
    /// and, when <paramref name="html"/> is set, raw HTML blocks. Without <paramref name="quoted"/>, code and HTML inside
    /// a block quote are left out: the first '>' of their lines is the quote's marker.
    /// </summary>
    private static bool[] ProtectedLines(string text, LineMap map, bool html = true, bool quoted = true)
    {
        var result = Array.ConvertAll(MarkdownFence.QuoteDepths(map), depth => quoted ? depth >= 0 : depth == 0);
        if (FrontMatter.TryLocate(text, out _, out _, out var bodyStart))
        {
            var last = map.LineOfOffset(Math.Max(0, bodyStart - 1));
            for (var i = 0; i <= last && i < result.Length; i++) result[i] = true;
        }

        // The parser also finds indented code, code nested in lists and quotes, and HTML blocks.
        foreach (var block in Markdig.Markdown.Parse(text, PipelineFactory.Export).Descendants<LeafBlock>())
        {
            if (block is not CodeBlock && !(html && block is HtmlBlock) || !quoted && InQuote(block))
            {
                continue;
            }

            var last = map.LineOfOffset(Math.Max(block.Span.Start, block.Span.End));
            for (var i = map.LineOfOffset(block.Span.Start); i <= last && i < result.Length; i++) result[i] = true;
        }

        return result;
    }

    private static bool InQuote(Block block)
    {
        for (var parent = block.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is QuoteBlock)
            {
                return true;
            }
        }

        return false;
    }

    public static EditResult JoinLines(string text, int start, int length)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var (first, last) = SelectedLines(map, start, length);
        // As in MoveLines, the empty line that LineMap reports after a final newline is not a line to join.
        var lastLine = text.Length > 0 && text[^1] is '\r' or '\n' ? map.LineCount - 2 : map.LineCount - 1;
        if (first == last && last < lastLine)
        {
            last++;
        }

        var protectedLines = ProtectedLines(text, map);
        if (Enumerable.Range(first, last - first + 1).Any(line => protectedLines[line]))
        {
            return new EditResult(text, start, length);
        }

        // The joined line keeps the first line's indentation, so a nested item stays nested.
        var parts = Lines(map).Skip(first).Take(last - first + 1).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var firstText = map.LineText(first);
        var indent = firstText.Trim().Length > 0 ? firstText[..(firstText.Length - firstText.TrimStart().Length)] : string.Empty;
        var (rebuilt, blockStart, blockLength) = SpliceLines(text, map, first, last, [indent + string.Join(' ', parts)]);
        return new EditResult(rebuilt, blockStart, blockLength);
    }

    public static EditResult ReflowParagraph(string text, int start, int length)
        => ReflowParagraph(text, start, length, 80);

    public static EditResult ReflowParagraph(string text, int start, int length, int width)
    {
        text ??= string.Empty;
        width = width <= 0 ? 80 : width;
        (start, length) = Clamp(text, start, length);
        if (text.Length == 0)
        {
            return new EditResult(text, start, length);
        }

        // Only a top-level paragraph is rewrapped: the parser keeps lists, quotes, headings, tables, code,
        // HTML and front matter out of it, also when they follow a paragraph line without a blank line.
        var map = new LineMap(text);
        var line = map.LineOfOffset(start);
        var paragraph = Markdig.Markdown.Parse(text, PipelineFactory.Export).OfType<ParagraphBlock>()
            .FirstOrDefault(block => map.LineOfOffset(block.Span.Start) <= line && line <= map.LineOfOffset(block.Span.End));
        if (paragraph is null)
        {
            return new EditResult(text, start, length);
        }

        var first = map.LineOfOffset(paragraph.Span.Start);
        var last = map.LineOfOffset(paragraph.Span.End);
        var firstText = map.LineText(first);
        var indent = firstText[..(firstText.Length - firstText.TrimStart().Length)];
        var words = string.Join(' ', Lines(map).Skip(first).Take(last - first + 1).Select(item => item.Trim()));
        var wrapped = WrapWords(words, Math.Max(1, width - indent.Length)).Select(item => indent + item).ToList();
        if (wrapped.Count == 0)
        {
            return new EditResult(text, start, length);
        }

        var (rebuilt, blockStart, blockLength) = SpliceLines(text, map, first, last, wrapped);
        return new EditResult(rebuilt, blockStart, blockLength);
    }

    private static IReadOnlyList<string> WrapWords(string paragraph, int width)
    {
        var words = paragraph.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var word in words)
        {
            if (current.Length == 0)
            {
                current.Append(word);
                continue;
            }

            // At the start of a line these words would begin a list, quote, heading, fence or setext underline.
            if (current.Length + 1 + word.Length <= width || StartsBlock(word))
            {
                current.Append(' ').Append(word);
                continue;
            }

            lines.Add(current.ToString());
            current.Clear();
            current.Append(word);
        }

        if (current.Length > 0)
        {
            lines.Add(current.ToString());
        }

        return lines;
    }

    private static bool IsThematicBreak(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length < 3 || trimmed[0] is not ('-' or '*' or '_'))
        {
            return false;
        }

        var marks = 0;
        foreach (var c in trimmed)
        {
            if (c == trimmed[0]) marks++;
            else if (c is not (' ' or '\t')) return false;
        }

        return marks >= 3;
    }

    private static bool StartsBlock(string word)
    {
        if (word is "+" || word[0] is '>' || word.StartsWith("```", StringComparison.Ordinal) || word.StartsWith("~~~", StringComparison.Ordinal))
        {
            return true;
        }

        if (word.All(static c => c is '#') && word.Length <= 6 || word.All(static c => c is '=') || word.All(static c => c is '-') ||
            word.All(static c => c is '*') || word.All(static c => c is '_'))
        {
            return true;
        }

        if (word.Length is >= 2 and <= 10 && word[^1] is '.' or ')' && word[..^1].All(char.IsAsciiDigit))
        {
            return true;
        }

        return word.Length > 1 && word[0] == '<' && (char.IsAsciiLetter(word[1]) || word[1] is '/' or '!' or '?');
    }

    public static EditResult ChangeCase(string text, int start, int length, bool upper)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        if (length == 0)
        {
            var (wordStart, wordLength) = CurrentWord(text, start);
            start = wordStart;
            length = wordLength;
        }

        if (length == 0)
        {
            return new EditResult(text, start, 0);
        }

        var selected = text.Substring(start, length);
        var updated = CaseOutsideCode(selected, value => upper ? value.ToUpperInvariant() : value.ToLowerInvariant());
        return Replace(text, start, length, updated, start, updated.Length);
    }

    public static EditResult ApplyTypographer(string text)
    {
        text ??= string.Empty;
        var map = new LineMap(text);
        var builder = new System.Text.StringBuilder(text.Length);
        var protectedLines = ProtectedLines(text, map);
        var comments = HtmlComments(text);
        var comment = 0;
        for (var i = 0; i < map.LineCount; i++)
        {
            var line = map.LineText(i);
            var (lineStart, spanLength) = map.LineSpan(i);
            var ending = text.Substring(lineStart + line.Length, spanLength - line.Length);
            // Rules, setext underlines and table delimiter rows: their dashes are syntax, not prose.
            var structural = line.Trim().All(c => c is '-' or '=' or '*' or '_' or '|' or ':' or ' ' or '\t');
            if (!protectedLines[i] && !structural)
            {
                while (comment < comments.Count && comments[comment].End <= lineStart)
                {
                    comment++;
                }

                var masks = new List<(int Start, int End)>();
                for (var c = comment; c < comments.Count && comments[c].Start < lineStart + line.Length; c++)
                {
                    masks.Add((Math.Max(0, comments[c].Start - lineStart), Math.Min(line.Length, comments[c].End - lineStart)));
                }

                line = ApplyTypographerLine(line, masks);
            }

            builder.Append(line).Append(ending);
        }

        return new EditResult(builder.ToString(), 0, 0);
    }

    /// <summary>Closed HTML comments, which may span lines inside a paragraph.</summary>
    private static List<(int Start, int End)> HtmlComments(string text)
    {
        var comments = new List<(int Start, int End)>();
        var index = 0;
        while ((index = text.IndexOf("<!--", index, StringComparison.Ordinal)) >= 0)
        {
            var close = text.IndexOf("-->", index + 4, StringComparison.Ordinal);
            if (close < 0)
            {
                break;
            }

            comments.Add((index, close + 3));
            index = close + 3;
        }

        return comments;
    }

    /// <summary>
    /// Markup whose quotes and dashes are syntax: code spans, comments, tags, autolinks, URLs, link destinations and
    /// titles, wikilinks, inline math and link reference definitions.
    /// </summary>
    [System.Text.RegularExpressions.GeneratedRegex(
        @"(`+).*?\1|<!--.*?-->|</?[A-Za-z][^<>]*>|<[^<>\s]+>|https?://\S+|\]\([^)]*\)|\[\[[^\]]*\]\]|\$[^$]+\$|^ {0,3}\[[^\]]+\]:.*",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant, 50)]
    private static partial System.Text.RegularExpressions.Regex TypographerMarkup();

    private static string ApplyTypographerLine(string line, List<(int Start, int End)> masks)
    {
        var masked = new bool[line.Length];
        foreach (var (from, to) in masks)
        {
            Array.Fill(masked, true, from, Math.Max(0, to - from));
        }

        try
        {
            foreach (System.Text.RegularExpressions.Match match in TypographerMarkup().Matches(line))
            {
                Array.Fill(masked, true, match.Index, match.Length);
            }
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return line;
        }

        var builder = new System.Text.StringBuilder(line.Length);
        var opening = true;
        for (var start = 0; start < line.Length;)
        {
            var end = start;
            while (end < line.Length && masked[end] == masked[start])
            {
                end++;
            }

            if (masked[start])
            {
                builder.Append(line, start, end - start);
            }
            else
            {
                var prose = line[start..end].Replace("---", "—", StringComparison.Ordinal)
                    .Replace("...", "…", StringComparison.Ordinal)
                    .Replace("--", "–", StringComparison.Ordinal);
                AppendSmartQuotes(builder, prose, ref opening);
            }

            start = end;
        }

        return builder.ToString();
    }

    private static void AppendSmartQuotes(System.Text.StringBuilder builder, string prose, ref bool opening)
    {
        foreach (var ch in prose)
        {
            if (ch is '"')
            {
                builder.Append(opening ? '“' : '”');
                opening = !opening;
                continue;
            }

            if (ch is '\'')
            {
                var prev = builder.Length == 0 ? ' ' : builder[^1];
                builder.Append(char.IsLetterOrDigit(prev) ? '’' : '‘');
                continue;
            }

            builder.Append(ch);
        }
    }
}
