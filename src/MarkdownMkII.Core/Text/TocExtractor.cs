using Markdig.Renderers.Html;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

public sealed record OutlineNode(int Level, string Title, string Id, int SourceLine, int SourceEndLine)
{
    /// <summary>The heading's own last line: the underline of a Setext heading, otherwise <see cref="SourceLine"/>.</summary>
    public int TitleEndLine { get; init; } = SourceLine;

    /// <summary>True for a heading inside a block quote or list item, whose section ends with that block.</summary>
    public bool Nested { get; init; }
}

public static class TocExtractor
{
    public static IReadOnlyList<OutlineNode> Extract(string markdown)
    {
        markdown ??= string.Empty;
        var document = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview);
        var lines = new LineMap(markdown);
        return Extract(document, lines.LineCount, lines);
    }

    public static IReadOnlyList<OutlineNode> Extract(MarkdownDocument document, int lineCount = 0, LineMap? sourceLines = null)
    {
        var nodes = new List<OutlineNode>();
        var limits = new List<int>();
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            var title = InlineText(heading.Inline);
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var id = heading.TryGetAttributes()?.Id ?? title;
            // Markdig reports a Setext heading's underline as HeadingBlock.Line.
            var sourceLine = sourceLines?.LineOfOffset(heading.Span.Start)
                ?? Math.Max(0, heading.Line - (heading.IsSetext ? 1 : 0));
            var titleEnd = Math.Max(sourceLine, sourceLines?.LineOfOffset(heading.Span.End) ?? heading.Line);
            nodes.Add(new OutlineNode(heading.Level, title, id, sourceLine, titleEnd)
            {
                TitleEndLine = titleEnd,
                Nested = heading.Parent is not (null or MarkdownDocument),
            });
            limits.Add(heading.Parent is null or MarkdownDocument ? -1 : LastLine(heading.Parent, sourceLines));
        }

        AssignSections(nodes, limits, lineCount);
        return nodes;
    }

    private static int LastLine(ContainerBlock container, LineMap? lines)
    {
        if (lines is null)
        {
            return int.MaxValue;
        }

        var end = container.Span.End;
        foreach (var child in container.Descendants<Block>())
        {
            end = Math.Max(end, child.Span.End);
        }

        return lines.LineOfOffset(end);
    }

    public static (int StartLine, int EndLine)? RangeAt(IReadOnlyList<OutlineNode> outline, int line)
    {
        OutlineNode? best = null;
        foreach (var node in outline)
        {
            if (line < node.SourceLine || line > node.SourceEndLine)
            {
                continue;
            }

            if (best is null || node.Level >= best.Level)
            {
                best = node;
            }
        }

        return best is null ? null : (best.SourceLine, best.SourceEndLine);
    }

    public static IReadOnlyList<string> Breadcrumb(IReadOnlyList<OutlineNode> outline, int line)
    {
        if (outline is null || outline.Count == 0)
        {
            return [];
        }

        return outline
            .Where(node => line >= node.SourceLine && line <= node.SourceEndLine)
            .Select(node => node.Title)
            .ToList();
    }

    /// <summary>
    /// A section runs to the next heading of the same or a higher level. A heading inside a quote or list item
    /// (limit at least 0) stops at the end of that block, and only top-level headings end a top-level section.
    /// </summary>
    private static void AssignSections(List<OutlineNode> nodes, List<int> limits, int lineCount)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            var nested = limits[i] >= 0;
            var title = nodes[i].TitleEndLine;
            var end = nested ? Math.Max(title, limits[i]) : Math.Max(title, lineCount - 1);
            for (var j = i + 1; j < nodes.Count; j++)
            {
                if (nested && nodes[j].SourceLine > end)
                {
                    break;
                }

                if (nodes[j].Level <= nodes[i].Level && (nested || limits[j] < 0))
                {
                    end = Math.Max(title, nodes[j].SourceLine - 1);
                    break;
                }
            }

            nodes[i] = nodes[i] with { SourceEndLine = end };
        }
    }

    private static string InlineText(Markdig.Syntax.Inlines.ContainerInline? inline)
    {
        if (inline is null)
        {
            return string.Empty;
        }

        var builder = new System.Text.StringBuilder();
        foreach (var child in inline)
        {
            Append(child, builder);
        }

        // The lines of a Setext heading reach the inline text with their line breaks.
        return builder.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').ToString().Trim();
    }

    private static void Append(Markdig.Syntax.Inlines.Inline inline, System.Text.StringBuilder builder)
    {
        switch (inline)
        {
            case Markdig.Syntax.Inlines.LiteralInline literal:
                builder.Append(literal.Content);
                break;
            case Markdig.Syntax.Inlines.CodeInline code:
                builder.Append(code.Content);
                break;
            case Markdig.Syntax.Inlines.HtmlEntityInline entity:
                builder.Append(entity.Transcoded.ToString());
                break;
            case Markdig.Extensions.Mathematics.MathInline math:
                builder.Append(math.Content.ToString());
                break;
            case Markdig.Syntax.Inlines.AutolinkInline autolink:
                builder.Append(autolink.Url);
                break;
            case Markdig.Syntax.Inlines.LineBreakInline:
                builder.Append(' ');
                break;
            case Markdig.Syntax.Inlines.ContainerInline container:
                foreach (var child in container)
                {
                    Append(child, builder);
                }

                break;
        }
    }
}
