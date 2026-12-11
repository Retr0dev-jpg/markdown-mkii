namespace MarkdownMkII.Services;

/// <summary>Best-effort deletion: a file another program holds open is logged and left for a later attempt.</summary>
internal static class FileCleanup
{
    /// <summary>Deletes the given files; returns those that could not be deleted.</summary>
    public static List<string> Delete(IEnumerable<string> paths)
    {
        var failed = new List<string>();
        foreach (var path in paths)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticsService.LogError("Files", "File not deleted", ex);
                failed.Add(path);
            }
        }
        return failed;
    }

    /// <summary>Deletes the files directly inside <paramref name="folder"/>; returns those that could not be deleted.</summary>
    public static List<string> DeleteContents(string folder)
    {
        List<string> files;
        try { files = Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder)] : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticsService.LogError("Files", "Folder not readable", ex);
            return [folder];
        }
        return Delete(files);
    }
}
