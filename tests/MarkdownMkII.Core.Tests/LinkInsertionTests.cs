using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class LinkInsertionTests
{
    [Theory]
    [InlineData("https://example.com/x", true)]
    [InlineData("  https://example.com/x\n", true)]
    [InlineData("http://example.com", true)]
    [InlineData("mailto:ada@example.com", true)]
    [InlineData("notaurl", false)]
    [InlineData("ftp://example.com/x", false)]
    [InlineData("https://github.com/a/b\nhttps://github.com/c/d", false)]
    [InlineData("https://example.com/foo\n\nSome paragraph text", false)]
    [InlineData("https://example.com/page and my note", false)]
    [InlineData("https://a.com/x\tTitle\nhttps://b.com/y\tOther", false)]
    [InlineData("mailto:", false)]
    [InlineData("https://", false)]
    [InlineData("http:///path", false)]
    public void OnlyASingleUrlLooksLikeAWebUrl(string value, bool expected)
        => Assert.Equal(expected, MarkdownEditing.LooksLikeWebUrl(value));

    [Fact]
    public void MailtoLinksShowTheAddress()
    {
        Assert.Equal("[ada@example.com](mailto:ada@example.com)", MarkdownEditing.InsertLink("", 0, 0, "mailto:ada@example.com").Text);
        Assert.Equal("[ada@example.com](mailto:ada@example.com?subject=Hi)", MarkdownEditing.InsertLink("", 0, 0, "mailto:ada@example.com?subject=Hi").Text);
        Assert.Equal("[example.com](https://example.com/x)", MarkdownEditing.InsertLink("", 0, 0, "https://example.com/x").Text);
    }

    [Fact]
    public void TitlesAndLabelsCannotBreakTheLink()
    {
        Assert.Equal("[abc](note://abc \"Say \\\"hi\\\"\")", MarkdownEditing.InsertLink("", 0, 0, "note://abc", "Say \"hi\"").Text);
        var labelled = MarkdownEditing.InsertLink("", 0, 0, "note://abc", label: "Plan [draft] \\");
        Assert.Equal("[Plan \\[draft\\] \\\\](note://abc)", labelled.Text);
        Assert.Equal("Plan \\[draft\\] \\\\", labelled.Text.Substring(labelled.SelectionStart, labelled.SelectionLength));
        Assert.Equal("see [a\\]](https://x.org) here", MarkdownEditing.InsertLink("see a] here", 4, 2, "https://x.org", label: "unused").Text);
        Assert.Equal("[arr[0]](https://x.org)", MarkdownEditing.InsertLink("arr[0]", 0, 6, "https://x.org").Text);
    }
}
