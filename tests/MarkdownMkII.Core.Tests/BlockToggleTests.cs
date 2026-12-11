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
}
