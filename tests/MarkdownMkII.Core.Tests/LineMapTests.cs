using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class LineMapTests
{
    [Fact]
    public void Maps_Offsets_And_Lines()
    {
        var map = new LineMap("a\nbc\n\ndef");
        Assert.Equal(4, map.LineCount);
        Assert.Equal(0, map.LineOfOffset(0));
        Assert.Equal("bc", map.LineText(1));
        Assert.Equal(1, map.LineOfOffset(4));
        Assert.Equal(2, map.LineOfOffset(5));
        Assert.Equal("def", map.LineText(3));
    }

    [Fact]
    public void Handles_Crlf_Lone_Cr_And_A_Trailing_Newline()
    {
        const string text = "a\r\nb\rc\n";
        var map = new LineMap(text);
        Assert.Equal(4, map.LineCount);
        Assert.Equal(["a", "b", "c", ""], Enumerable.Range(0, 4).Select(map.LineText));
        Assert.Equal(0, map.LineOfOffset(1));
        Assert.Equal(0, map.LineOfOffset(2));
        Assert.Equal(1, map.LineOfOffset(3));
        Assert.Equal(3, map.LineOfOffset(text.Length));
        Assert.Equal((0, 3), map.LineSpan(0));
        Assert.Equal((5, 2), map.LineSpan(2));
        Assert.Equal((7, 0), map.LineSpan(3));
        Assert.Equal((text.Length, 0), map.LineSpan(10));
        Assert.Equal(text.Length, map.OffsetOfLine(10));
        Assert.Equal(0, map.OffsetOfLine(-1));
    }
}
