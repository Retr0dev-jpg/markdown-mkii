using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class FoldingTests
{
    [Fact]
    public void Toggle_Inside_A_Section_Folds_The_Fence_Or_List_Under_The_Caret()
    {
        const string text = "# A\n\n```js\ncode\n```\n\n- a\n  - b\n    - c\n- d\n";
        var outline = TocExtractor.Extract(text);

        var folded = new HashSet<int>();
        Assert.True(HeadingFold.ToggleAt(folded, outline, text, 3));
        Assert.Equal([2], folded);

        folded.Clear();
        Assert.True(HeadingFold.ToggleAt(folded, outline, text, 7));
        Assert.Equal([7], folded);

        folded.Clear();
        Assert.True(HeadingFold.ToggleAt(folded, outline, text, 0));
        Assert.Equal([0], folded);

        folded.Clear();
        Assert.True(HeadingFold.ToggleAt(folded, outline, text, 1));
        Assert.Equal([0], folded);
        Assert.True(HeadingFold.ToggleAt(folded, outline, text, 0));
        Assert.Empty(folded);
    }

    [Fact]
    public void List_Toggle_Folds_The_Item_On_The_Line_Not_Its_Parent()
    {
        const string text = "- a\n  - b\n    - c\n- d";
        var folded = new HashSet<int>();
        Assert.True(ListFold.Toggle(folded, text, 1));
        Assert.Equal([1], folded);
        Assert.False(ListFold.IsLineHidden(text, folded, 1));
        Assert.True(ListFold.IsLineHidden(text, folded, 2));
    }

    [Fact]
    public void Hidden_Lines_Are_Computed_Once_For_Headings_Fences_And_Lists()
    {
        const string text = "# A\nbody\n# B\n```\ncode\n```\n- a\n  - b\nend";
        var outline = TocExtractor.Extract(text);
        var folded = new HashSet<int> { 0, 3, 6 };

        var hidden = HeadingFold.HiddenLines(text, outline, folded);

        Assert.Equal([false, true, false, false, true, true, false, true, false], hidden);
        for (var line = 0; line < hidden.Length; line++)
        {
            Assert.Equal(hidden[line], HeadingFold.IsLineHidden(outline, folded, line, text));
        }

        var map = new LineMap(text);
        var ranges = HeadingFold.HiddenRanges(text, outline, folded)
            .Select(range => (map.LineOfOffset(range.Start), map.LineOfOffset(range.Start + range.Length - 1)))
            .Order()
            .ToList();
        Assert.Equal([(1, 1), (4, 5), (7, 7)], ranges);
    }

    [Fact]
    public void Remap_Keeps_Each_Fold_On_Its_Own_Block_After_Lines_Move()
    {
        const string before = "intro\nextra\n## C\nc body\n## D\nd body\n";
        var folded = new HashSet<int> { 2 };

        const string deleted = "intro\n## C\nc body\n## D\nd body\n";
        HeadingFold.Remap(folded, before, deleted);
        Assert.Equal([1], folded);

        const string inserted = "intro\nnew\n\n## C\nc body\n## D\nd body\n";
        HeadingFold.Remap(folded, deleted, inserted);
        Assert.Equal([3], folded);

        const string typedInHeading = "intro\nnew\n\n## C!\nc body\n## D\nd body\n";
        HeadingFold.Remap(folded, inserted, typedInHeading);
        Assert.Equal([3], folded);

        HeadingFold.Remap(folded, typedInHeading, "intro\nd body\n");
        Assert.Empty(folded);
    }

    [Fact]
    public void Reveal_Unfolds_The_Section_That_A_Line_Typed_Under_Its_Folded_Heading_Joins()
    {
        // Enter at the end of a folded "# A": the fold stays on line 0 and its section now takes in the new line 1.
        const string text = "# A\n\nline1\nline2\n# B";
        var outline = TocExtractor.Extract(text);
        var folded = new HashSet<int> { 0 };
        Assert.True(HeadingFold.IsLineHidden(outline, folded, 1, text));

        Assert.False(HeadingFold.Reveal(folded, outline, text, 0));
        Assert.True(HeadingFold.Reveal(folded, outline, text, 1));

        Assert.Empty(folded);
    }

    [Fact]
    public void Reveal_Unfolds_Every_Fold_Around_The_Line_And_Keeps_The_Others()
    {
        // Line 3 lies in "# A", "## A1" and the fence; "# B" is folded below it.
        const string text = "# A\n## A1\n```\ncode\n```\n# B\nb\n";
        var outline = TocExtractor.Extract(text);
        var folded = new HashSet<int> { 0, 1, 2, 5 };

        Assert.True(HeadingFold.Reveal(folded, outline, text, 3));

        Assert.Equal([5], folded);
        Assert.False(HeadingFold.IsLineHidden(outline, folded, 3, text));
    }

    [Fact]
    public void Reveal_Leaves_Folds_That_Show_The_Line()
    {
        // A folded Setext heading hides its body, not its underline; a heading line is never hidden by its own fold.
        const string text = "A\n===\nbody\n# B\nb\n";
        var outline = TocExtractor.Extract(text);
        var folded = new HashSet<int> { 0, 3 };

        Assert.False(HeadingFold.Reveal(folded, outline, text, 1));
        Assert.False(HeadingFold.Reveal(folded, outline, text, 3));

        Assert.Equal([0, 3], folded.Order());
    }

    [Fact]
    public void Trailing_Blank_Lines_Do_Not_Make_A_List_Item_Foldable()
    {
        Assert.Empty(ListFold.Ranges("- a\n\nText"));
        Assert.Equal([new FenceRange(0, 1)], ListFold.Ranges("- a\n  - b\n\nText"));
        Assert.Equal([new FenceRange(0, 3)], ListFold.Ranges("- a\n\n  more\n  end\n\nText"));
    }

    [Fact]
    public void Tabs_Indent_To_The_Next_Multiple_Of_Four()
    {
        Assert.Equal([new FenceRange(0, 1)], ListFold.Ranges("  - parent\n\t- child"));
    }

    [Fact]
    public void List_Markers_Follow_CommonMark_And_Thematic_Breaks_Are_Not_Items()
    {
        Assert.Equal([new FenceRange(0, 1)], ListFold.Ranges("1) step\n   detail"));
        Assert.Equal([new FenceRange(0, 1)], ListFold.Ranges("-\tTab item\n  child"));
        Assert.Equal([new FenceRange(0, 1)], ListFold.Ranges("-\n  child"));
        Assert.Empty(ListFold.Ranges("* * *\n  indented"));
        Assert.Empty(ListFold.Ranges("- - -\n  indented"));
    }
}
