namespace MarkdownMkII.Core.Text;

/// <summary>Checks that keep link and image handling from reaching other machines.</summary>
public static class LocalPaths
{
    /// <summary>
    /// True for a target that names another machine or a device rather than a local file: a UNC path
    /// (<c>\\host\share</c> or <c>//host/share</c>), a device path (<c>\\?\</c>, <c>\\.\</c>) or a file URI with a host.
    /// Opening one, even with File.Exists, starts an SMB or WebDAV session that sends the user's NTLM credentials,
    /// so callers must reject it before any file-system call. Percent-encoded forms are decoded first.
    /// </summary>
    public static bool IsNetworkPath(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        var value = target.Trim();
        if (value.Contains('%'))
        {
            try
            {
                value = Uri.UnescapeDataString(value);
            }
            catch (UriFormatException)
            {
            }
        }

        if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
            {
                return uri.IsUnc || !string.IsNullOrEmpty(uri.Host);
            }

            // "file:" followed by two or more slashes and no parsable host still names a remote share.
            value = value["file:".Length..];
            return value.Length > 2 && IsSlash(value[0]) && IsSlash(value[1]) && !(value.Length > 2 && IsSlash(value[2]));
        }

        return value.Length >= 2 && IsSlash(value[0]) && IsSlash(value[1]);
    }

    private static bool IsSlash(char c) => c is '\\' or '/';
}
