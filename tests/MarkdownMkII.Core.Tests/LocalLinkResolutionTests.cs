using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

/// <summary>How local links and images of a Markdown file opened in place resolve against its folder.</summary>
public sealed class LocalLinkResolutionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-local-links-" + Guid.NewGuid().ToString("N"));

    public LocalLinkResolutionTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Document => Path.Combine(root, "README.md");

    [Fact]
    public void Root_Relative_Image_Uses_The_Drive_Of_The_Document()
    {
        // Drive letters exist only on Windows; Root_Relative_Note_Link_Uses_The_Root_Of_The_Document covers the rest.
        if (!OperatingSystem.IsWindows()) return;
        // Z: need not exist: image URLs are built without touching the disk.
        var preview = PreviewBuilder.Build("![logo](/assets/logo.png)", @"Z:\repo\README.md");
        Assert.Equal(@"Z:\assets\logo.png", SingleLink(preview).Url);
    }

    [Fact]
    public void Root_Relative_Note_Link_Uses_The_Root_Of_The_Document()
    {
        var drive = Path.GetPathRoot(root)!;
        var preview = PreviewBuilder.Build("[n](/notes/x.md)", Document);
        Assert.Equal(Path.Combine(drive, "notes", "x.md"), SingleLink(preview).Url);
    }

    [Fact]
    public void Without_A_Document_Relative_Paths_Are_Not_Looked_Up_In_The_Current_Directory()
    {
        var name = "mkii-cwd-" + Guid.NewGuid().ToString("N") + ".png";
        var inWorkingDirectory = Path.Combine(Environment.CurrentDirectory, name);
        File.WriteAllText(inWorkingDirectory, "png");
        try
        {
            Assert.Null(LinkResolver.TryResolveLocal(name, null));
            Assert.Null(LinkResolver.TryResolveLocal("./" + name, null));
            Assert.Equal(inWorkingDirectory, LinkResolver.TryResolveLocal(inWorkingDirectory, null));
        }
        finally
        {
            File.Delete(inWorkingDirectory);
        }
    }

    [Fact]
    public void Drive_Relative_Paths_Are_Not_Resolved()
    {
        File.WriteAllText(Path.Combine(root, "pic.png"), "png");
        Assert.Null(LinkResolver.TryResolveLocal(Path.GetPathRoot(root)!.TrimEnd('\\') + "pic.png", Document));
        Assert.Equal(Path.Combine(root, "pic.png"), LinkResolver.TryResolveLocal("/" + Path.GetRelativePath(Path.GetPathRoot(root)!, root).Replace('\\', '/') + "/pic.png", Document));
    }

    [Fact]
    public void Drive_Relative_Wikilink_Targets_Are_Not_Looked_Up_In_The_Current_Directory()
    {
        var name = "mkii-cwd-" + Guid.NewGuid().ToString("N");
        var note = Path.Combine(Environment.CurrentDirectory, name + ".md");
        var picture = Path.Combine(Environment.CurrentDirectory, name + ".png");
        File.WriteAllText(note, "# Note");
        File.WriteAllBytes(picture, [0x89]);
        try
        {
            // "C:name" names the current directory of drive C:, which is not the document's folder.
            var drive = Path.GetPathRoot(Environment.CurrentDirectory)!.TrimEnd('\\', '/');
            Assert.Null(WikiIndex.Resolve(drive + name, Document));
            Assert.Null(WikiIndex.Resolve(drive + name + ".png", Document));
            Assert.Null(WikiIndex.ResolveMedia(drive + name + ".png", Document));
        }
        finally
        {
            File.Delete(note);
            File.Delete(picture);
        }
    }

    [Fact]
    public void Root_Relative_Wikilink_Targets_Use_The_Drive_Of_The_Document()
    {
        File.WriteAllText(Path.Combine(root, "note.md"), "# Note");
        File.WriteAllBytes(Path.Combine(root, "pic.png"), [0x89]);
        var fromRoot = "/" + Path.GetRelativePath(Path.GetPathRoot(root)!, root).Replace('\\', '/') + "/";

        Assert.Equal(Path.Combine(root, "note.md"), WikiIndex.Resolve(fromRoot + "note", Document));
        Assert.Equal(Path.Combine(root, "pic.png"), WikiIndex.ResolveMedia(fromRoot + "pic.png", Document));

        // On another drive the same path names another file, never the one on the process's current drive.
        if (!OperatingSystem.IsWindows()) return;
        Assert.Null(WikiIndex.Resolve(fromRoot + "note", @"Z:\repo\README.md"));
        Assert.Null(WikiIndex.ResolveMedia(fromRoot + "pic.png", @"Z:\repo\README.md"));
        var embed = SingleLink(PreviewBuilder.Build("![[" + fromRoot + "pic.png]]", @"Z:\repo\README.md"));
        Assert.Equal(Path.Combine(@"Z:\", Path.GetRelativePath(Path.GetPathRoot(root)!, root), "pic.png"), embed.Url);
    }

    [Fact]
    public void Literal_Percent_In_A_File_Name_Is_Decoded_Exactly_Once_From_Source_To_Renderer()
    {
        var image = Path.Combine(root, "report%20final.png");
        File.WriteAllText(image, "png");

        var url = SingleLink(PreviewBuilder.Build("![r](report%2520final.png)", Document)).Url;

        Assert.Equal(image, url);
        Assert.Equal(image, LinkResolver.TryResolveLocal(url, Document));
    }

    [Fact]
    public void File_Uri_For_A_Hash_Name_Keeps_Literal_Percent_Escapes()
    {
        var note = Path.Combine(root, "a%41#b.md");
        File.WriteAllText(note, "# B");

        var url = SingleLink(PreviewBuilder.Build("[x](a%2541%23b.md#b)", Document)).Url;
        var (path, heading) = LinkResolver.SplitFragment(url);

        Assert.Equal("b", heading);
        Assert.Equal(note, new Uri(path).LocalPath);
        Assert.Equal(note, LinkResolver.TryResolveLocal(url, Document));
    }

    [Theory]
    [InlineData("![p](data:image/png;base64,iVBORw0KGgo=)", "data:image/png;base64,iVBORw0KGgo=")]
    [InlineData("[x](javascript:alert(1))", "javascript:alert(1)")]
    [InlineData("[t](tel:+3912345)", "tel:+3912345")]
    [InlineData("[s](ms-settings:display)", "ms-settings:display")]
    [InlineData("[z](zotero://select/items/ABC)", "zotero://select/items/ABC")]
    public void Urls_With_A_Scheme_Pass_Through_Unchanged(string markdown, string expected)
    {
        Assert.Equal(expected, SingleLink(PreviewBuilder.Build(markdown, Document)).Url);
        Assert.Null(LinkResolver.TryResolveLocal(expected, Document));
    }

    [Fact]
    public void A_Drive_Letter_Is_Not_A_Scheme()
    {
        var note = Path.Combine(root, "a.md");
        File.WriteAllText(note, "# A");
        Assert.Equal(note, SingleLink(PreviewBuilder.Build("[a](<" + note.Replace('\\', '/') + ">)", Document)).Url);
        Assert.Equal(note, LinkResolver.TryResolveLocal(note, Document));
    }

    [Theory]
    [InlineData("[License](LICENSE)", "LICENSE")]
    [InlineData("[log](notes.txt)", "notes.txt")]
    [InlineData("[readme](README.markdown)", "README.markdown")]
    [InlineData("[[notes.txt]]", "notes.txt")]
    [InlineData("[[LICENSE]]", "LICENSE")]
    [InlineData("[n](other)", "other.md")]
    [InlineData("[[other]]", "other.md")]
    [InlineData("[n](other.md#Top)", "other.md#Top")]
    [InlineData("[gone](gone)", "gone.md")]
    [InlineData("[gone](gone.txt)", "gone.txt")]
    [InlineData("[docs](docs/)", "docs/")]
    public void Existing_Files_Are_Linked_As_Written_Before_Falling_Back_To_Notes(string markdown, string expected)
    {
        File.WriteAllText(Path.Combine(root, "LICENSE"), "MIT");
        File.WriteAllText(Path.Combine(root, "notes.txt"), "log");
        File.WriteAllText(Path.Combine(root, "README.markdown"), "# Readme");
        File.WriteAllText(Path.Combine(root, "other.md"), "# Top");
        Directory.CreateDirectory(Path.Combine(root, "docs"));

        Assert.Equal(Path.Combine(root, expected.Replace('/', Path.DirectorySeparatorChar)), SingleLink(PreviewBuilder.Build(markdown, Document)).Url);
    }

    [Fact]
    public void Text_Files_Can_Be_Embedded()
    {
        File.WriteAllText(Path.Combine(root, "notes.txt"), "Plain text notes");

        var embed = Assert.IsType<WikiEmbedInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(PreviewBuilder.Build("![[notes.txt]]", Document).Blocks)).Inlines));

        Assert.False(embed.Missing);
        Assert.Equal("notes.txt", embed.Target);
        Assert.Equal(Path.Combine(root, "notes.txt"), embed.Url);
    }

    [Theory]
    [InlineData("report.docx", "report.docx", true)]
    [InlineData("pic.png.md", "pic.png", true)]
    [InlineData("LICENSE", "LICENSE", false)]
    [InlineData("README.markdown", "README.markdown", false)]
    public void Only_Text_Files_Can_Be_Embedded_While_Links_Open_Any_File(string target, string file, bool missing)
    {
        File.WriteAllBytes(Path.Combine(root, file), [0x50, 0x4B, 0x03, 0x04, 0x00, 0xFF]);

        var embed = Assert.IsType<WikiEmbedInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(PreviewBuilder.Build("![[" + target + "]]", Document).Blocks)).Inlines));

        Assert.Equal(missing, embed.Missing);
        Assert.Equal(missing, embed.Children.Count == 0);
        Assert.Equal(Path.Combine(root, file), SingleLink(PreviewBuilder.Build("[[" + target + "]]", Document)).Url);
    }

    [Fact]
    public void Local_Link_Resolution_Is_Reused_Across_Rebuilds()
    {
        File.WriteAllText(Path.Combine(root, "other.md"), "# Other");
        const string markdown = "[a](other) [b](other) [c](missing) ![d](pic.png) ![[other]]";

        var first = PreviewBuilder.Build(markdown, Document);
        var second = PreviewBuilder.Build(markdown, Document);

        var firstLinks = Assert.IsType<ParagraphBlockIr>(Assert.Single(first.Blocks)).Inlines.OfType<LinkInline>().ToList();
        var secondLinks = Assert.IsType<ParagraphBlockIr>(Assert.Single(second.Blocks)).Inlines.OfType<LinkInline>().ToList();
        Assert.Same(firstLinks[0].Url, firstLinks[1].Url);
        for (var i = 0; i < firstLinks.Count; i++)
        {
            Assert.Same(firstLinks[i].Url, secondLinks[i].Url);
        }

        var firstEmbed = Assert.IsType<ParagraphBlockIr>(first.Blocks[0]).Inlines.OfType<WikiEmbedInline>().Single();
        var secondEmbed = Assert.IsType<ParagraphBlockIr>(second.Blocks[0]).Inlines.OfType<WikiEmbedInline>().Single();
        Assert.False(secondEmbed.Missing);
        Assert.Equal(firstEmbed.Url, secondEmbed.Url);
    }

    private static LinkInline SingleLink(PreviewDocument preview)
        => Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
}
