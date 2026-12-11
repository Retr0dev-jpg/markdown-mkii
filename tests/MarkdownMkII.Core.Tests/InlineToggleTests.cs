using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class InlineToggleTests
{
    [Theory]
    [InlineData("**a** and **b**", "a and b")]
    [InlineData("***a*** and **b**", "*a* and b")]
    [InlineData("**a** `x**y` **b**", "a `x**y` b")]
    public void BoldToggleUnwrapsEverySpanInASelectionAcrossSpans(string text, string expected)
    {
        var result = MarkdownEditing.ToggleBold(text, 0, text.Length);
        Assert.Equal(expected, result.Text);
        Assert.Equal(new EditResult(expected, 0, expected.Length), result);
    }

    [Theory]
    [InlineData("*x* y *z*", "x y z")]
    [InlineData("*a* 2 * 3 *b*", "a 2 * 3 b")]
    public void ItalicToggleUnwrapsEverySpanInASelectionAcrossSpans(string text, string expected)
        => Assert.Equal(expected, MarkdownEditing.ToggleItalic(text, 0, text.Length).Text);

    [Fact]
    public void ASingleSpanStillUnwrapsOnlyItsOwnMarkers()
    {
        Assert.Equal("a * b", MarkdownEditing.ToggleBold("**a * b**", 0, 9).Text);
        Assert.Equal("*both*", MarkdownEditing.ToggleBold("***both***", 0, 10).Text);
    }
}
