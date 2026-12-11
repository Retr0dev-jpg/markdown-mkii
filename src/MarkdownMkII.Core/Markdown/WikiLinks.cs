using System.Text;
using System.Text.RegularExpressions;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownMkII.Core.Markdown;

public readonly record struct WikiLinkHit(
    int Start,
    int Length,
    string Target,
    string Label,
    string? Heading,
    bool IsEmbed);

/// <summary>
/// Wikilink scanning and rewriting. Links come from the Markdown parser (<see cref="WikiLinkInlineParser"/>),
/// so text in code, and escaped brackets, are never read or changed, exactly as the preview shows them.
/// </summary>
public static class WikiLinks
{
    public static IEnumerable<WikiLinkHit> Find(string text)
        => Links(text).Select(link => new WikiLinkHit(link.Span.Start, link.Span.Length, link.Target, link.Text, link.Heading, link.IsEmbed));

    public static IReadOnlyList<WikiLinkHit> Find(MarkdownDocument document)
        => Links(document).Select(link => new WikiLinkHit(link.Span.Start, link.Span.Length, link.Target, link.Text, link.Heading, link.IsEmbed)).ToList();

    /// <summary>
    /// The URL fragment for a wikilink heading: the id Markdig gives that heading (GitHub style), so links also work in
    /// exported HTML; a <c>^block</c> reference, or a heading with no letters or digits, stays as written.
    /// </summary>
    internal static string HeadingFragment(string heading)
    {
        if (heading.StartsWith('^'))
        {
            return heading;
        }

        var slug = LinkHelper.UrilizeAsGfm(heading.Trim());
        return slug.Length > 0 ? slug : heading;
    }

    private static IReadOnlyList<WikiLinkInline> Links(string text)
        // Most text has no wikilink, and parsing it would only cost time.
        => string.IsNullOrEmpty(text) || !text.Contains("[[", StringComparison.Ordinal)
            ? []
            : Links(Markdig.Markdown.Parse(text, PipelineFactory.Preview));

    private static IReadOnlyList<WikiLinkInline> Links(MarkdownDocument document)
        => document.Descendants<WikiLinkInline>().OrderBy(link => link.Span.Start).ToList();

    /// <summary>Replaces each link span whose <paramref name="replace"/> result is not null.</summary>
    private static string Rewrite<T>(string text, IEnumerable<T> links, Func<T, string?> replace)
        where T : Inline
    {
        var builder = new StringBuilder(text.Length);
        var cursor = 0;
        var changed = false;
        foreach (var link in links)
        {
            var replacement = replace(link);
            if (replacement is null || link.Span.Start < cursor)
            {
                continue;
            }

            builder.Append(text, cursor, link.Span.Start - cursor).Append(replacement);
            cursor = link.Span.End + 1;
            changed = true;
        }

        return changed ? builder.Append(text, cursor, text.Length - cursor).ToString() : text;
    }

    public static string RewriteHeading(string text, string noteTarget, string oldHeading, string newHeading)
    {
        text ??= string.Empty;
        noteTarget = (noteTarget ?? string.Empty).Trim();
        if (noteTarget.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            noteTarget = noteTarget[..^3];
        }

        oldHeading = (oldHeading ?? string.Empty).Trim();
        newHeading = (newHeading ?? string.Empty).Trim();
        if (oldHeading.Length == 0 ||
            newHeading.Length == 0 ||
            HeadingEquals(oldHeading, newHeading))
        {
            return text;
        }

        var next = Rewrite(text, Links(text), link =>
            link.Heading is not null && HeadingEquals(link.Heading, oldHeading) && TargetMatches(link.Target, noteTarget)
                ? ReplaceWikiHeading(text.Substring(link.Span.Start, link.Span.Length), newHeading)
                : null);

        try
        {
            next = Regex.Replace(
                next,
                @"(\]\()([^)#]*)#([^)]+)(\))",
                match =>
                {
                    var file = match.Groups[2].Value.Trim();
                    var fragment = match.Groups[3].Value.Trim();
                    if (!HeadingEquals(fragment, oldHeading) || !MarkdownTargetMatches(file, noteTarget))
                    {
                        return match.Value;
                    }

                    return match.Groups[1].Value + file + "#" + newHeading + match.Groups[4].Value;
                },
                RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(80));
        }
        catch (RegexMatchTimeoutException)
        {
        }

        return next;
    }

    /// <summary>Swaps the heading of a wikilink's source, keeping its target, alias and separator as written.</summary>
    private static string ReplaceWikiHeading(string source, string heading)
    {
        var open = source.IndexOf("[[", StringComparison.Ordinal) + 2;
        var close = source.Length - 2;
        var pipe = source.IndexOf('|', open, close - open);
        var end = pipe < 0 ? close : pipe > open && source[pipe - 1] == '\\' ? pipe - 1 : pipe;
        var hash = source.IndexOf('#', open, end - open);
        var region = source[(hash + 1)..end];
        var lead = region.Length - region.TrimStart().Length;
        var trail = region.Length - region.TrimEnd().Length;
        return source[..(hash + 1 + lead)] + heading + source[(end - trail)..];
    }

    private static bool HeadingEquals(string left, string right)
        => string.Equals(left, right, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(
               MarkdownMkII.Core.Text.MarkdownEditing.HeadingAnchor(left),
               MarkdownMkII.Core.Text.MarkdownEditing.HeadingAnchor(right),
               StringComparison.OrdinalIgnoreCase);

    private static bool TargetMatches(string target, string noteTarget)
    {
        if (noteTarget.Length == 0)
        {
            return target.Length == 0;
        }

        return string.Equals(target, noteTarget, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(Path.GetFileNameWithoutExtension(target.Replace('\\', '/')), noteTarget, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MarkdownTargetMatches(string file, string noteTarget)
    {
        if (noteTarget.Length == 0)
        {
            return file.Length == 0;
        }

        var fileName = (file ?? string.Empty).Replace('\\', '/');
        var stem = Path.GetFileNameWithoutExtension(fileName);
        return string.Equals(stem, noteTarget, StringComparison.OrdinalIgnoreCase) ||
               fileName.EndsWith(noteTarget + ".md", StringComparison.OrdinalIgnoreCase);
    }

    public static WikiLinkHit? AtCaret(string text, int caret)
    {
        foreach (var hit in Find(text))
        {
            if (caret >= hit.Start && caret <= hit.Start + hit.Length)
            {
                return hit;
            }
        }

        return null;
    }

    public static (int Start, int Length, string Url)? MarkdownLinkAt(string text, int caret)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        try
        {
            foreach (Match match in Regex.Matches(
                         text,
                         @"\[[^\]]*\]\(([^)\s]+)\)",
                         RegexOptions.None,
                         TimeSpan.FromMilliseconds(80)))
            {
                if (caret >= match.Index && caret <= match.Index + match.Length)
                {
                    return (match.Index, match.Length, match.Groups[1].Value.Trim());
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
        }

        return null;
    }

    public static string ToMarkdownLinks(string text)
    {
        text ??= string.Empty;
        // The parser's URL already has the .md suffix (not for media) and the heading id.
        return Rewrite(text, Links(text), link => link.IsEmbed
            ? null
            : "[" + EscapeLabel(link.Alias ?? (link.Target.Length == 0 ? link.Heading! : link.Target)) + "](" + Destination(link.Url ?? string.Empty) + ")");
    }

    /// <summary>A CommonMark link destination for <paramref name="url"/>: note names with spaces or parentheses need angle brackets.</summary>
    private static string Destination(string url)
    {
        url = url.Replace("\\", "\\\\", StringComparison.Ordinal);
        return url.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch) || ch is '(' or ')' or '<' or '>')
            ? "<" + url.Replace("<", "\\<", StringComparison.Ordinal).Replace(">", "\\>", StringComparison.Ordinal) + ">"
            : url;
    }

    private static string EscapeLabel(string label)
        => label.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal);

    public static string ToWikilinks(string text)
    {
        text ??= string.Empty;
        try
        {
            return Regex.Replace(
                text,
                @"\[([^\]]+)\]\(([^)\s]+\.md)(#[^)\s]+)?\)",
                match =>
                {
                    var label = match.Groups[1].Value.Trim();
                    var file = match.Groups[2].Value.Trim();
                    var heading = match.Groups[3].Success ? match.Groups[3].Value.Trim().TrimStart('#') : string.Empty;
                    var stem = file.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? file[..^3] : file;
                    stem = stem.Replace('\\', '/');
                    if (stem.StartsWith("./", StringComparison.Ordinal))
                    {
                        stem = stem[2..];
                    }
                    var inner = heading.Length > 0 ? stem + "#" + heading : stem;
                    if (string.Equals(label, stem, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(label, inner, StringComparison.OrdinalIgnoreCase))
                    {
                        return "[[" + inner + "]]";
                    }

                    return "[[" + inner + "|" + label + "]]";
                },
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(250));
        }
        catch (RegexMatchTimeoutException)
        {
            return text;
        }
    }

    public static string Unwrap(string text)
    {
        text ??= string.Empty;
        return Rewrite(text, Links(text), link => link.IsEmbed ? null : link.Text);
    }
}
