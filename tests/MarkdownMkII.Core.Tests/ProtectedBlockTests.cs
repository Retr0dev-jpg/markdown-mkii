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

    [Fact]
    public void LineCommandsLeaveCodeAndFrontMatterAlone()
    {
        const string text = "# Title\n```bash\n# install deps\n- [ ] sample\n> Get-Item\n```\n- [ ] real\n> quoted\n";
        Assert.Equal("## Title" + text[7..], MarkdownEditing.ShiftHeadingLevel(text, 0, text.Length, 1).Text);
        Assert.Equal(text.Replace("- [ ] real", "- [x] real"), MarkdownEditing.SetTasksChecked(text, 0, text.Length, true).Text);
        Assert.Equal(text.Replace("> quoted", "quoted"), MarkdownEditing.UnnestQuote(text, 0, text.Length).Text);
        var inCode = text.IndexOf("# install", StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.RenameHeading(text, inCode, "New"));
        Assert.Null(MarkdownEditing.ToggleTaskAtCaret(text, text.IndexOf("- [ ] sample", StringComparison.Ordinal)));
        Assert.Equal(text, MarkdownEditing.SetTaskChecked(text, 3, true).Text);
        Assert.Equal(text, MarkdownEditing.InsertBlockId(text, inCode, 0, "x").Text);
        const string yaml = "---\n# generated\n---\n# H\n";
        Assert.Equal("---\n# generated\n---\n## H\n", MarkdownEditing.ShiftHeadingLevel(yaml, 0, yaml.Length, 1).Text);
    }

    [Theory]
    [InlineData("Note:\n```bash\nnpm install\n```\nDone.")]
    [InlineData("Note:\n```\n> code that starts with a quote marker\n```\n<div>\nhtml\n</div>")]
    [InlineData("- step\n\n      indented code\n> quoted")]
    public void UnnestingAQuoteAlsoUnquotesTheCodeInsideIt(string text)
    {
        var nested = MarkdownEditing.NestQuote(text, 0, text.Length).Text;
        Assert.Equal(text, MarkdownEditing.UnnestQuote(nested, 0, nested.Length).Text);
    }
}
