using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownMkII.Core.Text;

/// <summary>
/// A problem on a line. <see cref="Code"/> is stable (fence, link, code, whitespace, wiki, wiki-heading, image, alt,
/// heading, heading-skip) and <see cref="Subject"/> is the target, heading or image it names; the app words the message.
/// </summary>
public sealed record MarkdownIssue(int Line, string Code, string? Subject = null);

public static class MarkdownDiagnostics
{
    public static IReadOnlyList<MarkdownIssue> Analyze(
        string markdown,
        string? documentPath = null,
        IEnumerable<string>? vaultFolders = null)
    {
        markdown ??= string.Empty;
        var syntax = Markdig.Markdown.Parse(markdown, Markdown.PipelineFactory.Preview);
        var lines = new LineMap(markdown);
        return Analyze(markdown, syntax, lines, TocExtractor.Extract(syntax, lines.LineCount, lines), documentPath, vaultFolders);
    }

    /// <summary>Checks a document that <see cref="DocumentParser"/> has already parsed, without parsing it again.</summary>
    internal static IReadOnlyList<MarkdownIssue> Analyze(
        string markdown,
        MarkdownDocument syntax,
        LineMap map,
        IReadOnlyList<OutlineNode> outline,
        string? documentPath,
        IEnumerable<string>? vaultFolders)
    {
        if (markdown.Length == 0)
        {
            return [];
        }

        var issues = new List<MarkdownIssue>();
        AnalyzeFences(syntax, map, issues);
        AnalyzeLinks(syntax, map, documentPath, issues);
        AnalyzeStrayBackticks(markdown, syntax, map, issues);
        AnalyzeTrailingWhitespace(map, CodeLines(syntax, map), issues);
        AnalyzeWikiLinks(syntax, map, new Markdown.WikiIndex.HeadingIndex(outline, map), documentPath, vaultFolders, issues);
        AnalyzeHeadings(outline, issues);
        // Next and previous issue (F8) walk the list in text order.
        return issues.OrderBy(issue => issue.Line).ToList();
    }

    // The parser knows fences inside list items and quotes ("- ```bash"), which a line scan cannot see.
    private static void AnalyzeFences(MarkdownDocument syntax, LineMap map, List<MarkdownIssue> issues)
    {
        foreach (var fence in syntax.Descendants<FencedCodeBlock>())
        {
            if (fence.FencedChar is '`' or '~' && fence.ClosingFencedCharCount == 0)
            {
                issues.Add(new MarkdownIssue(map.LineOfOffset(fence.Span.Start), "fence"));
            }
        }
    }

    /// <summary>Lines inside fenced, indented or front matter code blocks, from the opening to the closing line.</summary>
    private static bool[] CodeLines(MarkdownDocument syntax, LineMap map)
    {
        var code = new bool[map.LineCount];
        foreach (var block in syntax.Descendants<CodeBlock>())
        {
            var last = map.LineOfOffset(Math.Max(block.Span.Start, block.Span.End));
            // An unclosed fence's span stops at its first line; its content lines still belong to it.
            if (block.Lines.Count > 0)
            {
                last = Math.Max(last, block.Lines.Lines[block.Lines.Count - 1].Line);
            }

            for (var line = map.LineOfOffset(block.Span.Start); line <= last && line < code.Length; line++)
            {
                code[line] = true;
            }
        }

        return code;
    }

    /// <summary>Empty links, images without alternative text and missing local images, as the parser reads them.</summary>
    private static void AnalyzeLinks(MarkdownDocument syntax, LineMap map, string? documentPath, List<MarkdownIssue> issues)
    {
        foreach (var link in syntax.Descendants<LinkInline>())
        {
            if (link is Markdown.WikiLinkInline || link.IsAutoLink)
            {
                continue;
            }

            var line = map.LineOfOffset(link.Span.Start);
            if (string.IsNullOrEmpty(link.Url))
            {
                if (link.FirstChild is null)
                {
                    issues.Add(new MarkdownIssue(line, "link"));
                }

                continue;
            }

            if (!link.IsImage)
            {
                continue;
            }

            if (link.FirstChild is null)
            {
                issues.Add(new MarkdownIssue(line, "alt"));
            }

            if (!string.IsNullOrWhiteSpace(documentPath) && IsLocalFile(link.Url) &&
                Preview.LinkResolver.TryResolveLocal(link.Url, documentPath) is null)
            {
                issues.Add(new MarkdownIssue(line, "image", link.Url));
            }
        }
    }

    // Web, data and network images are not checked; probing a network path would send credentials to that host.
    private static bool IsLocalFile(string url)
        => !LocalPaths.IsNetworkPath(url) && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && !uri.IsFile);

    /// <summary>
    /// A backtick left in plain text opened no code span (paired runs became code), so it is reported on its line;
    /// an escaped backtick is meant literally.
    /// </summary>
    private static void AnalyzeStrayBackticks(string markdown, MarkdownDocument syntax, LineMap map, List<MarkdownIssue> issues)
    {
        var reported = new HashSet<int>();
        foreach (var literal in syntax.Descendants<LiteralInline>())
        {
            var span = literal.Span;
            if (literal.Parent is Markdown.WikiLinkInline || span.Start < 0 || span.Length <= 0 || span.End >= markdown.Length)
            {
                continue;
            }

            for (var i = span.Start; i <= span.End; i++)
            {
                if (markdown[i] == '\\')
                {
                    i++;
                }
                else if (markdown[i] == '`')
                {
                    var line = map.LineOfOffset(i);
                    if (reported.Add(line))
                    {
                        issues.Add(new MarkdownIssue(line, "code"));
                    }

                    break;
                }
            }
        }
    }

    private static void AnalyzeTrailingWhitespace(LineMap map, bool[] codeLines, List<MarkdownIssue> issues)
    {
        for (var line = 0; line < map.LineCount; line++)
        {
            var text = map.LineText(line);
            if (codeLines[line] || text.Length == 0)
            {
                continue;
            }

            if (text.EndsWith('\t') || (text.EndsWith(' ') && !text.EndsWith("  ", StringComparison.Ordinal)))
            {
                issues.Add(new MarkdownIssue(line, "whitespace"));
            }
        }
    }

    private static void AnalyzeWikiLinks(
        MarkdownDocument syntax,
        LineMap map,
        Markdown.WikiIndex.HeadingIndex headings,
        string? documentPath,
        IEnumerable<string>? vaultFolders,
        List<MarkdownIssue> issues)
    {
        var folders = vaultFolders?.ToArray() ?? [];
        var self = DocumentFullPath(documentPath);
        // An archive note has no folder: only links to its own headings can be checked.
        var canResolve = self is not null || folders.Length > 0;
        foreach (var hit in Markdown.WikiLinks.Find(syntax))
        {
            bool? found = null;
            if (hit.Target.Length == 0)
            {
                found = headings.Contains(hit.Heading!);
            }
            else if (canResolve)
            {
                var resolved = Markdown.WikiIndex.Resolve(hit.Target, documentPath, folders);
                if (resolved is null)
                {
                    issues.Add(new MarkdownIssue(map.LineOfOffset(hit.Start), "wiki", hit.Target));
                }
                // A media fragment such as #page=3 or #t=60 is not a heading, and the file is not Markdown.
                else if (hit.Heading is not null && !Markdown.WikiIndex.IsMediaTarget(hit.Target))
                {
                    found = string.Equals(resolved, self, StringComparison.OrdinalIgnoreCase)
                        ? headings.Contains(hit.Heading)
                        : Markdown.WikiIndex.HeadingsOf(resolved)?.Contains(hit.Heading);
                }
            }

            if (found == false)
            {
                issues.Add(new MarkdownIssue(map.LineOfOffset(hit.Start), "wiki-heading", hit.Heading));
            }
        }
    }

    private static string? DocumentFullPath(string? documentPath)
    {
        try
        {
            return string.IsNullOrWhiteSpace(documentPath) ? null : Path.GetFullPath(documentPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static void AnalyzeHeadings(IReadOnlyList<OutlineNode> outline, List<MarkdownIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var last = 0;
        foreach (var node in outline)
        {
            if (!seen.Add(node.Title))
            {
                issues.Add(new MarkdownIssue(node.SourceLine, "heading", node.Title));
            }

            if (last > 0 && node.Level > last + 1)
            {
                issues.Add(new MarkdownIssue(node.SourceLine, "heading-skip", node.Title));
            }

            last = node.Level;
        }
    }
}
