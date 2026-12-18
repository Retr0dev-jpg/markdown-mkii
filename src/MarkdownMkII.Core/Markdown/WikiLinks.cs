using System.Text;
using Markdig.Extensions.Yaml;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownMkII.Core.Text;
using LinkResolver = MarkdownMkII.Core.Preview.LinkResolver;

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
        => Links(text).Select(Hit);

    public static IReadOnlyList<WikiLinkHit> Find(MarkdownDocument document)
        => Links(document).Select(Hit).ToList();

    /// <summary>
    /// The <c>![[note]]</c> embeds of other notes, not media or the note's own sections. The archive preview asks on
    /// every refresh, on the UI thread, so text without <c>![[</c> is not parsed.
    /// </summary>
    public static IEnumerable<WikiLinkHit> NoteEmbeds(string text)
        => string.IsNullOrEmpty(text) || !text.Contains("![[", StringComparison.Ordinal)
            ? []
            : Find(text).Where(hit => hit.IsEmbed && hit.Target.Length > 0 && !WikiIndex.IsMediaTarget(hit.Target));

    private static WikiLinkHit Hit(WikiLinkInline link)
        => new(link.Span.Start, link.Span.Length, link.Target, link.Text, link.Heading, link.IsEmbed);

    /// <summary>
    /// Links in YAML front matter (<c>up: "[[Plan]]"</c>), which the parser keeps as data: each line is read as Markdown
    /// on its own, without its indentation, with spans in the note. Navigation and highlighting use them; conversions,
    /// embeds and the preview leave front matter alone.
    /// </summary>
    internal static IEnumerable<LinkInline> FrontMatterLinks(MarkdownDocument document)
    {
        if (document.Count == 0 || document[0] is not YamlFrontMatterBlock yaml)
        {
            yield break;
        }

        for (var i = 0; i < yaml.Lines.Count; i++)
        {
            var slice = yaml.Lines.Lines[i].Slice;
            var line = slice.ToString();
            var content = line.TrimStart();
            if (!content.Contains('['))
            {
                continue;
            }

            var offset = slice.Start + line.Length - content.Length;
            foreach (var link in Markdig.Markdown.Parse(content, PipelineFactory.Preview).Descendants<LinkInline>())
            {
                link.Span = new SourceSpan(link.Span.Start + offset, link.Span.End + offset);
                yield return link;
            }
        }
    }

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
        => Apply(text, links
            .Select(link => (link.Span, Text: replace(link)))
            .Where(edit => edit.Text is not null)
            .Select(edit => (edit.Span, edit.Text!)));

    /// <summary>Applies edits in source order; an edit that overlaps an earlier one is skipped.</summary>
    private static string Apply(string text, IEnumerable<(SourceSpan Span, string Text)> edits)
    {
        var builder = new StringBuilder(text.Length);
        var cursor = 0;
        var changed = false;
        foreach (var (span, replacement) in edits.OrderBy(edit => edit.Span.Start))
        {
            if (span.Start < cursor)
            {
                continue;
            }

            builder.Append(text, cursor, span.Start - cursor).Append(replacement);
            cursor = span.End + 1;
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
            HeadingEquals(oldHeading, newHeading) ||
            !text.Contains('#'))
        {
            return text;
        }

        var slug = LinkHelper.UrilizeAsGfm(newHeading);
        var edits = new List<(SourceSpan Span, string Text)>();
        foreach (var (link, heading) in HeadingLinks(text, Markdig.Markdown.Parse(text, PipelineFactory.Preview), noteTarget))
        {
            // A heading id (as written by the table of contents) becomes the new heading's id, any other link the new title.
            if (HeadingEquals(heading, oldHeading) &&
                Retarget(text, link, link is not WikiLinkInline && IsHeadingId(heading) && slug.Length > 0 ? slug : newHeading) is { } edit)
            {
                edits.Add(edit);
            }
        }

        return Apply(text, edits);
    }

    /// <summary>
    /// Updates the links of a note to its own heading on <paramref name="line"/>, renamed from <paramref name="oldHeading"/>
    /// in <paramref name="before"/> to <paramref name="newHeading"/> in <paramref name="after"/>. Each link is resolved
    /// against the old headings as the preview resolves it (<see cref="WikiIndex.FindHeading"/>) and stays on the heading
    /// it named: a link to the renamed heading gets the new title, or the new id when written as an id; a link the rename
    /// would move to another heading, because repeated ids are numbered again ("notes-1" becoming "notes") or a title is
    /// now shared, gets the new id of its heading.
    /// </summary>
    internal static string RewriteHeading(string before, string after, int line, string oldHeading, string newHeading)
    {
        var old = TocExtractor.Extract(before);
        var renamed = Enumerable.Range(0, old.Count).FirstOrDefault(i => old[i].SourceLine == line, -1);
        if (renamed < 0)
        {
            return RewriteHeading(after, string.Empty, oldHeading, newHeading);
        }

        var document = Markdig.Markdown.Parse(after, PipelineFactory.Preview);
        var current = TocExtractor.Extract(document);
        // With as many headings as before, heading i is still heading i.
        var mapped = current.Count == old.Count;
        var newId = mapped ? current[renamed].Id : LinkHelper.UrilizeAsGfm(newHeading);
        int Named(string heading, bool idFirst) => mapped ? WikiIndex.FindHeading(current, heading, idFirst, (renamed, newHeading)) : -1;

        var edits = new List<(SourceSpan Span, string Text)>();
        foreach (var (link, heading) in HeadingLinks(after, document, string.Empty))
        {
            var idFirst = link is not WikiLinkInline;
            var target = WikiIndex.FindHeading(old, heading, idFirst, (renamed, oldHeading));
            string replacement;
            if (target == renamed)
            {
                replacement = idFirst && IsHeadingId(heading) && newId.Length > 0 ? newId : newHeading;
                // An earlier heading with the same title would take the link.
                if (mapped && replacement != newId && Named(idFirst ? replacement : WikiHeading(replacement), idFirst) != renamed)
                {
                    replacement = newId;
                }
            }
            else if (target >= 0 && mapped && Named(heading, idFirst) != target)
            {
                replacement = current[target].Id;
            }
            else
            {
                continue;
            }

            if (Retarget(after, link, replacement) is { } edit)
            {
                edits.Add(edit);
            }
        }

        return Apply(after, edits);
    }

    /// <summary>
    /// The heading links of a note to <paramref name="noteTarget"/> (empty for the note itself) with the heading each
    /// names; a ^ fragment names a block, never a heading, as in the preview.
    /// </summary>
    private static IEnumerable<(LinkInline Link, string Heading)> HeadingLinks(string text, MarkdownDocument document, string noteTarget)
    {
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (link is WikiLinkInline wiki)
            {
                if (wiki.Heading is not null && !IsBlockReference(wiki.Heading) && TargetMatches(wiki.Target, noteTarget))
                {
                    yield return (wiki, wiki.Heading);
                }

                continue;
            }

            var span = link.UrlSpan;
            var (path, fragment) = LinkResolver.SplitFragment(link.Url ?? string.Empty);
            if (link.IsAutoLink || string.IsNullOrEmpty(fragment) || span.Start < 0 || span.Length <= 0 || span.End >= text.Length)
            {
                continue;
            }

            var heading = Uri.UnescapeDataString(fragment);
            if (!IsBlockReference(heading) && MarkdownTargetMatches(Uri.UnescapeDataString(path), noteTarget))
            {
                yield return (link, heading);
            }
        }
    }

    /// <summary>
    /// The edit that points a heading link at <paramref name="heading"/>: a wikilink keeps its target, alias and
    /// separator; a Markdown link keeps its path and title, with angle brackets when the heading needs them.
    /// </summary>
    private static (SourceSpan Span, string Text)? Retarget(string text, LinkInline link, string heading)
    {
        if (link is WikiLinkInline wiki)
        {
            var written = WikiHeading(heading);
            return written.Length == 0 ? null : (wiki.Span, ReplaceWikiHeading(text.Substring(wiki.Span.Start, wiki.Span.Length), written));
        }

        var span = link.UrlSpan;
        var source = text.Substring(span.Start, span.Length);
        var pointy = source.Length >= 2 && source[0] == '<' && source[^1] == '>';
        var destination = pointy ? source[1..^1] : source;
        var hash = destination.LastIndexOf('#');
        if (hash < 0)
        {
            return null;
        }

        var fragment = heading.Replace("\\", "\\\\", StringComparison.Ordinal);
        return (span, !pointy && !fragment.Any(ch => char.IsWhiteSpace(ch) || ch is '(' or ')' or '<' or '>')
            ? destination[..hash] + "#" + fragment
            : "<" + destination[..hash] + "#" + fragment.Replace("<", "\\<", StringComparison.Ordinal).Replace(">", "\\>", StringComparison.Ordinal) + ">");
    }

    // GitHub-style ids ignore these characters too, so dropping them keeps the link on the same heading.
    private static string WikiHeading(string heading)
        => new string(heading.Where(ch => ch is not ('[' or ']' or '|')).ToArray()).Trim();

    // A ^ fragment names a block (the preview never reads it as a heading), so renaming a heading leaves it alone.
    private static bool IsBlockReference(string fragment) => fragment.TrimStart().StartsWith('^');

    private static bool IsHeadingId(string fragment)
        => fragment.Length > 0 && string.Equals(fragment, LinkHelper.UrilizeAsGfm(fragment), StringComparison.Ordinal);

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

    /// <summary>
    /// True when a link's heading names <paramref name="heading"/>. Ids collide ("C", "C#" and "C++" are all "c";
    /// emoji titles have none), so only a link written as an id is matched by id; otherwise the title must match.
    /// </summary>
    private static bool HeadingEquals(string linkHeading, string heading)
    {
        if (string.Equals(linkHeading, heading, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var id = LinkHelper.UrilizeAsGfm(heading);
        return id.Length > 0 && IsHeadingId(linkHeading) &&
               (string.Equals(linkHeading, id, StringComparison.Ordinal) ||
                string.Equals(linkHeading, MarkdownEditing.HeadingAnchor(heading), StringComparison.Ordinal));
    }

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

    /// <summary>The wikilink under the caret, in the body or in the front matter.</summary>
    public static WikiLinkHit? AtCaret(string text, int caret)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("[[", StringComparison.Ordinal))
        {
            return null;
        }

        var document = Markdig.Markdown.Parse(text, PipelineFactory.Preview);
        foreach (var link in Links(document).Concat(FrontMatterLinks(document).OfType<WikiLinkInline>()))
        {
            if (caret >= link.Span.Start && caret <= link.Span.Start + link.Span.Length)
            {
                return Hit(link);
            }
        }

        return null;
    }

    /// <summary>
    /// The innermost Markdown link or image under the caret, in the body or in the front matter; its URL is unescaped
    /// and without angle brackets.
    /// </summary>
    public static (int Start, int Length, string Url)? MarkdownLinkAt(string text, int caret)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        LinkInline? best = null;
        var document = Markdig.Markdown.Parse(text, PipelineFactory.Preview);
        foreach (var link in document.Descendants<LinkInline>().Concat(FrontMatterLinks(document)))
        {
            if (link is not WikiLinkInline && !link.IsAutoLink && !string.IsNullOrEmpty(link.Url) &&
                caret >= link.Span.Start && caret <= link.Span.End + 1 &&
                (best is null || link.Span.Length < best.Span.Length))
            {
                best = link;
            }
        }

        return best is null ? null : (best.Span.Start, best.Span.Length, best.Url!);
    }

    public static string ToMarkdownLinks(string text)
    {
        text ??= string.Empty;
        // The parser's URL already has the .md suffix (not for media) and the heading id.
        return Rewrite(text, Links(text), link => link.IsEmbed
            ? null
            : "[" + EscapeLabel(link.Alias ?? (link.Target.Length == 0 ? link.Heading! : link.Target)) + "](" + Destination(MarkdownUrl(link)) + ")");
    }

    /// <summary>
    /// The parser leaves a media fragment such as <c>#page=12</c> or <c>#t=60</c> out of the URL; a Markdown link keeps
    /// it as written, with the characters that would move or hide the fragment percent-encoded.
    /// </summary>
    private static string MarkdownUrl(WikiLinkInline link)
        => link.Heading is not null && link.Target.Length > 0 && WikiIndex.IsMediaTarget(link.Target)
            ? link.Url + "#" + link.Heading.Replace("#", "%23", StringComparison.Ordinal)
                .Replace("/", "%2F", StringComparison.Ordinal).Replace("\\", "%5C", StringComparison.Ordinal)
            : link.Url ?? string.Empty;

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

    /// <summary>Turns inline links to relative <c>.md</c> files into wikilinks; web, mail and network links, images and references stay.</summary>
    public static string ToWikilinks(string text)
    {
        text ??= string.Empty;
        if (!text.Contains("](", StringComparison.Ordinal))
        {
            return text;
        }

        var links = Markdig.Markdown.Parse(text, PipelineFactory.Preview).Descendants<LinkInline>()
            .Where(link => link is not WikiLinkInline && !link.IsImage && !link.IsAutoLink && link.Reference is null)
            .OrderBy(link => link.Span.Start);
        return Rewrite(text, links, ToWikilink);
    }

    private static string? ToWikilink(LinkInline link)
    {
        var (path, fragment) = LinkResolver.SplitFragment(link.Url ?? string.Empty);
        if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
            HasScheme(path) ||
            LocalPaths.IsNetworkPath(path) ||
            link.Descendants<LinkInline>().Any())
        {
            return null;
        }

        var stem = Uri.UnescapeDataString(path[..^3]).Replace('\\', '/');
        if (stem.StartsWith("./", StringComparison.Ordinal))
        {
            stem = stem[2..];
        }

        var heading = string.IsNullOrEmpty(fragment) ? null : Uri.UnescapeDataString(fragment).Trim();
        var label = string.Join(' ', PlainText(link).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        // A wikilink cannot hold these characters, so such a link stays as it is.
        if (stem.Length == 0 || stem.IndexOfAny(['#', '|', ']', '\r', '\n']) >= 0 ||
            heading?.IndexOfAny(['|', ']', '\r', '\n']) >= 0 || label.Contains(']'))
        {
            return null;
        }

        var inner = string.IsNullOrEmpty(heading) ? stem : stem + "#" + heading;
        return label.Length == 0 || string.Equals(label, inner, StringComparison.OrdinalIgnoreCase)
            ? "[[" + inner + "]]"
            : "[[" + inner + "|" + label + "]]";
    }

    /// <summary>True for <c>https:</c>, <c>mailto:</c>, <c>C:/</c> and other destinations with a colon before the first slash.</summary>
    private static bool HasScheme(string path)
    {
        var colon = path.IndexOf(':');
        var slash = path.IndexOfAny(['/', '\\']);
        return colon >= 0 && (slash < 0 || colon < slash);
    }

    private static string PlainText(ContainerInline container)
    {
        var builder = new StringBuilder();
        foreach (var inline in container.Descendants<Inline>())
        {
            switch (inline)
            {
                case LiteralInline literal:
                    builder.Append(literal.Content);
                    break;
                case CodeInline code:
                    builder.Append(code.Content);
                    break;
                case LineBreakInline:
                    builder.Append(' ');
                    break;
            }
        }

        return builder.ToString();
    }

    public static string Unwrap(string text)
    {
        text ??= string.Empty;
        return Rewrite(text, Links(text), link => link.IsEmbed ? null : link.Text);
    }
}
