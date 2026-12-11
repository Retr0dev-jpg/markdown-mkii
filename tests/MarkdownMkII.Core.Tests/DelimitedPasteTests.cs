using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class DelimitedPasteTests
{
    [Theory]
    [InlineData("Ciao Marco, come stai?\n\nTutto bene, grazie.")]
    [InlineData("First, we do X.\n\nThen, we do Y.")]
    [InlineData("Hi Marco,\nThanks, see you")]
    [InlineData("foo(a, b);\nbar(c, d);")]
    [InlineData("- apples, pears\n- milk, eggs")]
    [InlineData("A,B\n1,2")]
    [InlineData("Nome;Età\nMario;30")]
    [InlineData("\tfoo();\n\tbar();")]
    [InlineData("a\tb\nc")]
    [InlineData("- a\tb\n- c\td")]
    [InlineData("# Title\tx\n## Sub\ty")]
    public void Paste_Keeps_Text_That_Is_Not_A_Spreadsheet_Copy(string pasted)
        => Assert.False(MarkdownTables.TryFromDelimited(pasted, out _));

    [Fact]
    public void Paste_Converts_Tab_Separated_Rows_With_The_Same_Cell_Count()
    {
        Assert.True(MarkdownTables.TryFromDelimited("A\tB\n1\t2\n", out var table));
        Assert.Equal("| A | B |\n| --- | --- |\n| 1 | 2 |\n", table);

        Assert.True(MarkdownTables.TryFromDelimited("A\tB\tC\r\n1\t\t3\r\n", out var gaps));
        Assert.Equal("| A | B | C |\n| --- | --- | --- |\n| 1 |  | 3 |\n", gaps);
    }

    [Fact]
    public void Paste_Keeps_An_Empty_Top_Left_Cell()
    {
        Assert.True(MarkdownTables.TryFromDelimited("\tQ1\tQ2\nNord\t10\t20\nSud\t5\t7\n  \n", out var table));
        Assert.Equal("|  | Q1 | Q2 |\n| --- | --- | --- |\n| Nord | 10 | 20 |\n| Sud | 5 | 7 |\n", table);
    }

    [Fact]
    public void Separator_Detection_Counts_Semicolons_And_Follows_The_Quote_Rule_Of_The_Parser()
    {
        Assert.Equal("| Nome | Età |\n| --- | --- |\n| Mario | 1,50 |\n", Table("Nome;Età\nMario;1,50"));
        Assert.Equal("| TV 27\" | 300 |\n| --- | --- |\n| Radio | 50 |\n", Table("TV 27\"\t300\nRadio\t50"));
        Assert.True(MarkdownTables.TryFromDelimited("TV 27\"\t300\nRadio\t50", out _));
        Assert.Equal("| a | Rossi, Mario |\n| --- | --- |\n", Table("a, \"Rossi, Mario\""));
        Assert.Equal("| a | b;c |\n| --- | --- |\n", Table("a,\"b;c\""));
    }

    private static string Table(string csv) => MarkdownEditing.InsertTableFromDelimited(string.Empty, 0, 0, csv).Text;
}
