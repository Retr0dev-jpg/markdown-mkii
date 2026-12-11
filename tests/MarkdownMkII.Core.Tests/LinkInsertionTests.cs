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
}
