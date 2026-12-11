using MarkdownMkII.Core.Services;

namespace MarkdownMkII.Core.Tests;

public class WorkspaceScannerTests
{
    [Fact]
    public void Enumerates_Markdown_Files_Only()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-ws-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "sub"));
        File.WriteAllText(Path.Combine(dir, "a.md"), "a");
        File.WriteAllText(Path.Combine(dir, "b.txt"), "b");
        File.WriteAllText(Path.Combine(dir, "skip.bin"), "x");
        File.WriteAllText(Path.Combine(dir, "sub", "c.markdown"), "hello from c\nmore hello from c");
        try
        {
            var files = WorkspaceScanner.EnumerateMarkdownFiles(dir);
            Assert.Equal(3, files.Count);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
