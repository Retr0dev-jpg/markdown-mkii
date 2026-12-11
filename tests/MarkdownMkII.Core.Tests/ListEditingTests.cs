using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class ListEditingTests
{
    [Fact]
    public void Moving_A_List_Item_Down_Selects_The_Moved_Item()
    {
        var moved = MarkdownEditing.MoveListItem("- a\n- long item\n- z\n", 0, 0, 1)!.Value;
        Assert.Equal("- long item\n- a\n- z\n", moved.Text);
        Assert.Equal("- a", moved.Text.Substring(moved.SelectionStart, moved.SelectionLength));

        var again = MarkdownEditing.MoveListItem(moved.Text, moved.SelectionStart, 0, 1)!.Value;
        Assert.Equal("- long item\n- z\n- a\n", again.Text);
        Assert.Equal("- a", again.Text.Substring(again.SelectionStart, again.SelectionLength));
    }
}
