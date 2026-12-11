using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class ProtectedBlockTests
{
    private const string IndentedCode = "Para\n\n    x = \"a\" -- b\n    y = 1\n";

    [Fact]
    public void WholeDocumentCommandsLeaveIndentedCodeAndHtmlBlocksAlone()
    {
        Assert.Equal("Para\n\n    x = \"a\" -- b\n    y = 1\n", MarkdownEditing.ApplyTypographer(IndentedCode).Text);
        const string html = "<div class=\"note\">\n\"quoted\" -- text\n</div>\n\n\"Prose\" -- here\n";
        Assert.Equal("<div class=\"note\">\n\"quoted\" -- text\n</div>\n\n“Prose” – here\n", MarkdownEditing.ApplyTypographer(html).Text);
        Assert.Equal("# 1 A\n\n    # not a heading\n", MarkdownEditing.NumberHeadings("# A\n\n    # not a heading\n").Text);
    }

    [Fact]
    public void ReflowAndJoinLeaveIndentedCodeAlone()
    {
        var inCode = IndentedCode.IndexOf('x');
        Assert.Equal(IndentedCode, MarkdownEditing.ReflowParagraph(IndentedCode, inCode, 0, 80).Text);
        Assert.Equal(IndentedCode, MarkdownEditing.JoinLines(IndentedCode, inCode, 0).Text);
    }
}
