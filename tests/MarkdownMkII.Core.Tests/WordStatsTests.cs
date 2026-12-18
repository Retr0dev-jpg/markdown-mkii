using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class WordStatsTests
{
    [Fact]
    public void Counts_Words_And_Selection()
    {
        var stats = WordStats.Compute("uno due tre", 0, 3);
        Assert.Equal(3, stats.Words);
        Assert.Equal(1, stats.SelectedWords);
        Assert.Equal(11, stats.Characters);
        Assert.True(stats.ReadingTime >= TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Characters_Count_Code_Points_And_Words_Keep_Combining_Marks()
    {
        var stats = WordStats.Compute("👍 nai\u0308ve", 0, 2);
        Assert.Equal(7, stats.Characters);
        Assert.Equal(6, stats.CharactersNoSpaces);
        Assert.Equal(1, stats.SelectedCharacters);
        Assert.Equal(1, WordStats.CountWords("nai\u0308ve"));
        Assert.Equal(1, WordStats.CountWords("cafe\u0301"));
    }

    [Fact]
    public async Task Selection_Characters_Count_Like_The_Totals()
    {
        var metrics = new MarkdownMkII.Core.Editor.EditorTextMetrics("👍 nai\u0308ve");
        Assert.Equal(1, (await metrics.SelectionAsync(0, 2)).SelectedCharacters);
        Assert.Equal(5, (await metrics.SelectionAsync(3, 6)).SelectedCharacters);
    }
}
