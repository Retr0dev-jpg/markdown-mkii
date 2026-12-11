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
}
