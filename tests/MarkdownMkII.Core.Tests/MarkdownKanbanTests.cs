using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class MarkdownKanbanTests
{
    [Fact]
    public void Kanban_Extracts_And_Moves_Between_Headings()
    {
        var text = """
            # Todo

            - [ ] Write docs

            # Doing

            - [ ] Code

            # Done

            - [x] Ship
            """;
        var columns = MarkdownKanban.Extract(text);
        Assert.Equal(3, columns.Count);
        Assert.Contains(columns, column => column.Name == "Todo" && column.Cards.Count == 1);
        var write = columns.SelectMany(column => column.Cards).Single(card => card.Title.Contains("Write", StringComparison.Ordinal));
        var moved = MarkdownKanban.Move(text, write.Line, 1);
        Assert.Contains("Doing", moved.Text);
        var doing = MarkdownKanban.Extract(moved.Text).Single(column => column.Name == "Doing");
        Assert.Contains(doing.Cards, card => card.Title.Contains("Write", StringComparison.Ordinal));
        var toggled = MarkdownKanban.Toggle(text, write.Line);
        Assert.Contains("- [x] Write docs", toggled.Text);
        var yaml = """
            ---
            kanban: Inbox, Doing, Done
            ---

            - [ ] Draft
            - [x] Shipped
            """;
        var declared = MarkdownKanban.Extract(yaml);
        Assert.Equal(["Inbox", "Doing", "Done"], declared.Select(column => column.Name).ToList());
        Assert.Contains(declared.Single(column => column.Name == "Inbox").Cards, card => card.Title == "Draft");
        Assert.Contains(declared.Single(column => column.Name == "Done").Cards, card => card.Title == "Shipped");
    }

    [Fact]
    public void Moving_To_A_Heading_On_The_Last_Line_Keeps_The_Heading()
    {
        const string text = "---\nkanban: [Todo, Done]\n---\n## Todo\n- [ ] a\n## Done";
        var moved = MarkdownKanban.Move(text, 4, 1);
        Assert.Equal("---\nkanban: [Todo, Done]\n---\n## Todo\n## Done\n- [ ] a\n", moved.Text);
        Assert.Equal("- [ ] a", moved.Text.Substring(moved.SelectionStart, moved.SelectionLength));
    }

    [Fact]
    public void A_Card_Moves_With_Its_Sub_Items_Which_Are_Not_Cards()
    {
        const string text = "## Todo\n- [ ] Card A\n  - [ ] sub 1\n  notes\n- [ ] Card B\n## Done\n- [x] x\n";
        Assert.Equal(["Card A", "Card B"], MarkdownKanban.Extract(text).Single(column => column.Name == "Todo").Cards.Select(card => card.Title));
        var moved = MarkdownKanban.Move(text, 1, 1);
        Assert.Equal("## Todo\n- [ ] Card B\n## Done\n- [ ] Card A\n  - [ ] sub 1\n  notes\n- [x] x\n", moved.Text);

        const string nested = "## Todo\n- Group\n    - [ ] deep\n      detail\n## Done\n- [x] x\n";
        Assert.Equal("## Todo\n- Group\n## Done\n- [ ] deep\n  detail\n- [x] x\n", MarkdownKanban.Move(nested, 2, 1).Text);
    }

    [Fact]
    public void Moving_To_A_Setext_Column_Inserts_After_The_Underline()
    {
        const string text = "Todo\n----\n- [ ] a\n\nDone\n----\n- [x] b\n";
        Assert.Equal("Todo\n----\n\nDone\n----\n- [ ] a\n- [x] b\n", MarkdownKanban.Move(text, 2, 1).Text);
    }

    [Fact]
    public void Extract_Reuses_An_Outline_The_Caller_Already_Has()
    {
        const string text = "# Todo\n- [ ] a\n# Done\n- [x] b\n";
        var columns = MarkdownKanban.Extract(text, TocExtractor.Extract(text));
        Assert.Equal(MarkdownKanban.Extract(text).Select(column => (column.Name, column.Cards.Count)), columns.Select(column => (column.Name, column.Cards.Count)));
    }
}
