using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class MapSelectionTests
{
    [Fact]
    public void ACaretBetweenTwoChangesKeepsItsLine()
    {
        var before = string.Join('\n', Enumerable.Range(0, 1000).Select(i => i is 0 or 999 ? "say \"hi\"" : "line " + i));
        var after = MarkdownEditing.ApplyTypographer(before).Text;
        var caret = before.IndexOf("line 500", StringComparison.Ordinal) + 3;
        Assert.Equal(new EditResult(after, after.IndexOf("line 500", StringComparison.Ordinal) + 3, 2), MarkdownEditing.MapSelection(before, after, caret, 2));
    }

    [Fact]
    public void ACaretOnAChangedLineMovesWithTheTextAroundIt()
    {
        const string before = "a -- b -- c\nx";
        var after = MarkdownEditing.ApplyTypographer(before).Text;
        Assert.Equal(after.IndexOf('c'), MarkdownEditing.MapSelection(before, after, before.IndexOf('c'), 0).SelectionStart);
    }

    [Fact]
    public void LinesRemovedElsewhereDoNotMoveTheCaretOffItsLine()
    {
        const string before = "a  \n\n\n\n\nb\nc  \n";
        var after = MarkdownEditing.FormatDocument(before).Text;
        Assert.Equal(after.IndexOf('b'), MarkdownEditing.MapSelection(before, after, before.IndexOf('b'), 0).SelectionStart);
    }

    [Fact]
    public void TheSelectionNeverEndsInsideASurrogatePairOrALineBreak()
    {
        var emoji = MarkdownEditing.MapSelection("😀", "😇", 0, 2);
        Assert.Equal(new EditResult("😇", 0, 2), emoji);
        Assert.Equal(new EditResult("😇x", 2, 0), MarkdownEditing.MapSelection("😀x", "😇x", 2, 0));
        Assert.Equal(new EditResult("a\nb", 2, 0), MarkdownEditing.MapSelection("a\r\nb", "a\nb", 3, 0));
        Assert.Equal(new EditResult("a\r\nb", 3, 0), MarkdownEditing.MapSelection("a\nb", "a\r\nb", 2, 0));
    }
}
