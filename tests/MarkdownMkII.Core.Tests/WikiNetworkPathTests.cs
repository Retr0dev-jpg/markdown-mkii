using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Tests;

public sealed class WikiNetworkPathTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-wiki-network-" + Guid.NewGuid().ToString("N"));

    public WikiNetworkPathTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    // A device path to a file that exists resolves only if the file system was asked, so null proves it was not.
    [Fact]
    public void DevicePathsToExistingFilesAreNeverProbed()
    {
        var document = Path.Combine(root, "doc.md");
        File.WriteAllText(document, "x");
        File.WriteAllText(Path.Combine(root, "note.md"), "# Note");
        File.WriteAllBytes(Path.Combine(root, "pic.png"), [0x89, 0x50]);

        Assert.Null(WikiIndex.Resolve(@"\\?\" + Path.Combine(root, "note"), document));
        Assert.Null(WikiIndex.Resolve(@"\\?\" + Path.Combine(root, "pic.png"), document));
        Assert.Null(WikiIndex.ResolveMedia("//?/" + Path.Combine(root, "pic.png").Replace('\\', '/'), document));
    }

    [Theory]
    [InlineData("//attacker.example/share/a.png")]
    [InlineData(@"\\attacker.example\share\x")]
    [InlineData("%5C%5Cattacker.example%5Cshare%5Cx")]
    public void NetworkTargetsResolveToNothing(string target)
    {
        var document = Path.Combine(root, "doc.md");
        Assert.Null(WikiIndex.Resolve(target, document, [root]));
        Assert.Null(WikiIndex.ResolveMedia(target, document, [root]));
    }

    [Fact]
    public void FallbackForANetworkTargetIsNotCombinedIntoALocalPath()
    {
        var fallback = WikiIndex.ResolveOrFallback("//attacker.example/share/y", Path.Combine(root, "doc.md"));
        Assert.Equal("//attacker.example/share/y.md", fallback);
    }
}
