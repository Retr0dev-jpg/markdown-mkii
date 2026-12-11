using Markdig.Syntax;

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
        AnalyzeFences(map, issues);
        AnalyzeEmptyLinks(markdown, map, issues);
        AnalyzeUnbalancedPairs(map, issues);
        AnalyzeTrailingWhitespace(map, issues);
        AnalyzeWikiAndImages(markdown, syntax, map, new Markdown.WikiIndex.HeadingIndex(outline, map), documentPath, vaultFolders, issues);
        AnalyzeEmptyAlts(markdown, map, issues);
        AnalyzeHeadings(outline, issues);
        // Next and previous issue (F8) walk the list in text order.
        return issues.OrderBy(issue => issue.Line).ToList();
    }

    private static void AnalyzeFences(LineMap map, List<MarkdownIssue> issues)
    {
        var openLine = -1;
        var fence = new MarkdownFence();
        for (var line = 0; line < map.LineCount; line++)
        {
            if (!fence.Advance(map.LineText(line)))
            {
                continue;
            }

            if (openLine < 0)
            {
                openLine = line;
            }
            else
            {
                openLine = -1;
            }
        }

        if (openLine >= 0)
        {
            issues.Add(new MarkdownIssue(openLine, "fence", "Blocco codice non chiuso"));
        }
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

    private static void AnalyzeUnbalancedPairs(LineMap map, List<MarkdownIssue> issues)
    {
        var ticks = 0;
        var codeLines = MarkdownFence.CodeLines(map);
        for (var line = 0; line < map.LineCount; line++)
        {
            var text = map.LineText(line);
            if (codeLines[line])
            {
                continue;
            }

            foreach (var ch in text)
            {
                if (ch == '`')
                {
                    ticks++;
                }
            }
        }

        if (ticks % 2 != 0)
        {
            issues.Add(new MarkdownIssue(0, "code", "Virgolette di codice inline non bilanciate"));
        }
    }

    private static void AnalyzeTrailingWhitespace(LineMap map, List<MarkdownIssue> issues)
    {
        var fenceState = new MarkdownFence();
        for (var line = 0; line < map.LineCount; line++)
        {
            var text = map.LineText(line);
            var trimmedStart = text.TrimStart();
            if (fenceState.Advance(text))
            {
                continue;
            }

            if (fenceState.IsOpen || text.Length == 0)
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
