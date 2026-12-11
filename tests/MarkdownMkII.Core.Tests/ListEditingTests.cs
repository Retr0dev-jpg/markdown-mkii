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

    [Fact]
    public void ListToTable_Never_Drops_Lines_That_Are_Not_List_Items()
    {
        const string mixed = "## Groceries\n- milk\n- eggs\nRemember coupons\n";
        Assert.Null(MarkdownEditing.ListToTable(mixed, 0, mixed.Length));

        const string padded = "Intro\n\n- milk\n- eggs\n\nOutro\n";
        var start = padded.IndexOf("\n\n", StringComparison.Ordinal) + 1;
        var end = padded.IndexOf("Outro", StringComparison.Ordinal);
        var table = MarkdownEditing.ListToTable(padded, start, end - start)!.Value.Text;
        Assert.Equal("Intro\n\n| Item |\n| --- |\n| milk |\n| eggs |\n\nOutro\n", table);
    }

    [Fact]
    public void ListToTable_Takes_The_Whole_List_And_Splits_Only_On_Real_Pipes()
    {
        Assert.Equal("| Item |\n| --- |\n| apple |\n| banana |\n", MarkdownEditing.ListToTable("- apple\n- banana\n", 0, 0)!.Value.Text);
        Assert.Equal(
            "| Col1 | Col2 | Col3 |\n| --- | --- | --- |\n| a \\| b | c |  |\n| d |  | f |\n",
            MarkdownEditing.ListToTable("- a \\| b | c\n- d |  | f\n", 0, 0)!.Value.Text);
        Assert.Equal("| Col1 | Col2 |\n| --- | --- |\n| milk | eggs |\n", MarkdownEditing.ListToTable("- milk, eggs\n", 0, 0)!.Value.Text);
        Assert.Equal("| Col1 | Col2 |\n| --- | --- |\n| a; b | c |\n", MarkdownEditing.ListToTable("- a; b, c\n", 0, 0)!.Value.Text);
    }
}
