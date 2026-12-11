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
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (var path in Directory.EnumerateFiles(folderPath, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (DocumentStore.IsMarkdown(path))
                {
                    paths.Add(Path.GetFullPath(path));
                }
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
}
