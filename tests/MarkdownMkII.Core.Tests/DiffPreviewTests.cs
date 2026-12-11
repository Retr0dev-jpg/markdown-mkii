using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class DiffPreviewTests
{
    private static string Lines(int count, Func<int, string>? line = null)
        => string.Join('\n', Enumerable.Range(0, count).Select(i => line?.Invoke(i) ?? "line " + i));

    [Fact]
    public void A_Line_Added_Since_The_Previous_Version_Is_A_Plus()
    {
        var rows = DiffPreview.Rows(previous: "a\nb", current: "a\nb\nc");
        Assert.Contains(new DiffLine('+', "c", 2, 2), rows);
        Assert.DoesNotContain(rows, row => row.Kind == '-');
    }

    [Fact]
    public void A_Line_Removed_Since_The_Previous_Version_Is_A_Minus()
    {
        var rows = DiffPreview.Rows(previous: "a\nb\nc", current: "a\nc");
        Assert.Single(rows, row => row.Kind == '-' && row.Text == "b");
        Assert.DoesNotContain(rows, row => row.Kind == '+');
    }

    [Fact]
    public void A_Change_Far_Down_A_Long_Note_Shows_With_Its_Context()
    {
        var previous = Lines(1000);
        var current = Lines(1000, i => i == 900 ? "changed" : "line " + i);
        var rows = DiffPreview.Rows(previous, current);
        Assert.Equal(DiffPreview.Gap, rows[0].Kind);
        Assert.Contains(rows, row => row.Kind == '-' && row.Text == "line 900");
        Assert.Contains(rows, row => row.Kind == '+' && row.Text == "changed");
        Assert.Equal(["line 897", "line 898", "line 899"], rows.Skip(1).Take(3).Select(row => row.Text));
        Assert.Equal(DiffPreview.Gap, rows[^1].Kind);
        Assert.Equal(1 + 3 + 2 + 3 + 1, rows.Count);
    }

    [Fact]
    public void Distant_Changes_Are_Separated_By_One_Gap_And_Close_Ones_Merge()
    {
        var previous = Lines(40);
        var rows = DiffPreview.Rows(previous, Lines(40, i => i is 5 or 30 ? "x" + i : "line " + i));
        Assert.Equal(3, rows.Count(row => row.Kind == DiffPreview.Gap));
        var merged = DiffPreview.Rows(previous, Lines(40, i => i is 5 or 9 ? "x" + i : "line " + i));
        Assert.Equal(2, merged.Count(row => row.Kind == DiffPreview.Gap));
    }

    [Fact]
    public void Identical_Versions_Have_No_Rows()
        => Assert.Empty(DiffPreview.Rows(Lines(10), Lines(10)));
}
