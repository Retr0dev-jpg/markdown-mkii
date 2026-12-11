using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class FormatDocumentTests
{
    [Theory]
    [InlineData("## Steps\n1. a\n2. b\n## Other\n1. x\n")]
    [InlineData("1. a\n---\n5. z\n")]
    [InlineData("1. a\n***\n5. z\n")]
    [InlineData("1. a\n> note\n1. b\n")]
    public void ListsEndedByAHeadingRuleOrQuoteKeepTheirOwnStart(string text)
        => Assert.Equal(text, MarkdownEditing.FormatDocument(text).Text);

    [Fact]
    public void LazyContinuationLinesKeepTheListOpen()
        => Assert.Equal("1. a\nlazy text\n2. b\n", MarkdownEditing.FormatDocument("1. a\nlazy text\n1. b\n").Text);
}
