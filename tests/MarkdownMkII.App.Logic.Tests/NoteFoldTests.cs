using MarkdownMkII.Core.Text;
using MarkdownMkII.ViewModels;
using MarkdownMkII.Views;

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
    public void FoldingInsideACodeFenceFoldsTheFenceNotItsSection()
    {
        // Line 0 "# A", lines 2-4 the fence.
        var tab = new NoteEditorViewModel { Text = "# A\n\n```\ncode\n```\n" };

        Assert.True(tab.ToggleFold(3));

        Assert.Equal(2, Assert.Single(tab.FoldedHeadings));
    }

    [Fact]
    public void FoldingAHeadingLineTogglesItsSection()
    {
        var tab = new NoteEditorViewModel { Text = TwoSections };

        Assert.True(tab.ToggleFold(4));
        Assert.Equal(4, Assert.Single(tab.FoldedHeadings));
        Assert.True(tab.ToggleFold(4));
        Assert.Empty(tab.FoldedHeadings);
    }

    [Fact]
    public void FoldingReadsTextTypedSinceTheLastParse()
    {
        var tab = new NoteEditorViewModel { Text = TwoSections };
        tab.Reparse();
        tab.SetTextFromEditor(TwoSections + "\n# C\n\nc\n", 0, 0);

        Assert.True(tab.ToggleFold(8));

        Assert.Equal(8, Assert.Single(tab.FoldedHeadings));
    }

    [Fact]
    public void ALineTypedUnderAFoldedHeadingUnfoldsItsSection()
    {
        var tab = new NoteEditorViewModel { Text = "# A\nline1\nline2\n# B" };
        tab.Reparse();
        tab.FoldedHeadings.Add(0);

        // Enter at the end of "# A" keeps the fold on its heading, whose section now takes in the caret's line.
        tab.SetTextFromEditor("# A\n\nline1\nline2\n# B", 4, 0);
        tab.Reparse();
        Assert.Equal(0, Assert.Single(tab.FoldedHeadings));

        Assert.True(EditorPageRules.RevealSelection(tab, 4, 0));
        Assert.Empty(tab.FoldedHeadings);
    }

    [Fact]
    public void ASelectionEndingInAFoldUnfoldsIt()
    {
        var tab = FoldedAt(4);

        // From "# A" into the body of the folded "# B".
        Assert.True(EditorPageRules.RevealSelection(tab, 0, TwoSections.IndexOf('b')));

        Assert.Empty(tab.FoldedHeadings);
    }

    [Fact]
    public void ACaretOutsideEveryFoldUnfoldsNothing()
    {
        var tab = FoldedAt(4);

        Assert.False(EditorPageRules.RevealSelection(tab, TwoSections.IndexOf('a'), 0));
        Assert.False(EditorPageRules.RevealSelection(tab, TwoSections.IndexOf("# B", StringComparison.Ordinal), 0));

        Assert.Equal(4, Assert.Single(tab.FoldedHeadings));
    }

    [Fact]
    public void AnOutlineOlderThanTheTextKeepsAFoldThatTypingMoved()
    {
        // "## C" on line 4; deleting "x" moves it to line 3, which the last parse still has as a body line.
        var tab = new NoteEditorViewModel { Text = "# A\nx\ny\nz\n## C\nc\n" };
        tab.Reparse();
        tab.FoldedHeadings.Add(4);
        tab.SetTextFromEditor("# A\ny\nz\n## C\nc\n", 4, 0);
        Assert.Equal(3, Assert.Single(tab.FoldedHeadings));

        // What the outline list binds before the next parse: a filter keystroke, Focus or Kanban mode.
        var shown = EditorPageRules.OutlineFolds(tab);

        Assert.Equal(4, Assert.Single(shown));
        Assert.Equal(3, Assert.Single(tab.FoldedHeadings));
        tab.Reparse();
        Assert.Equal(3, Assert.Single(EditorPageRules.OutlineFolds(tab)));
    }

    [Fact]
    public void EditsBelowAFoldLeaveIt()
    {
        var tab = FoldedAt(0);

        tab.SetTextFromEditor(TwoSections + "more\n", TwoSections.Length + 5, 0);

        Assert.Equal(0, Assert.Single(tab.FoldedHeadings));
    }
}
