using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownMkII.Core.Text;

public sealed record MarkdownIssue(int Line, string Code, string Message);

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
        AnalyzeEmptyLinks(markdown, map, issues);
        AnalyzeStrayBackticks(markdown, syntax, map, issues);
        AnalyzeTrailingWhitespace(map, CodeLines(syntax, map), issues);
        AnalyzeWikiAndImages(markdown, syntax, map, new Markdown.WikiIndex.HeadingIndex(outline, map), documentPath, vaultFolders, issues);
        AnalyzeEmptyAlts(markdown, map, issues);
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
                issues.Add(new MarkdownIssue(map.LineOfOffset(fence.Span.Start), "fence", "Blocco codice non chiuso"));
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

    private static void AnalyzeEmptyLinks(string markdown, LineMap map, List<MarkdownIssue> issues)
    {
        try
        {
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                         markdown,
                         @"\[\]\(\)|!\[\]\(\)",
                         System.Text.RegularExpressions.RegexOptions.None,
                         TimeSpan.FromMilliseconds(80)))
            {
                issues.Add(new MarkdownIssue(map.LineOfOffset(match.Index), "link", "Link o immagine vuoti"));
            }
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
        }
    }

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
                        issues.Add(new MarkdownIssue(line, "code", "Virgolette di codice inline non bilanciate"));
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
                issues.Add(new MarkdownIssue(line, "whitespace", "Spazi finali"));
            }
        }
    }

    private static void AnalyzeWikiAndImages(
        string markdown,
        MarkdownDocument syntax,
        LineMap map,
        Markdown.WikiIndex.HeadingIndex headings,
        string? documentPath,
        IEnumerable<string>? vaultFolders,
        List<MarkdownIssue> issues)
    {
        foreach (var hit in Markdown.WikiLinks.Find(syntax))
        {
            if (string.IsNullOrWhiteSpace(documentPath) && (vaultFolders is null || !vaultFolders.Any()))
            {
                break;
            }

            var resolved = Markdown.WikiIndex.Resolve(hit.Target, documentPath, vaultFolders);
            if (resolved is null)
            {
                if (hit.Target.Length > 0)
                {
                    issues.Add(new MarkdownIssue(map.LineOfOffset(hit.Start), "wiki", "Wikilink non trovato: " + hit.Target));
                }
            }

            var heading = hit.Heading;
            if (string.IsNullOrEmpty(heading))
            {
                continue;
            }

            bool? found = null;
            if (resolved is null ? hit.Target.Length == 0 :
                !string.IsNullOrWhiteSpace(documentPath) &&
                string.Equals(resolved, Path.GetFullPath(documentPath), StringComparison.OrdinalIgnoreCase))
            {
                found = headings.Contains(heading);
            }
            else if (resolved is not null)
            {
                try
                {
                    found = Markdown.WikiIndex.ContainsHeading(File.ReadAllText(resolved), heading);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            if (found == false)
            {
                issues.Add(new MarkdownIssue(
                    map.LineOfOffset(hit.Start),
                    "heading",
                    "Titolo wikilink mancante: " + heading));
            }
        }

        if (string.IsNullOrWhiteSpace(documentPath))
        {
            return;
        }

        try
        {
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                         markdown,
                         @"!\[([^\]]*)\]\(([^)]+)\)",
                         System.Text.RegularExpressions.RegexOptions.None,
                         TimeSpan.FromMilliseconds(80)))
            {
                var url = match.Groups[2].Value.Trim().Trim('"');
                if (url.Length == 0 ||
                    url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (Preview.LinkResolver.TryResolveLocal(url, documentPath) is null)
                {
                    issues.Add(new MarkdownIssue(map.LineOfOffset(match.Index), "image", "Immagine locale mancante"));
                }
            }
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
        }
    }

    private static void AnalyzeEmptyAlts(string markdown, LineMap map, List<MarkdownIssue> issues)
    {
        try
        {
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                         markdown,
                         @"!\[\]\([^)]+\)",
                         System.Text.RegularExpressions.RegexOptions.None,
                         TimeSpan.FromMilliseconds(80)))
            {
                issues.Add(new MarkdownIssue(map.LineOfOffset(match.Index), "alt", "Immagine senza testo alternativo"));
            }
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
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
                issues.Add(new MarkdownIssue(node.SourceLine, "heading", "Titolo duplicato: " + node.Title));
            }

            if (last > 0 && node.Level > last + 1)
            {
                issues.Add(new MarkdownIssue(node.SourceLine, "heading-skip", "Livello titolo saltato: " + node.Title));
            }

            last = node.Level;
        }
    }
}
