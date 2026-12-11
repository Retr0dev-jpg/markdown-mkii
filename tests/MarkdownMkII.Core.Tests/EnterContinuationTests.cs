using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class EnterContinuationTests
{
    [Theory]
    [InlineData("> > deep", "> > deep\n> > ")]
    [InlineData("> - item", "> - item\n> - ")]
    [InlineData("> 1. a", "> 1. a\n> 2. ")]
    [InlineData("> - [x] done", "> - [x] done\n> - [ ] ")]
    [InlineData("  > quoted", "  > quoted\n  > ")]
    public void EnterContinuesTheWholeQuotePrefix(string line, string expected)
    {
        var result = MarkdownEditing.ContinueBlockOnEnter(line, line.Length);
        Assert.Equal(new EditResult(expected, expected.Length, 0), result);
    }

    [Theory]
    [InlineData("> > ", "> ")]
    [InlineData("> - ", "> ")]
    [InlineData("> ", "")]
    [InlineData("  > ", "  ")]
    [InlineData(" \t> ", " \t")]
    public void EnterOnAnEmptyLevelEndsOnlyThatLevel(string line, string expected)
    {
        var result = MarkdownEditing.ContinueBlockOnEnter(line, line.Length);
        Assert.Equal(new EditResult(expected, expected.Length, 0), result);
    }
}
