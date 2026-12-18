using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

public class TablePreviewTests
{
    private static string Table(int rows, int columns, Func<int, int, string> cell)
    {
        var lines = new List<string>
        {
            "| " + string.Join(" | ", Enumerable.Range(0, columns).Select(c => "H" + c)) + " |",
            "|" + string.Concat(Enumerable.Repeat("---|", columns))
        };
        lines.AddRange(Enumerable.Range(0, rows).Select(r => "| " + string.Join(" | ", Enumerable.Range(0, columns).Select(c => cell(r, c))) + " |"));
        return string.Join('\n', lines) + "\n";
    }

    [Fact]
    public void Large_Tables_Are_Truncated_To_The_Shown_Rows_And_Columns()
    {
        var preview = PreviewBuilder.Build(Table(60, 25, (r, c) => $"r{r}c{c}"));

        var grid = Assert.IsType<TableBlockIr>(Assert.Single(preview.Blocks)).Grid;
        Assert.True(grid.Truncated);
        Assert.Equal(61, grid.TotalRows);
        Assert.Equal(25, grid.TotalColumns);
        Assert.Equal(PreviewBuilder.MaxTableColumns, Assert.Single(grid.Header).Count);
        Assert.Equal(PreviewBuilder.MaxTableRows, grid.Rows.Count);
        Assert.All(grid.Rows, row => Assert.Equal(PreviewBuilder.MaxTableColumns, row.Count));
        Assert.Equal("r49c19", Assert.IsType<TextInline>(Assert.Single(grid.Rows[^1][^1])).Text.Trim());
    }

    [Fact]
    public void Hidden_Rows_Are_Not_Converted()
    {
        // Embeds in rows past the limit would use up the embed budget of the note.
        var table = Table(80, 1, (r, _) => r < PreviewBuilder.MaxTableRows ? "text" : "![[#S]]");
        var markdown = "# S\nSection\n\n# Table\n" + table + "\n![[#S]] ![[#S]] ![[#S]]\n";
        var preview = PreviewBuilder.Build(markdown, Path.Combine(Path.GetTempPath(), "mkii-table-" + Guid.NewGuid().ToString("N") + ".md"));

        var after = preview.Blocks.OfType<ParagraphBlockIr>().Last().Inlines.OfType<WikiEmbedInline>().ToList();
        Assert.Equal(3, after.Count);
        Assert.All(after, embed => Assert.False(embed.Missing));
    }
}
