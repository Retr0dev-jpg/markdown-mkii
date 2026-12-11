using MarkdownMkII.Core.Text;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class NoteFoldTests
{
    // Line 0 "# A", line 4 "# B".
    private const string TwoSections = "# A\n\na\n\n# B\n\nb\n";

    private static NoteEditorViewModel FoldedAt(int line)
    {
        var tab = new NoteEditorViewModel { Text = TwoSections };
        tab.Reparse();
        tab.FoldedHeadings.Add(line);
        return tab;
    }

    [Fact]
    public void TypingALineAboveAFoldMovesTheFoldWithItsHeading()
    {
        var tab = FoldedAt(4);

        tab.SetTextFromEditor("new\n" + TwoSections, 4, 0);

        Assert.Equal(5, Assert.Single(tab.FoldedHeadings));
    }

    [Fact]
    public void CommandsUndoAndRedoMoveTheFoldToo()
    {
        var tab = FoldedAt(4);

        tab.ApplyEdit(new EditResult("new\n" + TwoSections, 0, 0));
        Assert.Equal(5, Assert.Single(tab.FoldedHeadings));
        tab.Undo();
        Assert.Equal(4, Assert.Single(tab.FoldedHeadings));
        tab.Redo();
        Assert.Equal(5, Assert.Single(tab.FoldedHeadings));
    }

    [Fact]
    public void EditsBelowAFoldLeaveIt()
    {
        var tab = FoldedAt(0);

        tab.SetTextFromEditor(TwoSections + "more\n", TwoSections.Length + 5, 0);

        Assert.Equal(0, Assert.Single(tab.FoldedHeadings));
    }
}
