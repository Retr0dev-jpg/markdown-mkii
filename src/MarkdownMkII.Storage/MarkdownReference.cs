using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Storage;
/// <summary>Source spans from the Markdown parser exclude code and escaped examples.</summary>
public sealed partial record MarkdownReference(string Target, string Label, int Start, int Length, int Line, bool Image, bool Wiki, bool Embed)
{
    /// <summary>A CommonMark autolink (<c>&lt;scheme:...&gt;</c>); its span includes the angle brackets.</summary>
    public bool Autolink { get; init; }

    public string ReplaceWith(string target)
    {
        var label = Label.Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]");
        if (Autolink)
            return AutolinkTarget().IsMatch(target) ? "<" + target + ">" : "[" + label + "](" + Destination(target) + ")";
        if (!Wiki)
            return Destination(target);
        if (Embed && !Image && !target.StartsWith("attachment:", StringComparison.OrdinalIgnoreCase))
            return "![[" + target + "|" + Label + "]]";
        return (Image || Embed ? "!" : "") + "[" + label + "](" + Destination(target) + ")";
    }

    // A bare destination ends at a space or an unbalanced parenthesis; <...> keeps such targets one link.
    private static string Destination(string target)
    {
        var depth = 0;
        foreach (var c in target)
        {
            if (c <= ' ' || c is '<' or '>' or '\\' or '\u007f' || c == ')' && --depth < 0)
                return "<" + target.Replace("\\", "\\\\").Replace("<", "\\<").Replace(">", "\\>").Replace("\r", "%0D").Replace("\n", "%0A") + ">";
            if (c == '(')
                depth++;
        }

        return target.Length == 0 || depth != 0 ? "<" + target + ">" : target;
    }

    public static IReadOnlyList<MarkdownReference> Parse(string markdown)
    {
        var document = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview);
        var result = new List<MarkdownReference>();
        foreach (var block in document.Descendants<LeafBlock>())
        {
            if (block.Inline is null)
                continue;
            foreach (var link in block.Inline.Descendants<LinkInline>())
            {
                if (string.IsNullOrEmpty(link.Url))
                    continue;
                var start = link.Span.Start;
                if (start < 0 || link.Span.End >= markdown.Length)
                    continue;
                // An ordinary link whose label starts with '[' is not a WikiLinkInline. The parser's target leaves out
                // the "\|" separator Obsidian writes inside tables, and the spaces around '#'.
                var wikiLink = link as WikiLinkInline;
                var wiki = wikiLink is not null;
                var embed = wikiLink?.IsEmbed == true;
                var target = link.Url;
                var span = link.UrlSpan;
                if (wikiLink is not null)
                {
                    target = wikiLink.Heading is null ? wikiLink.Target : wikiLink.Target + "#" + wikiLink.Heading;
                    span = link.Span;
                }
                else if (span.Start < 0 || span.End >= markdown.Length || span.Length == 0 || !markdown.AsSpan(span.Start, span.Length).SequenceEqual(link.Url.AsSpan()))
                {
                    // URLs with escapes can differ from their source; valid nonempty URL spans are still safe.
                    if (span.Start <= 0 || span.End >= markdown.Length)
                        continue;
                }

                result.Add(new(target, string.Concat(link.Descendants<LiteralInline>().Select(l => l.Content.ToString())), span.Start, span.Length, link.Line, link.IsImage, wiki, embed));
            }

            // The preview makes <scheme:...> clickable, so attachment and note links written this way count as uses.
            foreach (var autolink in block.Inline.Descendants<AutolinkInline>())
            {
                var start = autolink.Span.Start;
                var length = autolink.Span.Length;
                if (autolink.IsEmail || string.IsNullOrEmpty(autolink.Url) || start < 0 || start + length > markdown.Length || length != autolink.Url.Length + 2
                    || markdown[start] != '<' || !markdown.AsSpan(start + 1, autolink.Url.Length).SequenceEqual(autolink.Url.AsSpan()))
                    continue;
                result.Add(new(autolink.Url, autolink.Url, start, length, autolink.Line, false, false, false) { Autolink = true });
            }
        }

        return result.DistinctBy(r => (r.Start, r.Length)).ToArray();
    }

    // CommonMark autolink destination: a 2-32 character scheme, a colon, then no space, '<', '>' or control character.
    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]{1,31}:[^\s<>\x00-\x1F\x7F]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex AutolinkTarget();
}
