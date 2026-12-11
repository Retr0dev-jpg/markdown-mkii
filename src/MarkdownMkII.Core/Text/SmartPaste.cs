using System.Text.RegularExpressions;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

/// <summary>
/// Turns pasted text into an edit: a URL becomes a link, delimited rows a table, and copied HTML its Markdown.
/// Where Markdown is literal (code, front matter, a link destination, a selected URL) the plain text goes in as is.
/// </summary>
public static partial class SmartPaste
{
    /// <param name="plain">The clipboard text.</param>
    /// <param name="converted">The clipboard HTML converted to Markdown, when there is any.</param>
    /// <param name="syntax">The parse of <paramref name="text"/>, when it is current.</param>
    public static EditResult Apply(string text, int start, int length, string plain, string? converted = null, MarkdownDocument? syntax = null)
    {
        text ??= string.Empty;
        plain ??= string.Empty;
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);
        var pasted = converted ?? plain;
        var link = MarkdownEditing.LooksLikeWebUrl(pasted);
        var table = string.Empty;
        var isTable = !link && MarkdownTables.TryFromDelimited(pasted, out table);
        if (!link && !isTable && converted is null || IsLiteral(text, start, length, syntax))
        {
            return MarkdownEditing.InsertText(text, start, length, plain);
        }

        return link
            ? MarkdownEditing.InsertLink(text, start, length, pasted.Trim())
            : MarkdownEditing.InsertText(text, start, length, isTable ? table : pasted);
    }

    /// <summary>Whether text pasted over this selection must stay exactly as typed.</summary>
    public static bool IsLiteral(string text, int start, int length, MarkdownDocument? syntax = null)
    {
        text ??= string.Empty;
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);
        if (length > 0 && MarkdownEditing.LooksLikeWebUrl(text.Substring(start, length)))
        {
            return true;
        }

        var lineStart = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
        var before = text[lineStart..start];
        if (InLinkDestination(before) || InCodeSpan(before) || InTag(before) || ReferenceDefinition().IsMatch(before))
        {
            return true;
        }

        // Fences are tracked by line as well: Markdig does not extend the span of a fence that is still open.
        var lines = new LineMap(text);
        var fenced = MarkdownFence.CodeLines(lines);
        if (fenced[lines.LineOfOffset(start)] || fenced[lines.LineOfOffset(start + length)] || InOpenFrontMatter(lines, start))
        {
            return true;
        }

        syntax ??= Markdig.Markdown.Parse(text, PipelineFactory.Preview);
        return InCodeBlock(syntax, start) || InCodeBlock(syntax, start + length);
    }

    /// <summary>After <c>](</c> with its parenthesis still open: the destination or title of a link or image.</summary>
    private static bool InLinkDestination(string before)
    {
        var open = before.LastIndexOf("](", StringComparison.Ordinal);
        if (open < 0)
        {
            return false;
        }

        var depth = 1;
        foreach (var character in before.AsSpan(open + 2))
        {
            if (character == '(')
            {
                depth++;
            }
            else if (character == ')' && --depth == 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>After a backtick run that no run of the same length closes.</summary>
    private static bool InCodeSpan(string before)
    {
        int? open = null;
        for (var i = 0; i < before.Length;)
        {
            if (before[i] != '`')
            {
                i++;
                continue;
            }

            var run = i;
            while (i < before.Length && before[i] == '`')
            {
                i++;
            }

            if (open is null)
            {
                open = i - run;
            }
            else if (open == i - run)
            {
                open = null;
            }
        }

        return open is not null;
    }

    /// <summary>Inside an autolink or an HTML tag: after <c>&lt;</c> with no <c>&gt;</c> yet.</summary>
    private static bool InTag(string before)
    {
        var open = before.LastIndexOf('<');
        if (open < 0 || before.IndexOf('>', open) >= 0)
        {
            return false;
        }

        return open == before.Length - 1 || char.IsAsciiLetter(before[open + 1]) || before[open + 1] is '/' or '!';
    }

    /// <summary>Front matter still being typed: the note starts with <c>---</c> and no closing line precedes the caret.</summary>
    private static bool InOpenFrontMatter(LineMap lines, int start)
    {
        var caretLine = lines.LineOfOffset(start);
        if (caretLine == 0 || lines.LineText(0).TrimEnd() != "---")
        {
            return false;
        }

        for (var line = 1; line < caretLine; line++)
        {
            if (lines.LineText(line).TrimEnd() is "---" or "...")
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Fenced, indented and math code, and closed YAML front matter (all <see cref="CodeBlock"/>).</summary>
    private static bool InCodeBlock(ContainerBlock container, int position)
    {
        foreach (var block in container)
        {
            if (position < block.Span.Start || position > block.Span.End + 1)
            {
                continue;
            }

            if (block is CodeBlock || block is ContainerBlock nested && InCodeBlock(nested, position))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"^ {0,3}\[[^\]]+\]:")]
    private static partial Regex ReferenceDefinition();
}
