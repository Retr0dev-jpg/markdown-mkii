using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class InsertCommandTests
{
    [Theory]
    [InlineData("Some text", 9, "Some text\n\n---\n")]
    [InlineData("Para\n", 5, "Para\n\n---\n")]
    [InlineData("Para\n\nNext", 5, "Para\n\n---\n\nNext")]
    [InlineData("Para\n\n", 6, "Para\n\n---\n")]
    [InlineData("Some text", 5, "Some \n\n---\ntext")]
    public void HorizontalRuleIsNeverASetextUnderline(string text, int caret, string expected)
    {
        var result = MarkdownEditing.InsertHorizontalRule(text, caret);
        Assert.Equal(expected, result.Text);
        Assert.Equal(expected.IndexOf("---\n", StringComparison.Ordinal) + 4, result.SelectionStart);
        var html = DocumentParser.ToHtml(result.Text);
        Assert.Contains("<hr", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<h2", html, StringComparison.Ordinal);
    }

    [Fact]
    public void HorizontalRuleAtTheStartDoesNotOpenFrontMatter()
    {
        const string text = "Intro\n\n---\n\nEnd";
        var result = MarkdownEditing.InsertHorizontalRule(text, 0);
        Assert.Equal("***\n" + text, result.Text);
        Assert.Equal(4, result.SelectionStart);
        Assert.False(FrontMatter.TrySplit(result.Text, out _, out _));
        Assert.Equal("***\n", MarkdownEditing.InsertHorizontalRule(string.Empty, 0).Text);
    }
}
