using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class TocTests
{
    [Fact]
    public void Extracts_Headings_WithIds()
    {
        var outline = TocExtractor.Extract("# Alpha\n\n## Beta gamma\n\n### Skip empty\n");
        Assert.Equal(3, outline.Count);
        Assert.Equal(1, outline[0].Level);
        Assert.Equal("Alpha", outline[0].Title);
        Assert.False(string.IsNullOrWhiteSpace(outline[0].Id));
        Assert.Equal("Beta gamma", outline[1].Title);
        Assert.True(outline[0].SourceEndLine >= outline[1].SourceLine);
        Assert.NotNull(TocExtractor.RangeAt(outline, outline[1].SourceLine));
        var crumb = TocExtractor.Breadcrumb(outline, outline[1].SourceLine);
        Assert.Equal(["Alpha", "Beta gamma"], crumb);

        var folded = new HashSet<int>();
        Assert.True(HeadingFold.HasBody(outline[0]));
        Assert.True(HeadingFold.Toggle(folded, outline, outline[0].SourceLine));
        var visible = HeadingFold.Visible(outline, folded);
        Assert.Single(visible);
        Assert.Equal("Alpha", visible[0].Title);
        HeadingFold.UnfoldAll(folded);
        Assert.Equal(3, HeadingFold.Visible(outline, folded).Count);
        HeadingFold.FoldAll(folded, outline);
        Assert.Single(HeadingFold.Visible(outline, folded));
        HeadingFold.Prune(folded, outline.Skip(1).ToList());
        Assert.DoesNotContain(outline[0].SourceLine, folded);
    }

    [Fact]
    public void Titles_Keep_Entities_Math_Autolinks_And_Line_Breaks()
    {
        var outline = TocExtractor.Extract("# Tom &amp; Jerry\n\n# Euler $e^{i\\pi}$\n\n# See <https://x.com>\n\nLine one\nLine two\n===\n");
        Assert.Equal(["Tom & Jerry", "Euler e^{i\\pi}", "See https://x.com", "Line one Line two"], outline.Select(node => node.Title));
    }

    [Fact]
    public void Headings_In_Quotes_Stay_Inside_Them_And_Do_Not_End_Outer_Sections()
    {
        var outline = TocExtractor.Extract("## A\ntext\n> ## Quoted\n\nmore\n## B\n");
        Assert.Equal([("A", 0, 4), ("Quoted", 2, 2), ("B", 5, 6)], outline.Select(node => (node.Title, node.SourceLine, node.SourceEndLine)));
        Assert.False(HeadingFold.HasBody(outline[1]));
    }

    [Fact]
    public void Setext_Headings_Record_Their_Underline()
    {
        var outline = TocExtractor.Extract("Todo\n----\n- [ ] a\n\nDone\n====\n# Next\n");
        Assert.Equal([(0, 1, 3), (4, 5, 5), (6, 6, 7)], outline.Select(node => (node.SourceLine, node.TitleEndLine, node.SourceEndLine)));
        Assert.False(HeadingFold.HasBody(outline[1]));

        var folded = new HashSet<int> { 0 };
        Assert.Equal([false, false, true, true, false, false, false, false], HeadingFold.HiddenLines("Todo\n----\n- [ ] a\n\nDone\n====\n# Next\n", outline, folded));
    }
}
