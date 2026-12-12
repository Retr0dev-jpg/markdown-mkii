using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class FileCleanupTests
{
    [Fact]
    public void DeleteSkipsFilesHeldOpenAndReportsThem()
    {
        // Unix lets a file be deleted while another program holds it open.
        if (!OperatingSystem.IsWindows()) return;
        var folder = NewFolder();
        try
        {
            var free = Write(folder, "free.txt");
            var held = Write(folder, "held.txt");
            using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Equal([held], FileCleanup.Delete([free, held, Path.Combine(folder, "missing.txt")]));
            Assert.False(File.Exists(free));
            Assert.True(File.Exists(held));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void DeleteContentsGoesOnPastAFileOpenInAViewer()
    {
        // Unix lets a file be deleted while another program holds it open.
        if (!OperatingSystem.IsWindows()) return;
        var folder = NewFolder();
        try
        {
            var first = Write(folder, "a.pdf");
            var opened = Write(folder, "b.pdf");
            var last = Write(folder, "c.pdf");
            using (new FileStream(opened, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Equal([opened], FileCleanup.DeleteContents(folder));
            Assert.False(File.Exists(first));
            Assert.False(File.Exists(last));
            Assert.Empty(FileCleanup.DeleteContents(folder));
            Assert.Empty(Directory.GetFiles(folder));
            Assert.Empty(FileCleanup.DeleteContents(Path.Combine(folder, "missing")));
        }
        finally { Directory.Delete(folder, true); }
    }

    private static string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-cleanup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Write(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "copy");
        return path;
    }
}
