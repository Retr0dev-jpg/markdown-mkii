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

    [Theory]
    [InlineData("  - child")]
    [InlineData("plain")]
    public void CommentToggleTwiceRestoresTheLine(string line)
    {
        var text = "- parent\n" + line + "\n";
        var caret = text.IndexOf(line, StringComparison.Ordinal) + 1;
        var wrapped = MarkdownEditing.ToggleHtmlComment(text, caret, 0);
        Assert.Equal(text, MarkdownEditing.ToggleHtmlComment(wrapped.Text, caret, 0).Text);
    }

    [Fact]
    public void UncommentingKeepsTheIndentationBeforeTheComment()
        => Assert.Equal("- a\n  indented\n", MarkdownEditing.ToggleHtmlComment("- a\n  <!-- indented -->\n", 6, 0).Text);

    [Fact]
    public void CommentToggleTwiceRestoresASelection()
    {
        var wrapped = MarkdownEditing.ToggleHtmlComment("x b y", 1, 3);
        Assert.Equal("x<!--  b  -->y", wrapped.Text);
        Assert.Equal(new EditResult("x b y", 1, 3), MarkdownEditing.ToggleHtmlComment(wrapped.Text, wrapped.SelectionStart, wrapped.SelectionLength));
        Assert.Equal("a\nb", MarkdownEditing.ToggleHtmlComment("<!-- a -->\nb", 0, 11).Text);
        Assert.Equal("  - child", MarkdownEditing.ToggleHtmlComment("<!--   - child -->", 0, 0).Text);
    }
}
