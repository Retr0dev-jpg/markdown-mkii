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

    private static LinkInline SingleLink(PreviewDocument preview)
        => Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
}
