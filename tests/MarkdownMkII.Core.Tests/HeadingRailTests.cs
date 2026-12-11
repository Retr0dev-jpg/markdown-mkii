using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class HeadingRailTests
{
    [Fact]
    public void Marks_Span_The_Whole_Document_And_Keep_The_Current_Section()
    {
        var outline = TocExtractor.Extract(string.Concat(Enumerable.Range(0, 60).Select(i => $"## H{i}\n\ntext\n\n")));
        const int lineCount = (60 * 4) + 1;

        var end = HeadingRail.Plan(outline, lineCount, 600, currentLine: 236);
        Assert.Equal(24, end.Count);
        Assert.Equal("H0", end[0].Title);
        Assert.Equal("H59", end[^1].Title);
        Assert.Contains(end, mark => mark.Current && mark.Title == "H59");

        var middle = HeadingRail.Plan(outline, lineCount, 600, currentLine: (4 * 30) + 2);
        Assert.Equal(24, middle.Count);
        Assert.Contains(middle, mark => mark.Current && mark.Title == "H30");
        Assert.True(middle.Zip(middle.Skip(1)).All(pair => pair.First.Line < pair.Second.Line));
    }
}
