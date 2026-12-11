using System.Text;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Preview;

public static class LinkResolver
{
    public static (string Path, string? Fragment) SplitFragment(string url)
    {
        url ??= string.Empty;
        var hash = url.LastIndexOf('#');
        if (hash < 0)
        {
            return (url, null);
        }

        var fragment = url[(hash + 1)..];
        if (fragment.Contains('/') || fragment.Contains('\\'))
        {
            return (url, null);
        }

        return (url[..hash], fragment);
    }

    public static bool IsRemote(string url)
        => url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
           url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    public static bool IsSafeLocalImage(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || IsRemote(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".gif", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".webp", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".svg", StringComparison.OrdinalIgnoreCase);
    }

    public static string ToMarkdownRelativePath(string? documentPath, string targetPath)
    {
        targetPath ??= string.Empty;
        if (string.IsNullOrWhiteSpace(documentPath))
        {
            return targetPath.Replace('\\', '/');
        }

        try
        {
            var root = Path.GetDirectoryName(documentPath);
            if (string.IsNullOrWhiteSpace(root))
            {
                return targetPath.Replace('\\', '/');
            }

            var relative = Path.GetRelativePath(root, targetPath).Replace('\\', '/');
            if (Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal) || relative.StartsWith("./", StringComparison.Ordinal))
            {
                return relative;
            }

            return "./" + relative;
        }
        catch (Exception)
        {
            return targetPath.Replace('\\', '/');
        }
    }

    public static string? TryResolveLocal(string url, string? documentPath)
    {
        var (path, _) = SplitFragment(url);
        return TryResolveLocalPath(path, documentPath);
    }

    private static string? TryResolveLocalPath(string url, string? documentPath)
    {
        // Even File.Exists on a network or device path opens a session with that host.
        if (string.IsNullOrWhiteSpace(url) || IsRemote(url) || url.StartsWith('#') || url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
            LocalPaths.IsNetworkPath(url))
        {
            return null;
        }

        try
        {
            if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(url, UriKind.Absolute, out var fileUri))
                url = fileUri.LocalPath;
            else
            {
                var query = url.IndexOf('?');
                url = Uri.UnescapeDataString(query < 0 ? url : url[..query]);
            }
            if (Path.IsPathRooted(url)) return File.Exists(url) ? Path.GetFullPath(url) : null;
            if (string.IsNullOrWhiteSpace(documentPath)) return File.Exists(url) ? Path.GetFullPath(url) : null;

            var root = Path.GetDirectoryName(documentPath);
            if (root is null)
            {
                return null;
            }

            var combined = Path.GetFullPath(Path.Combine(root, url.Replace('/', Path.DirectorySeparatorChar)));
            return File.Exists(combined) ? combined : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string EncodeHtml(string value)
    {
        if (value.AsSpan().IndexOfAny("&<>\"'") < 0)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 16);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '&': builder.Append("&amp;"); break;
                case '<': builder.Append("&lt;"); break;
                case '>': builder.Append("&gt;"); break;
                case '"': builder.Append("&quot;"); break;
                case '\'': builder.Append("&#39;"); break;
                default: builder.Append(ch); break;
            }
        }

        return builder.ToString();
    }
}
