using System.IO.Enumeration;

namespace MarkdownMkII.Core.Services;

public static class WorkspaceScanner
{
    public static IReadOnlyList<string> EnumerateMarkdownFiles(
        string folderPath, bool recursive = true, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists(folderPath))
        {
            return [];
        }

        var paths = new List<string>();
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = recursive,
                IgnoreInaccessible = true,
                // The defaults, which an explicit value replaces; reparse points are judged when recursing.
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
            };
            using var files = new MarkdownFiles(folderPath, options);
            while (files.MoveNext())
            {
                cancellationToken.ThrowIfCancellationRequested();
                paths.Add(files.Current);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        paths.Sort(StringComparer.OrdinalIgnoreCase);
        return paths;
    }

    internal static IEnumerable<string> EnumerateMarkdownPaths(IEnumerable<string> folders)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            foreach (var path in EnumerateMarkdownFiles(folder))
            {
                if (seen.Add(path))
                {
                    yield return path;
                }
            }
        }
    }

    internal static bool TryReadText(string path, out string text)
    {
        try
        {
            text = Text.TextFileCodec.Decode(DocumentStore.ReadAllShared(path)).Text;
            return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        text = string.Empty;
        return false;
    }

    /// <summary>
    /// Markdown files below a folder. Dot folders (.git, .trash, .obsidian) are skipped, and so are directory links,
    /// which can loop; other reparse points, such as OneDrive placeholders, are kept.
    /// </summary>
    private sealed class MarkdownFiles(string root, EnumerationOptions options) : FileSystemEnumerator<string>(root, options)
    {
        protected override bool ShouldIncludeEntry(ref FileSystemEntry entry)
            => !entry.IsDirectory && DocumentStore.IsMarkdown(entry.FileName.ToString());

        protected override bool ShouldRecurseIntoEntry(ref FileSystemEntry entry)
            => !(entry.FileName.Length > 0 && entry.FileName[0] == '.') &&
               ((entry.Attributes & FileAttributes.ReparsePoint) == 0 || entry.ToFileSystemInfo().LinkTarget is null);

        protected override string TransformEntry(ref FileSystemEntry entry) => Path.GetFullPath(entry.ToFullPath());

        // A folder that fails or disappears during the scan is skipped instead of ending it.
        protected override bool ContinueOnError(int error) => true;
    }
}
