using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class FoldingTests
{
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
