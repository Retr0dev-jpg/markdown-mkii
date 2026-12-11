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
}
