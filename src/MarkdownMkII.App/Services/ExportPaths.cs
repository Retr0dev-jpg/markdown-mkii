namespace MarkdownMkII.Services;

/// <summary>File names and links written by exports.</summary>
internal static class ExportPaths
{
    /// <summary>The folder next to an exported page that receives its attachments.</summary>
    public static string AssetFolder(string destination)
        => Path.Combine(Path.GetDirectoryName(destination)!, Path.GetFileNameWithoutExtension(destination) + "_assets");

    /// <summary>
    /// The link from an exported page to one of its assets. Each segment is percent-encoded: a Markdown link
    /// destination ends at a space, and a browser reads '#' and '%' in a path as a fragment or an escape.
    /// </summary>
    public static string AssetUrl(string destination, string asset)
        => string.Join('/', Path.GetRelativePath(Path.GetDirectoryName(destination)!, asset)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Select(Uri.EscapeDataString));
}
