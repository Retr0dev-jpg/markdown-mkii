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
