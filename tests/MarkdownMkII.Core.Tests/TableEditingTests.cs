using Markdig.Extensions.Tables;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class TableEditingTests
{
    [Theory]
    [InlineData("|-|-|")]
    [InlineData("|:-|-:|")]
    public void Short_Delimiter_Rows_Stay_Under_The_Header(string delimiter)
    {
        var table = "| Name | N |\n" + delimiter + "\n| b | 1 |\n| a | 2 |\n";

        var sorted = MarkdownEditing.SortTableColumn(table, 2, 0, descending: true);

        Assert.Equal("| Name | N |\n" + delimiter + "\n| b | 1 |\n| a | 2 |\n", sorted!.Value.Text);
        Assert.Equal(3, ParsedTable.Rows(sorted.Value.Text));
        var ascending = MarkdownEditing.SortTableColumn(table, 2, 0, descending: false);
        Assert.Equal("| Name | N |\n" + delimiter + "\n| a | 2 |\n| b | 1 |\n", ascending!.Value.Text);
    }

    [Fact]
    public void Short_Delimiter_Rows_Are_Not_Data()
    {
        const string table = "| A | B |\n|-|-|\n| 1 | 2 |\n";

        Assert.Contains("| :---: |", MarkdownEditing.AlignTableColumn(table, 2, 0, "center")!.Value.Text);
        Assert.Equal("A,B\n1,2\n", MarkdownEditing.TableToDelimited(table, 0));
        Assert.Equal("| A | 1 |\n| --- | --- |\n| B | 2 |\n", MarkdownEditing.TransposeTable(table, 0, 0)!.Value.Text);
        Assert.Null(MarkdownEditing.MoveTableRow(table, table.IndexOf("| 1", StringComparison.Ordinal), 0, -1));
    }

    [Fact]
    public void Pipe_Lines_Without_A_Delimiter_Row_Are_Not_A_Table()
    {
        const string verse = "| Roses are red\nA paragraph\n";
        Assert.Null(MarkdownEditing.AdvanceTableCell(verse, "| Roses are red".Length, 0, reverse: false));
        Assert.Null(MarkdownEditing.AdvanceTableCell(verse, 0, 0, reverse: true));

        const string header = "| a | b |\n| c | d |\n";
        Assert.Null(MarkdownEditing.AdvanceTableCell(header, 2, 0, reverse: false));
        Assert.Null(MarkdownEditing.AddTableRow(header, 2, 0));
        Assert.Null(MarkdownEditing.FormatTable(header, 2, 0));
        Assert.Null(MarkdownEditing.TableToDelimited(header, 2));
    }

    [Fact]
    public void Pipes_Inside_Code_Spans_Stay_In_The_Cell()
    {
        const string table = "| Cmd | Info |\n| --- | --- |\n| `a|b` | x |\n";

        var formatted = MarkdownEditing.FormatTable(table, 2, 0)!.Value.Text;

        Assert.Equal("| Cmd   | Info |\n| ----- | ---- |\n| `a|b` | x    |\n", formatted);
        Assert.Equal(2, ParsedTable.Columns(formatted));
        Assert.Equal("Cmd,Info\n`a|b`,x\n", MarkdownEditing.TableToDelimited(table, 0));
        Assert.Equal("A,B\n``x|y``,z\n", MarkdownEditing.TableToDelimited("| A | B |\n|---|---|\n| ``x|y`` | z |", 0));
        Assert.Equal("A,B\n`x,y\n", MarkdownEditing.TableToDelimited("| A | B |\n|---|---|\n| `x | y |", 0));
    }
}

internal static class ParsedTable
{
    /// <summary>Body and header rows of the first table Markdig finds, or -1 when the text has no table.</summary>
    public static int Rows(string markdown) => Find(markdown)?.Count ?? -1;

    /// <summary>Cells in the header row of the first table, or -1 when the text has no table.</summary>
    public static int Columns(string markdown) => Find(markdown) is { Count: > 0 } table ? ((TableRow)table[0]).Count : -1;

    private static Table? Find(string markdown)
        => Markdig.Markdown.Parse(markdown, PipelineFactory.Preview).Descendants<Table>().FirstOrDefault();
}
