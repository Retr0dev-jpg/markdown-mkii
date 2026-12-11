using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class InsertCommandTests
{
    [Theory]
    [InlineData("Some text", 9, "Some text\n\n---\n")]
    [InlineData("Para\n", 5, "Para\n\n---\n")]
    [InlineData("Para\n\nNext", 5, "Para\n\n---\n\nNext")]
    [InlineData("Para\n\n", 6, "Para\n\n---\n")]
    [InlineData("Some text", 5, "Some \n\n---\ntext")]
    public void HorizontalRuleIsNeverASetextUnderline(string text, int caret, string expected)
    {
        var result = MarkdownEditing.InsertHorizontalRule(text, caret);
        Assert.Equal(expected, result.Text);
        Assert.Equal(expected.IndexOf("---\n", StringComparison.Ordinal) + 4, result.SelectionStart);
        var html = DocumentParser.ToHtml(result.Text);
        Assert.Contains("<hr", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<h2", html, StringComparison.Ordinal);
    }

    [Fact]
    public void HorizontalRuleAtTheStartDoesNotOpenFrontMatter()
    {
        const string text = "Intro\n\n---\n\nEnd";
        var result = MarkdownEditing.InsertHorizontalRule(text, 0);
        Assert.Equal("***\n" + text, result.Text);
        Assert.Equal(4, result.SelectionStart);
        Assert.False(FrontMatter.TrySplit(result.Text, out _, out _));
        Assert.Equal("***\n", MarkdownEditing.InsertHorizontalRule(string.Empty, 0).Text);
    }

    [Fact]
    public void DiagramFenceOpensAndClosesOnItsOwnLines()
    {
        var after = MarkdownEditing.InsertMermaid("Diagram:", 8, 0);
        Assert.Equal("Diagram:\n```mermaid\nflowchart TD\nA[Start] --> B[End]\n```", after.Text);
        Assert.Equal(new FenceRange(1, 4), Assert.Single(FenceFold.Ranges(after.Text)));
        Assert.Equal("flowchart TD\nA[Start] --> B[End]", after.Text.Substring(after.SelectionStart, after.SelectionLength));

        var before = MarkdownEditing.InsertMermaid("Next paragraph", 0, 0);
        Assert.EndsWith("\n```\nNext paragraph", before.Text, StringComparison.Ordinal);
        Assert.Equal(new FenceRange(0, 3), Assert.Single(FenceFold.Ranges(before.Text)));

        var nested = MarkdownEditing.InsertMermaid("```\nx\n```", 0, 9, "flowchart");
        Assert.Equal("````mermaid\n```\nx\n```\n````", nested.Text);
    }

    [Fact]
    public void FootnoteMarkerFollowsTheSelectionInsteadOfReplacingIt()
    {
        const string text = "This is an important claim.";
        var result = MarkdownEditing.InsertFootnote(text, text.IndexOf("important", StringComparison.Ordinal), "important claim".Length);
        Assert.Equal("This is an important claim[^1].\n\n[^1]: ", result.Text);
        Assert.Equal(result.Text.Length, result.SelectionStart);
    }

    [Theory]
    [InlineData("fi-FI")]
    [InlineData("th-TH")]
    public void TimestampIgnoresTheRegionalFormat(string culture)
    {
        var current = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            var stamp = MarkdownEditing.InsertTimestamp("", 0, 0, new DateTimeOffset(2026, 12, 11, 18, 0, 0, TimeSpan.Zero));
            Assert.Equal("2026-12-11 18:00", stamp.Text);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = current;
        }
    }

    [Fact]
    public void TableOfContentsIndentsFromTheShallowestHeading()
    {
        var toc = MarkdownEditing.InsertTableOfContents("### A\n\n#### B\n", 0, "TOC");
        Assert.StartsWith("## TOC\n\n- [A](#a)\n  - [B](#b)\n", toc.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<code>", DocumentParser.ToHtml(toc.Text), StringComparison.Ordinal);
    }

    [Fact]
    public void TableOfContentsLeavesOutAnEarlierOne()
    {
        var first = MarkdownEditing.InsertTableOfContents("## A\n", 0, "TOC");
        var again = MarkdownEditing.InsertTableOfContents(first.Text, first.Text.Length, "TOC");
        Assert.DoesNotContain("[TOC]", again.Text, StringComparison.Ordinal);
        Assert.Equal(2, again.Text.Split("[A](#a)").Length - 1);
    }

    [Fact]
    public void EveryDiagramKindHasOneWellFormedTemplate()
    {
        var kinds = MarkdownEditing.DiagramKinds;
        Assert.Equal("flowchart", kinds[0]);
        Assert.Equal(kinds.Count, kinds.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var kind in kinds)
        {
            var lines = MarkdownEditing.InsertMermaid("", 0, 0, kind).Text.Split('\n');
            if (lines[1].StartsWith("@start", StringComparison.Ordinal))
                Assert.Equal("@end" + lines[1]["@start".Length..], lines[^2]);
        }

        Assert.Equal(MarkdownEditing.InsertMermaid("", 0, 0).Text, MarkdownEditing.InsertMermaid("", 0, 0, "unknown").Text);
    }
}
