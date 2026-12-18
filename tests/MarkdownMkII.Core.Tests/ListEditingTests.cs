using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;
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

    [Fact]
    public void SortListItems_Moves_Each_Item_With_Its_Children()
    {
        Assert.Equal("- apple\n  - red\n- zebra\n  - stripes\n", Sorted("- zebra\n  - stripes\n- apple\n  - red\n", 0));
        Assert.Equal("- parent\n  - a\n  - b\n- other\n", Sorted("- parent\n  - b\n  - a\n- other\n", "- parent\n".Length));
        Assert.Equal("- a\n  continued\n- b\n", Sorted("- b\n- a\n  continued\n", 0));
        Assert.Equal("- a\n\n- b\n\n- c\nAfter\n", Sorted("- c\n\n- a\n\n- b\nAfter\n", 0));
        Assert.Equal("- Élan\n- item 2\n- item 10\n- zero\n", Sorted("- zero\n- item 10\n- Élan\n- item 2\n", 0));
    }

    [Fact]
    public void SortListItems_Keeps_The_Numbering_Of_Ordered_Items()
    {
        Assert.Equal("1. a\n2. b\n3. c\n", Sorted("1. c\n2. a\n3. b\n", 0));
        Assert.Equal("1) a\n1) b\n", Sorted("1) b\n1) a\n", 0));
    }

    [Fact]
    public void ConvertList_Numbers_Each_Level_And_Keeps_Children_Nested()
    {
        var ordered = MarkdownEditing.ConvertList("- a\n  - a1\n  - a2\n- b\n", 0, 0, ordered: true)!.Value.Text;
        Assert.Equal("1. a\n   1. a1\n   2. a2\n2. b\n", ordered);
        Assert.Equal(2, Lists(ordered));
        Assert.Equal("- a\n  - a1\n- b\n", MarkdownEditing.ConvertList("1. a\n   1. a1\n2. b\n", 0, 0, ordered: false)!.Value.Text);
        Assert.Equal("1. [ ] a\n   1. b\n", MarkdownEditing.ConvertList("- [ ] a\n  - b\n", 0, 0, ordered: true)!.Value.Text);

        const string twoLists = "- a\n\nText\n\n- b\n";
        Assert.Equal("1. a\n\nText\n\n1. b\n", MarkdownEditing.ConvertList(twoLists, 0, twoLists.Length, ordered: true)!.Value.Text);
    }

    [Fact]
    public void IndentList_Nests_The_Item_Under_The_Previous_Sibling()
    {
        var nested = MarkdownEditing.IndentList("1. item\n2. sub\n", "1. item\n".Length, 0)!.Value;
        Assert.Equal("1. item\n   1. sub\n", nested.Text);
        Assert.Equal(2, Lists(nested.Text));
        Assert.Equal("1. a\n   1. a1\n   2. b\n", MarkdownEditing.IndentList("1. a\n   1. a1\n2. b\n", "1. a\n   1. a1\n".Length, 0)!.Value.Text);
        Assert.Equal("- a\n  - b\n    - c\n", MarkdownEditing.IndentList("- a\n- b\n  - c\n", 4, 0)!.Value.Text);
        Assert.Equal("- a\n  - b\n  - c\n", MarkdownEditing.IndentList("- a\n- b\n- c\n", 4, 7)!.Value.Text);
        Assert.Null(MarkdownEditing.IndentList("- a\n- b\n", 0, 0));
        Assert.Null(MarkdownEditing.IndentList("text\n\n- a\n", 0, 9));

        var outdented = MarkdownEditing.OutdentList(nested.Text, nested.Text.LastIndexOf("1.", StringComparison.Ordinal), 0)!.Value.Text;
        Assert.Equal("1. item\n1. sub\n", outdented);
        Assert.Equal("- a\n- b\n  - c\n", MarkdownEditing.OutdentList("- a\n  - b\n    - c\n", 8, 0)!.Value.Text);
        Assert.Null(MarkdownEditing.OutdentList("- a\n", 0, 0));
    }

    [Fact]
    public void CycleBulletMarker_Without_A_Selection_Changes_The_Whole_List()
    {
        var cycled = MarkdownEditing.CycleBulletMarker("- a\n- b\n  - child\n- c\n", 4, 0)!.Value.Text;
        Assert.Equal("* a\n* b\n  - child\n* c\n", cycled);
        Assert.Equal(2, Lists(cycled));
        Assert.Equal("- a\n* b\n- c\n", MarkdownEditing.CycleBulletMarker("- a\n- b\n- c\n", 4, 3)!.Value.Text);
    }

    [Fact]
    public void Task_Commands_Recognise_Plus_Tasks()
    {
        Assert.Equal("+ [x] done\n- [ ] b\n", MarkdownEditing.LinesToTaskList("+ [x] done\n- b\n", 0, 14)!.Value.Text);
        Assert.Null(MarkdownEditing.LinesToTaskList("+ [x] done\n", 0, 0));
        Assert.Equal("done\nopen\n", MarkdownEditing.TaskListToLines("+ [x] done\n+ [ ] open\n", 0, 20)!.Value.Text);
    }

    [Fact]
    public void List_And_Task_Commands_Leave_Fenced_Code_Alone()
    {
        const string text = "```diff\n- old\n+ new\n- b\n```\n";
        var caret = text.IndexOf("- old", StringComparison.Ordinal);

        Assert.Null(MarkdownEditing.SortListItems(text, caret, 0));
        Assert.Null(MarkdownEditing.ConvertList(text, caret, 0, ordered: true));
        Assert.Null(MarkdownEditing.CycleBulletMarker(text, caret, 0));
        Assert.Null(MarkdownEditing.IndentList(text, text.IndexOf("- b", StringComparison.Ordinal), 0));
        Assert.Null(MarkdownEditing.OutdentList(text, caret, 0));
        Assert.Null(MarkdownEditing.LinesToTaskList(text, caret, 0));
        Assert.Null(MarkdownEditing.TaskListToLines("```\n- [ ] x\n```\n", 4, 0));
        Assert.Null(MarkdownEditing.DuplicateListItem(text, caret, 0));
        Assert.Null(MarkdownEditing.MoveListItem(text, caret, 0, 1));
        Assert.Null(MarkdownEditing.MoveListItem("- a\n```\n- b\n```\n", 0, 0, 1));
        Assert.Null(MarkdownEditing.DeleteListItem(text, caret, 0));
        Assert.Null(MarkdownEditing.ListToTable(text, caret, 0));
    }

    private static string Sorted(string text, int caret) => MarkdownEditing.SortListItems(text, caret, 0)!.Value.Text;

    private static int Lists(string markdown)
        => Markdig.Markdown.Parse(markdown, PipelineFactory.Preview).Descendants<ListBlock>().Count();
}
