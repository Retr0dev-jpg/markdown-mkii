using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class HtmlCommentTests
{
    [Theory]
    [InlineData("Use `<!-- note -->` to hide text")]
    [InlineData("```\n<!-- inside an unclosed fence -->\n")]
    [InlineData("    <!-- indented code -->\n")]
    [InlineData("---\ntitle: <!-- not html -->\n---\nbody")]
    public void StripHtmlCommentsKeepsCommentsThatAreCode(string text)
        => Assert.Null(MarkdownEditing.StripHtmlComments(text));

    [Fact]
    public void StripHtmlCommentsStillRemovesRealComments()
    {
        Assert.Equal("a  b\n```\n<!-- keep -->\n```\n", MarkdownEditing.StripHtmlComments("a <!-- x --> b\n```\n<!-- keep -->\n```\n")!.Value.Text);
        Assert.Equal("```\n<!--\n```\ntext  end", MarkdownEditing.StripHtmlComments("```\n<!--\n```\ntext <!-- real --> end")!.Value.Text);
        Assert.Equal("one\n\ntwo", MarkdownEditing.StripHtmlComments("one\n<!-- several\nlines -->\ntwo")!.Value.Text);
    }
}
