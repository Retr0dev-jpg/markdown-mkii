using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Highlight;

public enum MarkdownSpanKind
{
    Heading,
    Emphasis,
    Strong,
    Code,
    CodeFence,
    Link,
    Image,
    Quote,
    ListMarker,
    TablePipe,
    FrontMatter,
    Strikethrough,
    TaskMarker,
    ThematicBreak,
    Math,
    WikiLink
}

public readonly record struct MarkdownSpan(int Start, int Length, MarkdownSpanKind Kind);

public static class MarkdownSpanClassifier
{
    /// <summary>
    /// Classifies source spans; for large files only block-level spans (headings, fences, math, breaks, front matter) are produced.
    /// </summary>
    public static IReadOnlyList<MarkdownSpan> Classify(string markdown, bool largeFile = false)
    {
        markdown ??= string.Empty;
        if (markdown.Length == 0)
        {
            return [];
        }

        var document = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview);
        return Classify(document, markdown, largeFile);
    }

    public static IReadOnlyList<MarkdownSpan> Classify(MarkdownDocument document, string markdown, bool largeFile = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        markdown ??= string.Empty;
        var spans = new List<MarkdownSpan>();

        foreach (var block in document.Descendants<Block>())
        {
            switch (block)
            {
                case YamlFrontMatterBlock yaml:
                    Add(spans, yaml.Span, MarkdownSpanKind.FrontMatter);
                    if (!largeFile)
                    {
                        // Go to definition follows these links, so they are colored over the front matter.
                        foreach (var link in WikiLinks.FrontMatterLinks(document))
                        {
                            Add(spans, link.Span, LinkKind(markdown, link));
                        }
                    }

                    break;
                case HeadingBlock heading:
                    Add(spans, heading.Span, MarkdownSpanKind.Heading);
                    break;
                case QuoteBlock quote:
                    if (!largeFile)
                    {
                        ClassifyQuoteMarkers(quote, markdown, spans);
                    }

                    break;
                case ListItemBlock item:
                    if (!largeFile)
                    {
                        ClassifyListMarker(item, markdown, spans);
                    }

                    break;
                case Markdig.Extensions.Mathematics.MathBlock:
                    Add(spans, block.Span, MarkdownSpanKind.Math);
                    break;
                case FencedCodeBlock fence:
                    Add(spans, fence.Span, MarkdownSpanKind.CodeFence);
                    break;
                case CodeBlock:
                    if (!largeFile)
                    {
                        Add(spans, block.Span, MarkdownSpanKind.Code);
                    }

                    break;
                case ThematicBreakBlock:
                    Add(spans, block.Span, MarkdownSpanKind.ThematicBreak);
                    break;
            }

            if (largeFile)
            {
                continue;
            }

            if (block is LeafBlock { Inline: { } inline })
            {
                ClassifyInlines(inline, markdown, spans);
            }
        }

        if (!largeFile)
        {
            foreach (var task in document.Descendants<TaskList>())
            {
                Add(spans, task.Span, MarkdownSpanKind.TaskMarker);
            }

            foreach (var table in document.Descendants<Table>())
            {
                ClassifyTablePipes(table, markdown, spans);
            }
        }

        spans.Sort(CompareSpans);
        return spans;
    }

    // The highlighter applies spans in order, the last one winning: outer spans go first, so a nested span sharing their
    // start (a bold word opening a setext heading) colors over them, the same way on every pass.
    private static int CompareSpans(MarkdownSpan a, MarkdownSpan b)
    {
        var byStart = a.Start.CompareTo(b.Start);
        if (byStart != 0)
        {
            return byStart;
        }

        var byLength = b.Length.CompareTo(a.Length);
        return byLength != 0 ? byLength : a.Kind.CompareTo(b.Kind);
    }

    private static void ClassifyInlines(ContainerInline root, string markdown, List<MarkdownSpan> spans)
    {
        foreach (var inline in root.FindDescendants<Inline>())
        {
            switch (inline)
            {
                case EmphasisInline emphasis:
                    var kind = (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
                    {
                        ('~', 2) => MarkdownSpanKind.Strikethrough,
                        ('=', 2) or ('+', 2) => MarkdownSpanKind.Emphasis,
                        ('*', 2) or ('_', 2) => MarkdownSpanKind.Strong,
                        _ => MarkdownSpanKind.Emphasis
                    };
                    Add(spans, emphasis.Span, kind);
                    break;
                case CodeInline:
                    Add(spans, inline.Span, MarkdownSpanKind.Code);
                    break;
                case LinkInline link:
                    Add(spans, inline.Span, LinkKind(markdown, link));
                    break;
                case AutolinkInline:
                    Add(spans, inline.Span, MarkdownSpanKind.Link);
                    break;
                case Markdig.Extensions.Mathematics.MathInline:
                    Add(spans, inline.Span, MarkdownSpanKind.Math);
                    break;
            }
        }
    }

    private static MarkdownSpanKind LinkKind(string markdown, LinkInline link)
        => IsWikiLink(markdown, link.Span) ? MarkdownSpanKind.WikiLink : link.IsImage ? MarkdownSpanKind.Image : MarkdownSpanKind.Link;

    // The wikilink parser turns [[x]] and ![[x]] into links; code never reaches it.
    private static bool IsWikiLink(string markdown, Markdig.Syntax.SourceSpan span)
        => span.Start >= 0 && span.Start < markdown.Length &&
           (markdown.AsSpan(span.Start).StartsWith("[[", StringComparison.Ordinal) || markdown.AsSpan(span.Start).StartsWith("![[", StringComparison.Ordinal));

    // The bullet, or the number or letter with its delimiter: -, 10., a), iv.
    private static void ClassifyListMarker(ListItemBlock item, string markdown, List<MarkdownSpan> spans)
    {
        var start = item.Span.Start;
        var end = start;
        while (end >= 0 && end < markdown.Length && end - start < 12 && !char.IsWhiteSpace(markdown[end]))
        {
            end++;
        }

        Add(spans, start, end - start, MarkdownSpanKind.ListMarker);
    }

    // The '>' opening each line of the quote, at the quote's column after up to three spaces; lazy continuation lines have none.
    private static void ClassifyQuoteMarkers(QuoteBlock quote, string markdown, List<MarkdownSpan> spans)
    {
        var start = quote.Span.Start;
        if (start < 0 || start >= markdown.Length)
        {
            return;
        }

        var end = Math.Min(quote.Span.End, markdown.Length - 1);
        var lineStart = markdown.AsSpan(0, start).LastIndexOfAny('\r', '\n') + 1;
        var column = start - lineStart;
        while (lineStart <= end)
        {
            var lineEnd = markdown.AsSpan(lineStart).IndexOfAny('\r', '\n');
            lineEnd = lineEnd < 0 ? markdown.Length : lineStart + lineEnd;
            var marker = lineStart + column;
            for (var spaces = 0; spaces < 3 && marker < lineEnd && markdown[marker] == ' '; spaces++)
            {
                marker++;
            }

            if (marker < lineEnd && marker <= end && markdown[marker] == '>')
            {
                spans.Add(new MarkdownSpan(marker, 1, MarkdownSpanKind.Quote));
            }

            if (lineEnd >= markdown.Length)
            {
                break;
            }

            lineStart = lineEnd + (markdown[lineEnd] == '\r' && lineEnd + 1 < markdown.Length && markdown[lineEnd + 1] == '\n' ? 2 : 1);
        }
    }

    // Every unescaped pipe of a real table, except those inside a cell's code or math.
    private static void ClassifyTablePipes(Table table, string markdown, List<MarkdownSpan> spans)
    {
        var start = Math.Max(0, table.Span.Start);
        var end = Math.Min(markdown.Length - 1, table.Span.End);
        var skipped = table.Descendants<LeafBlock>()
            .Where(leaf => leaf.Inline is not null)
            .SelectMany(leaf => leaf.Inline!.FindDescendants<Inline>())
            .Where(inline => inline is CodeInline or Markdig.Extensions.Mathematics.MathInline)
            .Select(inline => inline.Span)
            .OrderBy(span => span.Start)
            .ToList();
        var next = 0;
        for (var i = start; i <= end; i++)
        {
            if (markdown[i] != '|' || (i > 0 && markdown[i - 1] == '\\'))
            {
                continue;
            }

            while (next < skipped.Count && skipped[next].End < i)
            {
                next++;
            }

            if (next < skipped.Count && skipped[next].Start <= i)
            {
                continue;
            }

            spans.Add(new MarkdownSpan(i, 1, MarkdownSpanKind.TablePipe));
        }
    }

    private static void Add(List<MarkdownSpan> spans, Markdig.Syntax.SourceSpan span, MarkdownSpanKind kind)
    {
        if (span.Length <= 0 || span.Start < 0)
        {
            return;
        }

        spans.Add(new MarkdownSpan(span.Start, span.Length, kind));
    }

    private static void Add(List<MarkdownSpan> spans, int start, int length, MarkdownSpanKind kind)
    {
        if (start < 0 || length <= 0)
        {
            return;
        }

        spans.Add(new MarkdownSpan(start, length, kind));
    }
}
