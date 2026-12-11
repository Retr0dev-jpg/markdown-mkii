namespace MarkdownMkII.Core.Services;

public static class VaultAttachments
{
    public const string FolderName = "assets";

    public const string ArchiveFolderName = "archive";

    public static string UniquePath(string directory, string stem, string extension)
    {
        if (!extension.StartsWith('.'))
        {
            extension = "." + extension;
        }

        var candidate = Path.Combine(directory, stem + extension);
        var n = 2;
        while (File.Exists(candidate) || Directory.Exists(candidate))
        {
            candidate = Path.Combine(directory, stem + "-" + n + extension);
            n++;
        }

        return candidate;
    }

    public static bool IsArchived(string path, IEnumerable<string>? folders = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var vault = ResolveVaultRoot(path, folders);
        if (string.IsNullOrEmpty(vault))
        {
            return false;
        }

        try
        {
            var archive = Path.GetFullPath(Path.Combine(vault, ArchiveFolderName));
            var full = Path.GetFullPath(path);
            var prefix = archive.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                         + Path.DirectorySeparatorChar;
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string? ResolveVaultRoot(string? documentPath, IEnumerable<string>? folders)
    {
        var folderList = folders?.Where(folder => !string.IsNullOrWhiteSpace(folder)).ToList() ?? [];
        if (!string.IsNullOrWhiteSpace(documentPath))
        {
            try
            {
                var full = Path.GetFullPath(documentPath);
                foreach (var folder in folderList)
                {
                    var root = Path.GetFullPath(folder);
                    if (full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase))
                    {
                        return root;
                    }
                }

                return Path.GetDirectoryName(full);
            }
            catch (Exception)
            {
            }
        }

        return folderList.FirstOrDefault(Directory.Exists);
    }
}
