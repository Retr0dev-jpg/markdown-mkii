using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class TypographerTests
{
    [Theory]
    [InlineData("| a | b |\n| --- | :---: |\n| \"1\" | 2 |", "| a | b |\n| --- | :---: |\n| “1” | 2 |")]
    [InlineData("a | b\n--- | ---\n1 | 2", "a | b\n--- | ---\n1 | 2")]
    [InlineData("| a |\n|-----|\n| b |", "| a |\n|-----|\n| b |")]
    [InlineData("Title\n--\n", "Title\n--\n")]
    public void StructuralLinesKeepTheirDashes(string text, string expected)
    {
        var result = MarkdownEditing.ApplyTypographer(text).Text;
        Assert.Equal(expected, result);
        if (text.Contains('|'))
            Assert.Contains("<table>", DocumentParser.ToHtml(result), StringComparison.Ordinal);
    }
}
