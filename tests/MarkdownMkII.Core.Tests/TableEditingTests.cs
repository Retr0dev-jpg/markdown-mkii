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
    public void Body_Rows_Of_Dashes_Are_Data()
    {
        const string table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n| - | - |\n";
        var dashes = table.IndexOf("| - |", StringComparison.Ordinal);
        var two = table.IndexOf('2');

        Assert.Equal("A,B\n1,2\n-,-\n", MarkdownEditing.TableToDelimited(table, 0));
        Assert.Contains("<tr><td>-</td><td>-</td></tr>", MarkdownEditing.TableToHtml(table, 0));
        Assert.Equal("- 1 — 2\n- - — -\n", MarkdownEditing.TableToList(table, 0, 0)!.Value.Text);
        Assert.Equal("| A   | B   |\n| --- | --- |\n| 1   | 2   |\n| -   | -   |\n", MarkdownEditing.FormatTable(table, 0, 0)!.Value.Text);
        Assert.Equal("| A | B |\n| :---: | --- |\n| 1 | 2 |\n| - | - |\n", MarkdownEditing.AlignTableColumn(table, 2, 0, "center")!.Value.Text);
        Assert.Equal(new EditResult(table, dashes + 2, 1), MarkdownEditing.AdvanceTableCell(table, two, 0, reverse: false));
        Assert.Equal(new EditResult(table, two, 1), MarkdownEditing.AdvanceTableCell(table, dashes + 2, 0, reverse: true));
        Assert.Equal("| A | B |\n| --- | --- |\n| - | - |\n| 1 | 2 |\n", MarkdownEditing.MoveTableRow(table, dashes, 0, -1)!.Value.Text);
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

    [Fact]
    public void Caret_In_An_Empty_Cell_Or_After_A_Pipe_Picks_That_Column()
    {
        var table = MarkdownEditing.InsertTable(string.Empty, 0, 1, 3).Text;
        var body = table.LastIndexOf('\n', table.Length - 2) + 1;
        Assert.Equal("|  |   |  |\n", table[body..]);

        Assert.Equal("| Col1 | Col3 |\n| --- | --- |\n|  |  |\n", MarkdownEditing.DeleteTableColumn(table, body + 5, 0)!.Value.Text);
        Assert.Equal(body + 10, MarkdownEditing.AdvanceTableCell(table, body + 5, 0, reverse: false)!.Value.SelectionStart);
        Assert.Equal(body + 3, MarkdownEditing.AdvanceTableCell(table, body + 5, 0, reverse: true)!.Value.SelectionStart);

        const string qty = "| Name | Qty |\n| --- | --- |\n| a | 1 |\n";
        var afterPipe = qty.IndexOf("| Qty", StringComparison.Ordinal) + 1;
        Assert.Equal("| Name |\n| --- |\n| a |\n", MarkdownEditing.DeleteTableColumn(qty, afterPipe, 0)!.Value.Text);
        Assert.Equal("| Qty | Name |\n| --- | --- |\n| 1 | a |\n", MarkdownEditing.MoveTableColumn(qty, afterPipe, 0, -1)!.Value.Text);
        Assert.Equal(qty, MarkdownEditing.MoveTableColumn(qty, afterPipe, 0, 1)!.Value.Text);
        Assert.Equal("| Qty | Name |\n| --- | --- |\n| 1 | a |\n", MarkdownEditing.MoveTableColumn(qty, afterPipe - 1, 0, 1)!.Value.Text);
    }

    [Fact]
    public void Rewritten_And_New_Rows_Keep_The_Table_Indentation()
    {
        const string text = "- item\n\n  | a | b |\n  | --- | --- |\n  | 1 | 2 |\n";
        var header = text.IndexOf("| a", StringComparison.Ordinal) + 2;
        var last = text.IndexOf('2', StringComparison.Ordinal);
        Assert.True(ParsedTable.InListItem(text));

        var formatted = MarkdownEditing.FormatTable(text, header, 0)!.Value.Text;
        Assert.Equal("- item\n\n  | a   | b   |\n  | --- | --- |\n  | 1   | 2   |\n", formatted);
        Assert.True(ParsedTable.InListItem(formatted));
        Assert.Equal("- item\n\n  | b | a |\n  | --- | --- |\n  | 2 | 1 |\n", MarkdownEditing.MoveTableColumn(text, header, 0, 1)!.Value.Text);
        Assert.Equal("- item\n\n  | a | 1 |\n  | --- | --- |\n  | b | 2 |\n", MarkdownEditing.TransposeTable(text, header, 0)!.Value.Text);
        Assert.Equal(text + "  |  |  |\n", MarkdownEditing.AddTableRow(text, last, 0)!.Value.Text);
        Assert.Equal(text + "  |  |  |\n", MarkdownEditing.AdvanceTableCell(text, last, 0, reverse: false)!.Value.Text);
    }

    [Theory]
    [InlineData("| A | B |\n| --- | --- |\n| 1 | 2 |\n", 2, "| A |  | B |\n| --- | --- | --- |\n| 1 |  | 2 |\n")]
    [InlineData("|a|b|\n|-|-|\n|1|2|", 3, "| a | b |  |\n| - | - | --- |\n| 1 | 2 |  |")]
    [InlineData("| A | B |\r\n| :-- | --: |\r\n| 1 | 2 |\r\n", 6, "| A | B |  |\r\n| :-- | --: | --- |\r\n| 1 | 2 |  |\r\n")]
    [InlineData("| A | B \\| |\n| --- | --- |\n| 1 | 2 |", 2, "| A |  | B \\| |\n| --- | --- | --- |\n| 1 |  | 2 |")]
    public void AddTableColumn_Inserts_A_Cell_After_The_Caret_Column(string table, int caret, string expected)
    {
        var added = MarkdownEditing.AddTableColumn(table, caret, 0)!.Value.Text;

        Assert.Equal(expected, added);
        Assert.Equal(3, ParsedTable.Columns(added));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Column_Commands_Keep_The_Caret_On_The_Moved_Column(string newline)
    {
        var table = string.Join(newline, "| A | B | C |", "| --- | --- | --- |", "| 1 | 2 | 3 |", string.Empty);

        var left = MarkdownEditing.MoveTableColumn(table, table.IndexOf('C', StringComparison.Ordinal), 0, -1)!.Value;
        Assert.Equal('C', left.Text[left.SelectionStart]);
        var twice = MarkdownEditing.MoveTableColumn(left.Text, left.SelectionStart, 0, -1)!.Value;
        Assert.Equal(string.Join(newline, "| C | A | B |", "| --- | --- | --- |", "| 3 | 1 | 2 |", string.Empty), twice.Text);
        Assert.Equal('C', twice.Text[twice.SelectionStart]);

        var added = MarkdownEditing.AddTableColumn(table, table.IndexOf('2', StringComparison.Ordinal), 0)!.Value;
        Assert.Equal(string.Join(newline, "| A | B |  | C |", "| --- | --- | --- | --- |", "| 1 | 2 |  | 3 |", string.Empty), added.Text);
        Assert.Equal(table, MarkdownEditing.DeleteTableColumn(added.Text, added.SelectionStart, 0)!.Value.Text);

        var copy = MarkdownEditing.DuplicateTableColumn(table, table.IndexOf('A', StringComparison.Ordinal), 0)!.Value;
        Assert.Equal(copy.Text.IndexOf("A |", 3, StringComparison.Ordinal), copy.SelectionStart);
        var deleted = MarkdownEditing.DeleteTableColumn(table, table.IndexOf('3', StringComparison.Ordinal), 0)!.Value;
        Assert.Equal('2', deleted.Text[deleted.SelectionStart]);
    }

    [Fact]
    public void Format_And_Align_Keep_The_Caret_Inside_Its_Cell()
    {
        const string table = "| Name | Qty |\n|---|---|\n| apple | 10 |\n";
        var caret = table.IndexOf("ple", StringComparison.Ordinal);

        var formatted = MarkdownEditing.FormatTable(table, caret, 0)!.Value;
        Assert.Equal("| Name  | Qty |\n| ----- | --- |\n| apple | 10  |\n", formatted.Text);
        Assert.Equal(formatted.Text.IndexOf("ple", StringComparison.Ordinal), formatted.SelectionStart);

        var aligned = MarkdownEditing.AlignTableColumn(formatted.Text, formatted.Text.IndexOf("Qty", StringComparison.Ordinal) + 1, 0, "right")!.Value;
        Assert.Equal(aligned.Text.IndexOf("Qty", StringComparison.Ordinal) + 1, aligned.SelectionStart);
    }

    [Fact]
    public void Rows_Added_From_The_Header_Go_Below_The_Delimiter_Row()
    {
        const string table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n";
        var delimiter = table.IndexOf("---", StringComparison.Ordinal);

        var added = MarkdownEditing.AddTableRow(table, 2, 0)!.Value;
        Assert.Equal("| A | B |\n| --- | --- |\n|  |  |\n| 1 | 2 |\n", added.Text);
        Assert.Equal(3, ParsedTable.Rows(added.Text));
        Assert.Equal(added.Text, MarkdownEditing.AddTableRow(table, delimiter, 0)!.Value.Text);
        Assert.Equal("| A | B |\n| --- | --- |\n| A | B |\n| 1 | 2 |\n", MarkdownEditing.DuplicateTableRow(table, 2, 0)!.Value.Text);
        Assert.Null(MarkdownEditing.DuplicateTableRow(table, delimiter, 0));

        const string headerOnly = "| A | B |\n| --- | --- |";
        var tab = MarkdownEditing.AdvanceTableCell(headerOnly, headerOnly.IndexOf('B', StringComparison.Ordinal), 0, reverse: false)!.Value;
        Assert.Equal(headerOnly + "\n|  |  |\n", tab.Text);
        Assert.Equal(2, ParsedTable.Rows(tab.Text));
        Assert.Equal(headerOnly + "\n|  |  |\n", MarkdownEditing.AddTableRow(headerOnly, headerOnly.Length, 0)!.Value.Text);
    }

    [Fact]
    public void DeleteTableRow_Keeps_The_Header_And_Delimiter_Rows()
    {
        const string table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n";

        Assert.Null(MarkdownEditing.DeleteTableRow(table, 2, 0));
        Assert.Null(MarkdownEditing.DeleteTableRow(table, table.IndexOf("---", StringComparison.Ordinal), 0));
        var deleted = MarkdownEditing.DeleteTableRow(table, table.IndexOf('1', StringComparison.Ordinal), 0)!.Value;
        Assert.Equal("| A | B |\n| --- | --- |\n| 3 | 4 |\n", deleted.Text);
        var empty = MarkdownEditing.DeleteTableRow(deleted.Text, deleted.Text.IndexOf('3', StringComparison.Ordinal), 0)!.Value;
        Assert.Equal("| A | B |\n| --- | --- |\n", empty.Text);
        Assert.Equal(1, ParsedTable.Rows(empty.Text));
    }

    [Fact]
    public void Moving_A_Row_Down_Keeps_The_Caret_On_That_Row()
    {
        const string table = "| H |\n| --- |\n| a |\n| long text |\n| z |\n";

        var moved = MarkdownEditing.MoveTableRow(table, table.IndexOf("a |", StringComparison.Ordinal), 0, 1)!.Value;
        Assert.Equal("| H |\n| --- |\n| long text |\n| a |\n| z |\n", moved.Text);
        Assert.Equal('a', moved.Text[moved.SelectionStart]);
        var again = MarkdownEditing.MoveTableRow(moved.Text, moved.SelectionStart, 0, 1)!.Value;
        Assert.Equal("| H |\n| --- |\n| long text |\n| z |\n| a |\n", again.Text);
        Assert.Equal('a', again.Text[again.SelectionStart]);
        var up = MarkdownEditing.MoveTableRow(again.Text, again.SelectionStart, 0, -1)!.Value;
        Assert.Equal(moved.Text, up.Text);
        Assert.Equal('a', up.Text[up.SelectionStart]);
    }

    [Fact]
    public void Transposing_A_Single_Column_Keeps_A_Delimiter_Row()
    {
        var transposed = MarkdownEditing.TransposeTable("| A |\n| --- |\n| 1 |\n| 2 |\n", 0, 0)!.Value.Text;

        Assert.Equal("| A | 1 | 2 |\n| --- | --- | --- |\n", transposed);
        Assert.Equal(1, ParsedTable.Rows(transposed));
        Assert.Equal("| A |\n| --- |\n| 1 |\n| 2 |\n", MarkdownEditing.TransposeTable(transposed, 0, 0)!.Value.Text);
    }

    [Fact]
    public void Numeric_Sort_Puts_Empty_Cells_Last_And_Reads_Local_Numbers()
    {
        const string quantities = "| Qty |\n| --- |\n| 9 |\n| 10 |\n|  |\n| 2 |\n";
        Assert.Equal("| Qty |\n| --- |\n| 2 |\n| 9 |\n| 10 |\n|  |\n", MarkdownEditing.SortTableColumn(quantities, 2, 0)!.Value.Text);
        Assert.Equal("| Qty |\n| --- |\n| 10 |\n| 9 |\n| 2 |\n|  |\n", MarkdownEditing.SortTableColumn(quantities, 2, 0, descending: true)!.Value.Text);

        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("it-IT");
            const string prices = "| Price |\n| --- |\n| € 10 |\n| 9,5 € |\n| 25% |\n| 2.5 |\n";
            Assert.Equal("| Price |\n| --- |\n| 2.5 |\n| 9,5 € |\n| € 10 |\n| 25% |\n", MarkdownEditing.SortTableColumn(prices, 2, 0)!.Value.Text);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Text_Sort_Compares_Numbers_By_Value_And_Ignores_Accents_Order()
    {
        const string table = "| Item |\n| --- |\n| zebra |\n| item 10 |\n| Élan |\n| item 2 |\n| apple |\n";

        var sorted = MarkdownEditing.SortTableColumn(table, 2, 0)!.Value.Text;

        Assert.Equal("| Item |\n| --- |\n| apple |\n| Élan |\n| item 2 |\n| item 10 |\n| zebra |\n", sorted);
    }

    [Fact]
    public void Escaped_Pipes_Survive_A_Csv_Round_Trip()
    {
        const string table = "| A | B |\n| --- | --- |\n| a \\| b | c |\n";

        var csv = MarkdownEditing.TableToDelimited(table, 0);
        Assert.Equal("A,B\na | b,c\n", csv);
        Assert.Equal("A\tB\na | b\tc\n", MarkdownEditing.TableToDelimited(table, 0, '\t'));
        Assert.Contains("<td>a | b</td>", MarkdownEditing.TableToHtml(table, 0));
        Assert.Equal(table, MarkdownEditing.InsertTableFromDelimited(string.Empty, 0, 0, csv!).Text);

        var literal = MarkdownEditing.InsertTableFromDelimited(string.Empty, 0, 0, "A\n\"x\\|y\"").Text;
        Assert.Equal("| A |\n| --- |\n| x\\\\\\|y |\n", literal);
        Assert.Contains("<td>x\\|y</td>", Markdig.Markdown.ToHtml(literal, PipelineFactory.Preview));
    }

    [Fact]
    public void Inserted_Lines_Use_The_Line_Ending_Of_The_Document()
    {
        const string table = "| a |\r\n| --- |\r\n| 1 |\r\n";
        var row = table.IndexOf('1', StringComparison.Ordinal);

        Assert.Equal(table + "| |\r\n", MarkdownEditing.AddTableRow(table, row, 0)!.Value.Text);
        Assert.Equal(table + "| |\r\n", MarkdownEditing.AddTableRow(table.TrimEnd(), row, 0)!.Value.Text);
        Assert.Equal(table + "| 1 |\r\n", MarkdownEditing.DuplicateTableRow(table, row, 0)!.Value.Text);
        Assert.Equal("- 1\r\n", MarkdownEditing.TableToList(table, 0, 0)!.Value.Text);
        Assert.Equal("x\r\n| A | B |\r\n| --- | --- |\r\n| 1 | 2 |\r\n", MarkdownEditing.InsertTableFromDelimited("x\r\n", 3, 0, "A,B\n1,2").Text);
        Assert.Equal("- a\r\n- a\r\n", MarkdownEditing.DuplicateListItem("- a\r\n", 0, 0)!.Value.Text);
        Assert.Equal("| Item |\r\n| --- |\r\n| a |\r\n| b |\r\n", MarkdownEditing.ListToTable("- a\r\n- b\r\n", 0, 0)!.Value.Text);
        Assert.Equal("- a\r\n- b\r\n", MarkdownEditing.NormalizeListMarkers("* a\r\n+ b\r\n").Text);
        const string sections = "# A\r\nx\r\n# B\r\ny";
        Assert.Equal("# B\r\ny\r\n# A\r\nx\r\n", MarkdownEditing.MoveHeadingSection(sections, sections.IndexOf("# B", StringComparison.Ordinal), -1)!.Value.Text);
    }

    [Fact]
    public void Format_Pads_Cells_By_Their_Display_Width()
    {
        const string table = "| Task | Done |\n|---|---|\n| Ship | ✅ |\n| 测试 | ❌ |\n| Café | 😀 |\n";

        var formatted = MarkdownEditing.FormatTable(table, 2, 0)!.Value.Text;

        Assert.Equal("| Task | Done |\n| ---- | ---- |\n| Ship | ✅   |\n| 测试 | ❌   |\n| Café | 😀   |\n", formatted);
    }
}

internal static class ParsedTable
{
    /// <summary>Body and header rows of the first table Markdig finds, or -1 when the text has no table.</summary>
    public static int Rows(string markdown) => Find(markdown)?.Count ?? -1;

    /// <summary>Cells in the header row of the first table, or -1 when the text has no table.</summary>
    public static int Columns(string markdown) => Find(markdown) is { Count: > 0 } table ? ((TableRow)table[0]).Count : -1;

    public static bool InListItem(string markdown) => Find(markdown)?.Parent is ListItemBlock;

    private static Table? Find(string markdown)
        => Markdig.Markdown.Parse(markdown, PipelineFactory.Preview).Descendants<Table>().FirstOrDefault();
}
