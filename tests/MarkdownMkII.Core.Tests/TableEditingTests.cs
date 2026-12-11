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
}

internal static class ParsedTable
{
    /// <summary>Body and header rows of the first table Markdig finds, or -1 when the text has no table.</summary>
    public static int Rows(string markdown)
    {
        var table = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview).Descendants<Table>().FirstOrDefault();
        return table?.Count ?? -1;
    }
}
