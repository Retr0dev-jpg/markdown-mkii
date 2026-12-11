using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

public class LinkPathTests
{
    [Fact]
    public void Relative_Path_Uses_Document_Folder()
    {
        var relative = LinkResolver.ToMarkdownRelativePath("/tmp/notes/doc.md", "/tmp/notes/img/pic.png");
        Assert.Equal("./img/pic.png", relative.Replace('\\', '/'));
    }

    [Theory]
    [InlineData("plain text", "plain text")]
    [InlineData("a < b && c > \"d\" 'e'", "a &lt; b &amp;&amp; c &gt; &quot;d&quot; &#39;e&#39;")]
    [InlineData("", "")]
    public void EncodeHtml_Escapes_Only_The_Markup_Characters(string value, string expected)
        => Assert.Equal(expected, LinkResolver.EncodeHtml(value));
}
