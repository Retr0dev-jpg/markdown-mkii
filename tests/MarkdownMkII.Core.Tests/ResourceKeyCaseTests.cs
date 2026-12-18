using System.Xml.Linq;

namespace MarkdownMkII.Core.Tests;

public sealed class ResourceKeyCaseTests
{
    // PRI resource names are case-insensitive: keys that differ only by case collide once their texts differ.
    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void KeysDoNotDifferOnlyByCase(string language)
    {
        var keys = XDocument.Load(Path.Combine(FindRepoRoot(), "src", "MarkdownMkII.App", "Strings", language, "Resources.resw")).Root!
            .Elements("data").Select(e => (string)e.Attribute("name")!);
        Assert.Empty(keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => string.Join(" / ", g)));
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
