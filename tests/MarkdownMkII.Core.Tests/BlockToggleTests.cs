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

    [Theory]
    [InlineData("- a\n  - b\n- c", true, "1. a\n   1. b\n2. c", 2)]
    [InlineData("1. a\n   1. b\n   2. c\n2. d", false, "- a\n   - b\n   - c\n- d", 2)]
    [InlineData("a\n  b\n  c\nd", true, "1. a\n   1. b\n   2. c\n2. d", 2)]
    [InlineData("  - b\n  - c", true, "  1. b\n  2. c", 1)]
    public void ListTogglesKeepNesting(string text, bool ordered, string expected, int lists)
    {
        var result = MarkdownEditing.ToggleList(text, 0, text.Length, ordered).Text;
        Assert.Equal(expected, result);
        Assert.Equal(lists, System.Text.RegularExpressions.Regex.Count(DocumentParser.ToHtml(result), "<ol|<ul"));
    }

    [Theory]
    [InlineData("- Install:\n  ```\n  npm i\n  ```\n- Run:", true, "1. Install:\n   ```\n   npm i\n   ```\n2. Run:", 1)]
    [InlineData("1. Install:\n   ```\n   npm i\n   ```\n2. Run:", false, "- Install:\n  ```\n  npm i\n  ```\n- Run:", 1)]
    [InlineData("- a\n  - b\n    ```\n    x\n    ```", true, "1. a\n   1. b\n      ```\n      x\n      ```", 2)]
    [InlineData("- step\n\n      indented code\n- next", true, "1. step\n\n       indented code\n2. next", 1)]
    public void ListTogglesMoveCodeWithTheItemThatHoldsIt(string text, bool ordered, string expected, int lists)
    {
        var result = MarkdownEditing.ToggleList(text, 0, text.Length, ordered).Text;
        Assert.Equal(expected, result);
        Assert.Equal(lists, System.Text.RegularExpressions.Regex.Count(DocumentParser.ToHtml(result), "<ol|<ul"));
    }

    [Fact]
    public void ToggledItemsTakeAlongTheWholeCodeBlockASelectionEndsIn()
    {
        const string text = "- Install:\n  ```\n  npm i\n  ```\n- Run:";
        Assert.Equal("1. Install:\n   ```\n   npm i\n   ```\n- Run:", MarkdownEditing.ToggleList(text, 0, text.IndexOf("npm", StringComparison.Ordinal), ordered: true).Text);
        const string ordered = "1. a\n   ```\n   x\n   ```\n2. b";
        Assert.Equal("- [ ] a\n  ```\n  x\n  ```\n- [ ] b", MarkdownEditing.ToggleTaskItem(ordered, 0, ordered.Length).Text);
    }

    [Fact]
    public void TaskToggleKeepsNesting()
        => Assert.Equal("- [ ] a\n  - [ ] b\n- [ ] c", MarkdownEditing.ToggleTaskItem("- a\n  - b\n- c", 0, 13).Text);

    [Theory]
    [InlineData("```\ncode\n```\n\nnext", 14)]
    [InlineData("```\ncode\n```\n\n", 14)]
    public void TogglesLeaveABlankLineAloneWhenTheRestOfTheSelectionIsCode(string text, int length)
    {
        Assert.Equal(text, MarkdownEditing.ToggleHeading(text, 0, length, 2).Text);
        Assert.Equal(text, MarkdownEditing.ToggleList(text, 0, length, ordered: false).Text);
        Assert.Equal(text, MarkdownEditing.ToggleTaskItem(text, 0, length).Text);
    }

    [Fact]
    public void ListToggleOnAnEmptyLineStartsAList()
    {
        Assert.Equal(new EditResult("Para\n- ", 7, 0), MarkdownEditing.ToggleList("Para\n", 5, 0, ordered: false));
        Assert.Equal(new EditResult("1. ", 3, 0), MarkdownEditing.ToggleList("", 0, 0, ordered: true));
    }

    [Fact]
    public void TogglesSkipCodeLinesInsteadOfRefusing()
    {
        const string text = "para\n```\ncode\n```\nmore";
        Assert.Equal("- para\n```\ncode\n```\n- more", MarkdownEditing.ToggleList(text, 0, text.Length, ordered: false).Text);
        Assert.Equal("## para\n```\ncode\n```\n## more", MarkdownEditing.ToggleHeading(text, 0, text.Length, 2).Text);
        Assert.Equal("- [ ] para\n```\ncode\n```\n- [ ] more", MarkdownEditing.ToggleTaskItem(text, 0, text.Length).Text);
    }

    [Fact]
    public void QuoteToggleQuotesWholeCodeBlocksOnly()
    {
        const string text = "para\n```\ncode\n```\nmore";
        var quoted = MarkdownEditing.ToggleQuote(text, 0, text.Length).Text;
        Assert.Equal("> para\n> ```\n> code\n> ```\n> more", quoted);
        Assert.Equal(text, MarkdownEditing.ToggleQuote(quoted, 0, quoted.Length).Text);
        Assert.Equal(text, MarkdownEditing.ToggleQuote(text, 0, 11).Text);
    }

    [Fact]
    public void TaskToggleAtTheCaretKeepsTheCaret()
    {
        Assert.Equal(new EditResult("- [x] buy milk", 8, 0), MarkdownEditing.ToggleTaskAtCaret("- [ ] buy milk", 8));
        Assert.Equal(new EditResult("x\n> 1. [ ] a", 9, 0), MarkdownEditing.ToggleTaskAtCaret("x\n> 1. [X] a", 9));
        Assert.Null(MarkdownEditing.ToggleTaskAtCaret("- [x]done", 3));
        Assert.Null(MarkdownEditing.ToggleTaskAtCaret(new string(' ', 20_000) + "x", 5));
    }
}
