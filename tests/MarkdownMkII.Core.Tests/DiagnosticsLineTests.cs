using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

/// <summary>Where each diagnostic points: F8 and Shift+F8 jump to these lines.</summary>
public class DiagnosticsLineTests
{
    private static IReadOnlyList<MarkdownIssue> Analyze(string markdown) => DocumentParser.Parse(markdown).Diagnostics;

    [Theory]
    [InlineData("text\n```csharp\nvar x = 1;\n", "fence", 1)]
    [InlineData("a\n\nsee []() here\n", "link", 2)]
    [InlineData("a\nb \nc\n", "whitespace", 1)]
    [InlineData("# A\n\ntext\n\n# A\n", "heading", 4)]
    [InlineData("# A\n\ntext\n\n### B\n", "heading-skip", 4)]
    [InlineData("x\n\n![](b.png)\n", "alt", 2)]
    public void Each_Issue_Points_At_Its_Line(string markdown, string code, int line)
    {
        var issue = Assert.Single(Analyze(markdown));
        Assert.Equal((code, line), (issue.Code, issue.Line));
    }

    [Fact]
    public void Crlf_Text_Gives_The_Same_Issues()
    {
        const string markdown = "# A\n\nb \n\n# A\n\n![](x.png)\n\n### C\n\n[]()\n\n```\ncode \n";
        static string Key(MarkdownIssue issue) => issue.Code + "@" + issue.Line;
        var lf = Analyze(markdown).Select(Key).Order(StringComparer.Ordinal).ToList();
        var crlf = Analyze(markdown.Replace("\n", "\r\n", StringComparison.Ordinal)).Select(Key).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(6, lf.Count);
        Assert.Equal(lf, crlf);
    }
}
