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
    [InlineData("Screenshot #2.png", "./Screenshot%20%232.png")]
    [InlineData("100%.png", "./100%25.png")]
    [InlineData("a(1.png", "./a%281.png")]
    [InlineData("b).png", "./b%29.png")]
    [InlineData("R&D.png", "./R%26D.png")]
    [InlineData("sub dir/città.png", "./sub%20dir/città.png")]
    public void Relative_Path_Is_A_Markdown_Destination_That_Resolves_Back_To_The_File(string name, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "mkii-insert-" + Guid.NewGuid().ToString("N"));
        var image = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        try
        {
            File.WriteAllText(image, "png");
            var document = Path.Combine(root, "doc.md");

            var destination = LinkResolver.ToMarkdownRelativePath(document, image);

            Assert.Equal(expected, destination);
            var preview = PreviewBuilder.Build("![shot](" + destination + ")", document);
            var link = Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
            Assert.True(link.IsImage);
            Assert.Equal(image, LinkResolver.TryResolveLocal(link.Url, document));
            Assert.Equal(image, LinkResolver.TryResolveLocal(destination, document));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("plain text", "plain text")]
    [InlineData("a < b && c > \"d\" 'e'", "a &lt; b &amp;&amp; c &gt; &quot;d&quot; &#39;e&#39;")]
    [InlineData("", "")]
    public void EncodeHtml_Escapes_Only_The_Markup_Characters(string value, string expected)
        => Assert.Equal(expected, LinkResolver.EncodeHtml(value));
}
