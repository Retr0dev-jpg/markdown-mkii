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

    /// <summary>Runs a command the way the editor does, which carries the selection through when none was computed.</summary>
    private static (string Text, int Start, int Length) Apply(string text, int start, int length, Func<string, int, int, EditResult> command)
    {
        var result = MarkdownEditing.CarrySelection(text, command(text, start, length), start, length);
        return (result.Text, result.SelectionStart, result.SelectionLength);
    }

    [Fact]
    public void LineCommandsThatPutTheCaretAtTheStartKeepItThere()
    {
        Assert.Equal(("b\na\nc", 0, 0), Apply("a\nb\nc", 2, 0, (t, s, l) => MarkdownEditing.MoveLines(t, s, l, -1)));
        const string sections = "# A\ntext\n# B\nmore";
        Assert.Equal(("# B\nmore\n# A\ntext\n", 0, 0),
            Apply(sections, sections.IndexOf("# B", StringComparison.Ordinal), 0, (t, s, _) => MarkdownEditing.MoveHeadingSection(t, s, -1)!.Value));
        Assert.Equal(("third", 0, 0), Apply("first\nsecond\nthird", 0, 12, MarkdownEditing.DeleteLines));
        Assert.Equal(("- b\n- c", 0, 0), Apply("- a\n- b\n- c", 1, 0, (t, s, l) => MarkdownEditing.DeleteListItem(t, s, l)!.Value));
    }

    [Fact]
    public void WholeDocumentCommandsKeepTheSelection()
    {
        Assert.Equal(("a\nb\n", 2, 1), Apply("a \nb", 3, 1, (t, _, _) => MarkdownEditing.FormatDocument(t)));
        Assert.Equal(("ab", 1, 1), Apply("ab", 1, 1, (t, _, _) => new EditResult(t, 0, 0)));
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
