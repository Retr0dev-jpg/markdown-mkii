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

    [Fact]
    public void Skips_Dot_Folders_And_Hidden_Folders()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-ws-" + Guid.NewGuid().ToString("N"));
        foreach (var folder in new[] { "notes", ".trash", ".git", "hidden" })
        {
            Directory.CreateDirectory(Path.Combine(dir, folder));
            File.WriteAllText(Path.Combine(dir, folder, "note.md"), "x");
        }

        var hidden = new DirectoryInfo(Path.Combine(dir, "hidden"));
        hidden.Attributes |= FileAttributes.Hidden;
        hidden.Refresh();
        try
        {
            var files = WorkspaceScanner.EnumerateMarkdownFiles(dir);
            // Linux has no hidden attribute for a name without a leading dot.
            var expected = hidden.Attributes.HasFlag(FileAttributes.Hidden) ? new[] { "notes" } : ["hidden", "notes"];
            Assert.Equal(expected, files.Select(f => Path.GetFileName(Path.GetDirectoryName(f))!).Order(StringComparer.Ordinal));
            Assert.Single(WorkspaceScanner.EnumerateMarkdownFiles(Path.Combine(dir, ".trash")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Does_Not_Follow_Directory_Links()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-ws-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "a"));
        File.WriteAllText(Path.Combine(dir, "a", "note.md"), "x");
        try
        {
            try
            {
                Directory.CreateSymbolicLink(Path.Combine(dir, "a", "loop"), Path.Combine(dir, "a"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return; // Creating links needs Developer Mode on Windows.
            }

            Assert.Single(WorkspaceScanner.EnumerateMarkdownFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
