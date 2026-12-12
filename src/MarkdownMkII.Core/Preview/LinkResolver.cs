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

    /// <summary>True for <c>name:...</c> with a name of two or more characters, so a drive letter (<c>C:</c>) is not a scheme.</summary>
    internal static bool HasScheme(string url)
    {
        var colon = url.IndexOf(':');
        if (colon < 2 || !char.IsAsciiLetter(url[0]))
        {
            return false;
        }

        for (var i = 1; i < colon; i++)
        {
            if (!char.IsAsciiLetterOrDigit(url[i]) && url[i] is not ('+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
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

    /// <summary>
    /// Link destination for <paramref name="targetPath"/> relative to the document's folder, percent-encoded so that
    /// spaces, '#', '%' and parentheses in the file name survive Markdown parsing.
    /// </summary>
    public static string ToMarkdownRelativePath(string? documentPath, string targetPath)
        => EncodeDestination(RelativePath(documentPath, targetPath ?? string.Empty));

    private static string RelativePath(string? documentPath, string targetPath)
    {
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

    private static string EncodeDestination(string path)
    {
        var builder = new StringBuilder(path.Length + 8);
        foreach (var ch in path)
        {
            if (ch is ' ' or '#' or '%' or '(' or ')' or '<' or '>' or '?' or '&' || char.IsControl(ch))
            {
                builder.Append(Uri.EscapeDataString(ch.ToString()));
            }
            else
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    public static string? TryResolveLocal(string url, string? documentPath)
    {
        var (path, _) = SplitFragment(url);
        return TryResolveLocalPath(path, documentPath);
    }

    private static string? TryResolveLocalPath(string url, string? documentPath)
    {
        // Even File.Exists on a network or device path opens a session with that host.
        if (string.IsNullOrWhiteSpace(url) || url.StartsWith('#') || LocalPaths.IsNetworkPath(url))
        {
            return null;
        }

        try
        {
            if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var fileUri))
                {
                    return null;
                }

                url = fileUri.LocalPath;
            }
            else if (HasScheme(url))
            {
                return null;
            }
            else
            {
                var query = url.IndexOf('?');
                var decoded = Uri.UnescapeDataString(query < 0 ? url : url[..query]);
                // Preview URLs are decoded paths already: an existing file with the literal name wins over decoding it again.
                if (decoded != url && Path.IsPathFullyQualified(url) && File.Exists(url))
                {
                    return Path.GetFullPath(url);
                }

                url = decoded;
            }

            var full = LocalPath(url, documentPath);
            return full is not null && File.Exists(full) ? full : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Full path of a decoded local target: relative to the document's folder, or for <c>/x</c> to the root of the
    /// document's drive or share. Null when it cannot be anchored without guessing: no document (the process's current
    /// directory is not the document's), a drive-relative path such as <c>C:x</c>, a network or device path.
    /// </summary>
    internal static string? LocalPath(string path, string? documentPath)
    {
        if (string.IsNullOrWhiteSpace(path) || LocalPaths.IsNetworkPath(path))
        {
            return null;
        }

        try
        {
            if (Path.IsPathFullyQualified(path))
            {
                return Path.GetFullPath(path);
            }

            var rootRelative = path[0] is '/' or '\\';
            if (string.IsNullOrWhiteSpace(documentPath) || (!rootRelative && Path.IsPathRooted(path)))
            {
                return null;
            }

            var document = Path.GetFullPath(documentPath);
            var root = rootRelative ? Path.GetPathRoot(document) : Path.GetDirectoryName(document);
            return string.IsNullOrEmpty(root)
                ? null
                : Path.GetFullPath(Path.Combine(root, path.TrimStart('/', '\\').Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>File URI whose LocalPath is exactly <paramref name="fullPath"/>: each segment is escaped, '%' and '#' included.</summary>
    internal static string ToFileUri(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath) ?? string.Empty;
        // '\\' separates segments only on Windows; elsewhere it is an ordinary file-name character.
        char[] separators = Path.DirectorySeparatorChar == '\\' ? ['\\', '/'] : ['/'];
        var segments = string.Join('/', fullPath[root.Length..].Split(separators).Select(Uri.EscapeDataString));
        // \\host\share becomes file://host/share/, C:\ becomes file:///C:/, and the Unix root / becomes file:///.
        if (root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return "file:" + root.Replace('\\', '/').TrimEnd('/') + "/" + segments;
        }

        var drive = root.Replace('\\', '/').Trim('/');
        return "file:///" + (drive.Length == 0 ? string.Empty : drive + "/") + segments;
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
