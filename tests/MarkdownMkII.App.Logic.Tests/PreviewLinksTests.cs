using MarkdownMkII.Core.Preview;
using MarkdownMkII.Preview;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class PreviewLinksTests
{
    [Theory]
    [InlineData("file://attacker.example/share/p.png")]
    [InlineData("FILE://attacker.example/s/a.md")]
    [InlineData(@"\\attacker\share\a.md")]
    [InlineData("//attacker/share/a.md")]
    [InlineData("%5C%5Cattacker%5Cshare%5Ca.md")]
    [InlineData(@"\\attacker@SSL\DavWWWRoot\x.md")]
    [InlineData(@"\\?\UNC\attacker\share\a.md")]
    [InlineData(@"\\.\pipe\x")]
    public void LinksToOtherMachinesAreNetworkTargets(string url)
        => Assert.Equal(PreviewTarget.Network, PreviewLinks.Classify(url, @"C:\notes\readme.md"));

    [Theory]
    [InlineData("file://attacker.example/share/p.png")]
    [InlineData("//img.example.com/logo.png")]
    [InlineData(@"\\attacker@SSL\DavWWWRoot\x.png")]
    [InlineData("%5C%5Cattacker%5Cshare%5Cp.png")]
    public void ImagesOnOtherMachinesAreNetworkTargets(string url)
        => Assert.Equal(ImageTarget.Network, PreviewLinks.ClassifyImage(url, @"C:\notes\readme.md"));

    [Fact]
    public void RelativeTargetsOfANoteOnAShareAreNetworkTargets()
    {
        Assert.Equal(PreviewTarget.Network, PreviewLinks.Classify("other.md", @"\\nas\notes\readme.md"));
        Assert.Equal(ImageTarget.Network, PreviewLinks.ClassifyImage("images/a.png", @"\\nas\notes\readme.md"));
        Assert.Equal(ImageTarget.Local, PreviewLinks.ClassifyImage(@"C:\pictures\a.png", @"\\nas\notes\readme.md"));
        Assert.Equal(PreviewTarget.Web, PreviewLinks.Classify("mailto:someone@example.com", @"\\nas\notes\readme.md"));
        Assert.Equal(PreviewTarget.Other, PreviewLinks.Classify("note://0123456789abcdef", @"\\nas\notes\readme.md"));
        Assert.Equal(ImageTarget.Remote, PreviewLinks.ClassifyImage("https://example.com/a.png", @"\\nas\notes\readme.md"));
    }

    [Theory]
    [InlineData("#decisions", PreviewTarget.Anchor)]
    [InlineData("https://example.com/page", PreviewTarget.Web)]
    [InlineData("http://example.com", PreviewTarget.Web)]
    [InlineData("mailto:someone@example.com", PreviewTarget.Web)]
    [InlineData("attachment://0123abcd", PreviewTarget.Attachment)]
    [InlineData("attachment-name://note/report.pdf", PreviewTarget.Attachment)]
    [InlineData("note://0123456789abcdef", PreviewTarget.Other)]
    [InlineData("wiki://Meeting%20notes", PreviewTarget.Other)]
    [InlineData("other.md", PreviewTarget.Other)]
    [InlineData(@"C:\notes\other.md", PreviewTarget.Other)]
    [InlineData("file:///C:/notes/other.md", PreviewTarget.Other)]
    [InlineData("javascript:alert(1)", PreviewTarget.Other)]
    [InlineData("ms-settings:privacy", PreviewTarget.Other)]
    [InlineData("search-ms:query=x", PreviewTarget.Other)]
    [InlineData("", PreviewTarget.Other)]
    public void LinksAreClassifiedWithoutTheFileSystem(string url, PreviewTarget expected)
        => Assert.Equal(expected, PreviewLinks.Classify(url, @"C:\notes\readme.md"));

    [Theory]
    [InlineData("[![CI](https://img.shields.io/x.svg)](https://ci.example)", "CI")]
    [InlineData("[$E=mc^2$ and **more**](https://wiki.example)", "E=mc^2 and more")]
    [InlineData("[see `code` and ~~old~~](https://x.example)", "see code and old")]
    public void PlainTextReadsLinkTextAltTextAndFormulas(string markdown, string expected)
    {
        var paragraph = Assert.IsType<ParagraphBlockIr>(PreviewBuilder.Build(markdown).Blocks[0]);
        var link = Assert.IsType<LinkInline>(Assert.Single(paragraph.Inlines));
        Assert.Equal(expected, PreviewLinks.PlainText(link.Children));
    }

    [Theory]
    [InlineData("attachment-name://note/shot.png", ImageTarget.Attachment)]
    [InlineData("attachment://0123abcd", ImageTarget.Attachment)]
    [InlineData("https://example.com/a.png", ImageTarget.Remote)]
    [InlineData(@"C:\notes\a.png", ImageTarget.Local)]
    [InlineData("file:///C:/notes/a.png", ImageTarget.Local)]
    [InlineData("a.png", ImageTarget.Local)]
    public void ImagesAreClassifiedWithoutTheFileSystem(string url, ImageTarget expected)
        => Assert.Equal(expected, PreviewLinks.ClassifyImage(url, @"C:\notes\readme.md"));

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>", true)]
    [InlineData("\uFEFF<?xml version=\"1.0\"?><svg/>", true)]
    [InlineData(" \r\n\t<svg/>", true)]
    [InlineData("GIF89a", false)]
    [InlineData("BM6", false)]
    [InlineData("RIFF....WEBP", false)]
    [InlineData("", false)]
    public void SvgIsRecognizedByContent(string text, bool expected)
        => Assert.Equal(expected, PreviewLinks.LooksLikeSvg(System.Text.Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void RasterSignaturesAreNotSvg()
    {
        Assert.False(PreviewLinks.LooksLikeSvg([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.False(PreviewLinks.LooksLikeSvg([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.True(PreviewLinks.LooksLikeSvg([0xFF, 0xFE, (byte)'<', 0]));
    }
}
