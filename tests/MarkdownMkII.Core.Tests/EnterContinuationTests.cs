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
    [InlineData("> [!tip]\n> ```js\n> const a = 1;", "\n> ")]
    [InlineData("> [!tip]\n> ```js", "\n> ")]
    [InlineData(">```\n>- [ ] code", "\n>")]
    [InlineData("> ```\n> > code that starts with a marker", "\n> ")]
    [InlineData("> > ```\n> > - code", "\n> > ")]
    [InlineData("> ```\n> code\n> ```", "\n> ")]
    public void EnterInCodeInsideAQuoteKeepsOnlyTheQuoteMarkers(string text, string inserted)
    {
        var result = MarkdownEditing.ContinueBlockOnEnter(text, text.Length);
        Assert.Equal(new EditResult(text + inserted, text.Length + inserted.Length, 0), result);
    }

    [Theory]
    [InlineData("```\n> quoted in code")]
    [InlineData("```\n- item in code")]
    public void EnterInCodeOutsideQuotesAddsNothing(string text)
        => Assert.Null(MarkdownEditing.ContinueBlockOnEnter(text, text.Length));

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
