using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class LocalPathsTests
{
    [Theory]
    [InlineData(@"\\attacker\share\a.png")]
    [InlineData("//attacker/share/a.png")]
    [InlineData(@"\/attacker\share")]
    [InlineData(@"\\?\UNC\attacker\share\a.png")]
    [InlineData(@"\\?\C:\Windows\win.ini")]
    [InlineData(@"\\.\pipe\x")]
    [InlineData("file://attacker/share/a.png")]
    [InlineData("FILE://attacker.example/s/a.md")]
    [InlineData("%5C%5Cattacker%5Cshare%5Ca.png")]
    [InlineData("%2F%2Fattacker/share")]
    [InlineData(@"\\attacker@SSL\DavWWWRoot\x.png")]
    [InlineData("  //attacker/share")]
    public void NetworkAndDevicePathsAreDetected(string target)
        => Assert.True(LocalPaths.IsNetworkPath(target));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("image.png")]
    [InlineData("./images/a.png")]
    [InlineData("../a.md")]
    [InlineData(@"C:\notes\a.png")]
    [InlineData("C:/notes/a.png")]
    [InlineData(@"\notes\a.png")]
    [InlineData("/notes/a.png")]
    [InlineData("file:///C:/notes/a.png")]
    [InlineData("https://example.com/a.png")]
    [InlineData("note://0123456789abcdef")]
    [InlineData("a%20b.png")]
    public void LocalTargetsAreNotNetworkPaths(string? target)
        => Assert.False(LocalPaths.IsNetworkPath(target));
}
