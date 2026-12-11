using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class BlockToggleTests
{
    [Theory]
    [InlineData("> a\n>\n> b", "a\n\nb")]
    [InlineData(">a\n> b", "a\nb")]
    [InlineData("> a\n\n> b", "a\n\nb")]
    public void QuoteToggleRemovesQuotesWithBareMarkers(string text, string expected)
        => Assert.Equal(expected, MarkdownEditing.ToggleQuote(text, 0, text.Length).Text);

    [Fact]
    public void QuoteToggleUndoesCopyAsQuote()
    {
        var quoted = MarkdownEditing.AsQuote("first\n\nsecond");
        Assert.Equal("first\n\nsecond", MarkdownEditing.ToggleQuote(quoted, 0, quoted.Length).Text);
    }

    [Fact]
    public void TaskAndHeadingTogglesLeaveBlankLinesAlone()
    {
        Assert.Equal("- [ ] buy\n\n- [ ] sell", MarkdownEditing.ToggleTaskItem("buy\n\nsell", 0, 9).Text);
        Assert.Equal("a\n\nb", MarkdownEditing.ToggleTaskItem("- [ ] a\n\n- [ ] b", 0, 15).Text);
        Assert.Equal("## a\n\n## b", MarkdownEditing.ToggleHeading("a\n\nb", 0, 4, 2).Text);
        Assert.Equal("a\n\nb", MarkdownEditing.ToggleHeading("## a\n\n## b", 0, 10, 2).Text);
        Assert.Equal(new EditResult("- [ ] ", 6, 0), MarkdownEditing.ToggleTaskItem("", 0, 0));
        Assert.Equal(new EditResult("## ", 3, 0), MarkdownEditing.ToggleHeading("", 0, 0, 2));
    }

    [Fact]
    public void ListToggleOnAnEmptyLineStartsAList()
    {
        Assert.Equal(new EditResult("Para\n- ", 7, 0), MarkdownEditing.ToggleList("Para\n", 5, 0, ordered: false));
        Assert.Equal(new EditResult("1. ", 3, 0), MarkdownEditing.ToggleList("", 0, 0, ordered: true));
    }
}
