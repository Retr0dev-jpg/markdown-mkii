using MarkdownMkII.Core.Services;
using MarkdownMkII.Services;
using MarkdownMkII.Storage;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class HtmlExportTests
{
    [Theory]
    [InlineData("Meeting notes.html", "Meeting%20notes_assets/abc.png")]
    [InlineData("Q#1 100%.html", "Q%231%20100%25_assets/abc.png")]
    public void AttachmentLinksStayImagesForAnyPageName(string fileName, string expected)
    {
        var destination = Path.Combine(Path.GetTempPath(), "export", fileName);
        var markdown = "Before ![x](attachment:abc) after";
        var reference = Assert.Single(MarkdownReference.Parse(markdown));
        var url = ExportPaths.AssetUrl(destination, Path.Combine(ExportPaths.AssetFolder(destination), "abc.png"));
        markdown = markdown.Remove(reference.Start, reference.Length).Insert(reference.Start, reference.ReplaceWith(url));

        Assert.Equal(expected, url);
        Assert.Contains($"src=\"{expected}\"", ExportHtmlService.Export(markdown, "Export"));
    }
}
