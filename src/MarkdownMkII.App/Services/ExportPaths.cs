namespace MarkdownMkII.Services;

/// <summary>File names and links written by exports.</summary>
internal static class ExportPaths
{
    private const int MaxStemLength = 120;
    private const string ReservedCharacters = "\"<>|:*?\\/";
    private static readonly HashSet<string> DeviceNames = new(
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(i => new[] { "COM" + i, "LPT" + i })],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A file name that Windows accepts, for a save picker suggestion made from a note title: reserved characters
    /// become '-', device names get a suffix, trailing dots and spaces go, and a long name is shortened.
    /// </summary>
    public static string SafeFileName(string? name, string fallback)
    {
        var clean = string.Concat((name ?? "").Select(c => char.IsControl(c) || ReservedCharacters.Contains(c) ? '-' : c)).Trim();
        var extension = Path.GetExtension(clean);
        var stem = clean[..^extension.Length].TrimEnd(' ', '.');
        if (stem.Length > MaxStemLength)
            stem = stem[..(char.IsHighSurrogate(stem[MaxStemLength - 1]) ? MaxStemLength - 1 : MaxStemLength)].TrimEnd(' ', '.');
        if (stem.Length == 0)
            return fallback;
        var device = stem.Split('.')[0];
        if (DeviceNames.Contains(device.TrimEnd()))
            stem = device + "_" + stem[device.Length..];
        return stem + extension;
    }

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
