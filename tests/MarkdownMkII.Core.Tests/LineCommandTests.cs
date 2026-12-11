using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class LineCommandTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void MovingLinesIgnoresTheEmptyLineAfterAFinalNewline(string newline)
    {
        var text = "x" + newline + "y" + newline;
        var onLast = text.IndexOf('y');
        Assert.Equal(new EditResult(text, onLast, 0), MarkdownEditing.MoveLines(text, onLast, 0, 1));
        Assert.Equal(new EditResult(text, text.Length, 0), MarkdownEditing.MoveLines(text, text.Length, 0, -1));
        var down = MarkdownEditing.MoveLines(text, 0, 0, 1);
        Assert.Equal("y" + newline + "x" + newline, down.Text);
        Assert.Equal(1 + newline.Length, down.SelectionStart);
        var up = MarkdownEditing.MoveLines(text, onLast, 0, -1);
        Assert.Equal("y" + newline + "x" + newline, up.Text);
        Assert.Equal(0, up.SelectionStart);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void JoiningTheLastLineKeepsTheFinalNewline(string newline)
    {
        var text = "a" + newline + "b" + newline;
        var onLast = text.IndexOf('b');
        Assert.Equal(new EditResult(text, onLast, 1), MarkdownEditing.JoinLines(text, onLast, 0));
        Assert.Equal("a" + newline + "b c" + newline, MarkdownEditing.JoinLines(text.Replace("b", "b" + newline + "c"), onLast, 0).Text);
    }

    [Fact]
    public void JoinKeepsTheFirstLineIndentation()
    {
        var result = MarkdownEditing.JoinLines("- a\n  - b\n    more", 6, 0);
        Assert.Equal("- a\n  - b more", result.Text);
        Assert.Equal("  - b more", result.Text.Substring(result.SelectionStart, result.SelectionLength));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void SortAndReverseSelectTheirLinesWithAnyNewline(string newline)
    {
        var text = string.Join(newline, "c", "a", "b", "tail");
        var length = 3 + 2 * newline.Length;
        var sorted = MarkdownEditing.SortSelectedLines(text, 0, length);
        Assert.Equal(string.Join(newline, "a", "b", "c", "tail"), sorted.Text);
        Assert.Equal(string.Join(newline, "a", "b", "c"), sorted.Text.Substring(sorted.SelectionStart, sorted.SelectionLength));
        var reversed = MarkdownEditing.ReverseSelectedLines(text, 0, length);
        Assert.Equal(string.Join(newline, "b", "a", "c", "tail"), reversed.Text);
        Assert.Equal(string.Join(newline, "b", "a", "c"), reversed.Text.Substring(reversed.SelectionStart, reversed.SelectionLength));
    }

    [Fact]
    public void LineCommandsKeepTheLineEndingsOfOtherLines()
    {
        const string text = "p\r\nq\nr\ns";
        var up = MarkdownEditing.MoveLines(text, 7, 0, -1);
        Assert.Equal(new EditResult("p\r\nq\ns\nr", 5, 0), up);
        var down = MarkdownEditing.MoveLines(text, 0, 1, 1);
        Assert.Equal(new EditResult("q\r\np\nr\ns", 3, 1), down);
        Assert.Equal("p\r\nq r\ns", MarkdownEditing.JoinLines(text, 3, 0).Text);
        Assert.Equal("p\r\nq\nr\ns", MarkdownEditing.SortSelectedLines("p\r\nr\nq\ns", 3, 3).Text);
    }

    [Fact]
    public void FenceCommandsKeepTheLineEndingsOfOtherLines()
    {
        const string text = "a\r\nb\n```\nx\n```\nc";
        var inside = text.IndexOf('x');
        Assert.Equal(new EditResult("a\r\nb\nx\nc", 5, 0), MarkdownEditing.UnwrapFence(text, inside, 0));
        Assert.Equal(new EditResult("a\r\nb\n```js\nx\n```\nc", 5, 5), MarkdownEditing.SetFenceLanguage(text, inside, "js"));
        Assert.Equal(new EditResult("x\ny", 2, 0), MarkdownEditing.UnwrapFence("x\n```\n```\ny", 3, 0));
    }

    [Fact]
    public void UnwrapFenceLeavesAFenceThatOpensOnAListItemLine()
    {
        const string item = "- ```js\n  code\n  ```\n";
        Assert.Null(MarkdownEditing.UnwrapFence(item, item.IndexOf("code", StringComparison.Ordinal), 0));
        Assert.Null(MarkdownEditing.UnwrapFence("1. ```\n   ```\n", 0, 0));
        const string quoted = "> ```js\n> code\n> ```\n> after";
        Assert.Equal("> code\n> after", MarkdownEditing.UnwrapFence(quoted, quoted.IndexOf("code", StringComparison.Ordinal), 0)!.Value.Text);
    }
}
