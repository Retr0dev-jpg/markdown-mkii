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

    private static LinkInline SingleLink(PreviewDocument preview)
        => Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
}
