using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class ReflowTests
{
    [Theory]
    [InlineData("Steps:\n1. one\n2. two\n", 0)]
    [InlineData("Steps:\n1. one\n2. two\n", 8)]
    [InlineData("Steps:\n1. one\n2. two\n", 15)]
    [InlineData("text\n> quote\n", 0)]
    [InlineData("> a\n> b\n", 0)]
    [InlineData("a | b\n--- | ---\n1 | 2\n", 0)]
    [InlineData("Title\nmore\n===\n", 0)]
    [InlineData("- item\n- other\n", 0)]
    public void ReflowKeepsTheStructureOfOtherBlocks(string text, int caret)
        => Assert.Equal(text, MarkdownEditing.ReflowParagraph(text, caret, 0, 80).Text);

    [Fact]
    public void ReflowJoinsOnlyTheParagraphUnderAHeading()
    {
        var result = MarkdownEditing.ReflowParagraph("## H\ntext one\ntext two\n- item\n", 6, 0, 80);
        Assert.Equal("## H\ntext one text two\n- item\n", result.Text);
        Assert.Equal("text one text two", result.Text.Substring(result.SelectionStart, result.SelectionLength));
    }

    [Fact]
    public void ReflowKeepsTheParagraphIndentation()
        => Assert.Equal("  alpha beta\n  gamma\n", MarkdownEditing.ReflowParagraph("  alpha\n beta gamma\n", 2, 0, 14).Text);

    [Theory]
    [InlineData("one two - three", "one two -\nthree")]
    [InlineData("one two > three", "one two >\nthree")]
    [InlineData("one two 1. three", "one two 1.\nthree")]
    [InlineData("one two ## three", "one two ##\nthree")]
    [InlineData("one two ---", "one two ---")]
    public void WrappedLinesNeverStartWithABlockMarker(string text, string expected)
        => Assert.Equal(expected, MarkdownEditing.ReflowParagraph(text, 0, 0, 7).Text);

    [Fact]
    public void ReflowSelectsTheWrappedLinesWithCrLf()
    {
        var result = MarkdownEditing.ReflowParagraph("alpha beta gamma\r\nnext\r\n\r\nother", 0, 0, 11);
        Assert.Equal("alpha beta\r\ngamma next\r\n\r\nother", result.Text);
        Assert.Equal("alpha beta\r\ngamma next", result.Text.Substring(result.SelectionStart, result.SelectionLength));
    }
}
