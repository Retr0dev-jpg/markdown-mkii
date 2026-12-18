using MarkdownMkII.Core.Services;

namespace MarkdownMkII.Core.Tests;

public class DocumentStorePathTests
{
    [Fact]
    public void UniqueMarkdownPath_Increments_And_Sanitizes()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-uniq-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var first = DocumentStore.UniqueMarkdownPath(dir, "note");
            File.WriteAllText(first, "a");
            var second = DocumentStore.UniqueMarkdownPath(dir, "note");
            Assert.NotEqual(first, second);
            Assert.Equal("note 2.md", Path.GetFileName(second));
            var nested = DocumentStore.UniqueMarkdownPath(dir, "a/b");
            Assert.Equal("a-b.md", Path.GetFileName(nested));
            Assert.Equal(Path.GetFullPath(dir), Path.GetFullPath(Path.GetDirectoryName(nested)!));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("Con", "_Con.md")]
    [InlineData("nul", "_nul.md")]
    [InlineData("COM1", "_COM1.md")]
    [InlineData("lpt9.backup", "_lpt9.backup.md")]
    [InlineData("Console", "Console.md")]
    [InlineData("Idee...", "Idee....md")]
    [InlineData("a\\b/c", "a-b-c.md")]
    public void UniqueMarkdownPath_Avoids_Device_Names_And_Keeps_Dots(string title, string expected)
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-uniq-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(expected, Path.GetFileName(DocumentStore.UniqueMarkdownPath(dir, title)));
    }

    [Fact]
    public void UniqueMarkdownPath_Shortens_Long_Titles_And_Keeps_Them_Distinct()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-uniq-" + Guid.NewGuid().ToString("N"));
        var title = new string('t', 300);
        var first = Path.GetFileName(DocumentStore.UniqueMarkdownPath(dir, title + "-2"));
        var second = Path.GetFileName(DocumentStore.UniqueMarkdownPath(dir, title + "-3"));
        Assert.True(first.Length <= 210, first.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.EndsWith(".md", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
        Assert.Equal(first, Path.GetFileName(DocumentStore.UniqueMarkdownPath(dir, title + "-2")));
    }
}
