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

    [Theory]
    [InlineData("Text <!-- TODO: private --> end", "Text <!-- TODO: private --> end")]
    [InlineData("<span style=\"color: red\">\"hi\"</span>", "<span style=\"color: red\">“hi”</span>")]
    [InlineData("[spec](spec.md \"Draft\") -- ok", "[spec](spec.md \"Draft\") – ok")]
    [InlineData("See [[a--b]] and [x](a--b.md)", "See [[a--b]] and [x](a--b.md)")]
    [InlineData("Math $a--b$ and \"q\"", "Math $a--b$ and “q”")]
    [InlineData("[ref]: https://x.org \"Title\"", "[ref]: https://x.org \"Title\"")]
    public void TypographerLeavesMarkupAlone(string text, string expected)
        => Assert.Equal(expected, MarkdownEditing.ApplyTypographer(text).Text);

    [Fact]
    public void CommentsOverSeveralLinesStayComments()
    {
        const string text = "Visible -- text <!-- hidden\n\"secret\" -- note -->\nafter -- this";
        var result = MarkdownEditing.ApplyTypographer(text).Text;
        Assert.Equal("Visible – text <!-- hidden\n\"secret\" -- note -->\nafter – this", result);
        Assert.Contains("<!-- hidden", DocumentParser.ToHtml(result), StringComparison.Ordinal);
    }
}
