using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

/// <summary>Targets that name another machine or a device must never reach the file system.</summary>
public sealed class LinkSafetyTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-link-safety-" + Guid.NewGuid().ToString("N"));

    public LinkSafetyTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Theory]
    [InlineData(@"\\?\")]
    [InlineData(@"\\.\")]
    public void Device_Paths_To_Existing_Files_Are_Not_Resolved(string prefix)
    {
        var image = Path.Combine(root, "pic.png");
        File.WriteAllText(image, "png");

        Assert.Null(LinkResolver.TryResolveLocal(prefix + image, Path.Combine(root, "doc.md")));
        Assert.Null(LinkResolver.TryResolveLocal(prefix + image, null));
    }

    [Fact]
    public void Device_Path_Embeds_Are_Not_Read_Or_Resolved()
    {
        File.WriteAllText(Path.Combine(root, "secret.md"), "Secret");
        File.WriteAllText(Path.Combine(root, "pic.png"), "png");
        var device = @"\\?\" + root;

        var preview = PreviewBuilder.Build($"![[{device}\\secret]]\n\n![[{device}\\pic.png]]", Path.Combine(root, "doc.md"));

        var embed = Assert.IsType<WikiEmbedInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(preview.Blocks[0]).Inlines));
        Assert.True(embed.Missing);
        Assert.Empty(embed.Children);
        var image = Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(preview.Blocks[1]).Inlines));
        Assert.Equal(device + "\\pic.png", image.Url);
    }

    [Theory]
    [InlineData("//attacker.invalid/share/a.png")]
    [InlineData(@"\\\\attacker.invalid\share\a.png", @"\\attacker.invalid\share\a.png")]
    [InlineData("%5C%5Cattacker.invalid%5Cshare%5Ca.png")]
    [InlineData("file://attacker.invalid/share/a.png")]
    public void Network_Images_Keep_Their_Url_In_Local_And_Archive_Notes(string destination, string? expected = null)
    {
        // Markdown unescapes a doubled backslash, so a UNC path is written \\\\host in the source.
        expected ??= destination;
        var local = PreviewBuilder.Build($"![a]({destination})", Path.Combine(root, "doc.md"));
        Assert.Equal(expected, SingleLink(local).Url);

        var archive = PreviewBuilder.Build($"![a]({destination})", notes: new NotePreviewContext("n1", new Dictionary<string, EmbeddedNote>()));
        Assert.Equal(expected, SingleLink(archive).Url);
    }

    [Theory]
    [InlineData(@"\\attacker.invalid\share\a.png")]
    [InlineData("//attacker.invalid/share/a.png")]
    [InlineData("file://attacker.invalid/share/a.png")]
    [InlineData("%5C%5Cattacker.invalid%5Cshare%5Ca.png")]
    [InlineData(@"\\?\UNC\attacker.invalid\share\a.png")]
    [InlineData(@"\\attacker.invalid@SSL\DavWWWRoot\a.png")]
    public void Network_Targets_Are_Never_Resolved(string target)
    {
        Assert.Null(LinkResolver.TryResolveLocal(target, Path.Combine(root, "doc.md")));
        Assert.Null(LinkResolver.TryResolveLocal(target, null));
    }

    [Fact]
    public void Network_Note_Links_And_Embeds_Stay_Unresolved()
    {
        var preview = PreviewBuilder.Build(
            "[a](//attacker.invalid/share/a.md) [b](file://attacker.invalid/share/b.md) [c](//attacker.invalid/share/c)\n\n" +
            "![[//attacker.invalid/share/note]]\n\n![[//attacker.invalid/share/pic.png]]",
            Path.Combine(root, "doc.md"));

        var links = Assert.IsType<ParagraphBlockIr>(preview.Blocks[0]).Inlines.OfType<LinkInline>().Select(link => link.Url).ToList();
        Assert.Equal(["//attacker.invalid/share/a.md", "file://attacker.invalid/share/b.md", "//attacker.invalid/share/c"], links);
        Assert.True(Assert.IsType<WikiEmbedInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(preview.Blocks[1]).Inlines)).Missing);
        Assert.Equal("//attacker.invalid/share/pic.png", SingleLink(new PreviewDocument([preview.Blocks[2]], preview.FrontMatter, null)).Url);
    }

    private static LinkInline SingleLink(PreviewDocument preview)
        => Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
}
