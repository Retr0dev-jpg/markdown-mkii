using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Storage;
/// <summary>Source spans from the Markdown parser exclude code and escaped examples.</summary>
public sealed record MarkdownReference(string Target, string Label, int Start, int Length, int Line, bool Image, bool Wiki, bool Embed)
{
    public string ReplaceWith(string target)
    {
        if (!Wiki)
            return Destination(target);
        var label = Label.Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]");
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
        }

        return result.DistinctBy(r => (r.Start, r.Length)).ToArray();
    }
}
