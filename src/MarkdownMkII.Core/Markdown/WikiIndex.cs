using Markdig.Syntax;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Markdown;

public static class WikiIndex
{
    private const string AttachmentFolderName = "assets";

    public static string StemFromPath(string path)
        => Path.GetFileNameWithoutExtension(path ?? string.Empty);

    public static string? Resolve(string target, string? documentPath, IEnumerable<string>? folders = null)
    {
        if (LocalPaths.IsNetworkPath(target))
        {
            return null;
        }

        target = (target ?? string.Empty).Trim().Replace('\\', '/');
        if (target.Length == 0)
        {
            if (!string.IsNullOrWhiteSpace(documentPath) && File.Exists(documentPath))
            {
                return Path.GetFullPath(documentPath);
            }

            return null;
        }

        if (IsMediaTarget(target))
        {
            return ResolveMedia(target, documentPath, folders);
        }

        if (target.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            target = target[..^3];
        }

        if (target.Length == 0)
        {
            return null;
        }

        if (Path.IsPathRooted(target))
        {
            var rooted = target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? target : target + ".md";
            return File.Exists(rooted) ? Path.GetFullPath(rooted) : null;
        }

        if (!string.IsNullOrWhiteSpace(documentPath))
        {
            try
            {
                var root = Path.GetDirectoryName(documentPath);
                if (!string.IsNullOrEmpty(root))
                {
                    var sibling = Path.GetFullPath(Path.Combine(root, target.Replace('/', Path.DirectorySeparatorChar) + ".md"));
                    if (File.Exists(sibling))
                    {
                        return sibling;
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        var stem = Path.GetFileName(target);
        string? aliasHit = null;
        foreach (var path in MarkdownPaths(folders ?? []))
        {
            if (string.Equals(StemFromPath(path), stem, StringComparison.OrdinalIgnoreCase))
            {
                if (target.Contains('/', StringComparison.Ordinal))
                {
                    var normalized = path.Replace('\\', '/');
                    if (normalized.EndsWith("/" + target + ".md", StringComparison.OrdinalIgnoreCase) ||
                        normalized.EndsWith(target + ".md", StringComparison.OrdinalIgnoreCase))
                    {
                        return path;
                    }

                    continue;
                }

                return path;
            }

            if (aliasHit is null &&
                TryRead(path, out var text) &&
                FrontMatter.TrySplit(text, out var fields, out _) &&
                (FrontMatter.Aliases(fields).Any(alias =>
                     string.Equals(alias, stem, StringComparison.OrdinalIgnoreCase)) ||
                 string.Equals(FrontMatter.Id(fields), stem, StringComparison.OrdinalIgnoreCase)))
            {
                aliasHit = path;
            }
        }

        return aliasHit;
    }

    public static bool IsImageTarget(string target)
    {
        var ext = Path.GetExtension(target ?? string.Empty);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".gif", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".webp", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".svg", StringComparison.OrdinalIgnoreCase);
    }

    // Files a wikilink opens as they are; images the preview cannot draw (IsSafeLocalImage) are here, not in IsImageTarget.
    private static readonly HashSet<string> MediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf",
        ".mp3", ".wav", ".m4a", ".aac", ".ogg", ".oga", ".opus", ".flac",
        ".mp4", ".webm", ".m4v", ".mov", ".mkv", ".ogv", ".avi", ".3gp",
        ".avif", ".heic", ".tif", ".tiff", ".ico"
    };

    public static bool IsMediaTarget(string target)
        => IsImageTarget(target) || MediaExtensions.Contains(Path.GetExtension(target ?? string.Empty));

    public static string? ResolveMedia(string target, string? documentPath, IEnumerable<string>? folders = null)
    {
        target = (target ?? string.Empty).Trim().Replace('\\', '/');
        if (target.Length == 0 || LocalPaths.IsNetworkPath(target))
        {
            return null;
        }

        if (Path.IsPathRooted(target))
        {
            return File.Exists(target) ? Path.GetFullPath(target) : null;
        }

        var name = Path.GetFileName(target);
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(documentPath))
        {
            try
            {
                var root = Path.GetDirectoryName(documentPath);
                if (!string.IsNullOrEmpty(root))
                {
                    candidates.Add(Path.Combine(root, target.Replace('/', Path.DirectorySeparatorChar)));
                    candidates.Add(Path.Combine(root, AttachmentFolderName, name));
                }
            }
            catch (Exception)
            {
            }
        }

        foreach (var folder in folders ?? [])
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                continue;
            }

            candidates.Add(Path.Combine(folder, target.Replace('/', Path.DirectorySeparatorChar)));
            candidates.Add(Path.Combine(folder, AttachmentFolderName, name));
        }

        foreach (var candidate in candidates)
        {
            try
            {
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
            }
            catch (Exception)
            {
            }
        }

        return null;
    }

    public static string ResolveOrFallback(string target, string? documentPath, IEnumerable<string>? folders = null)
    {
        var resolved = Resolve(target, documentPath, folders);
        if (resolved is not null)
        {
            return resolved;
        }

        var file = target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? target : target + ".md";
        if (!string.IsNullOrWhiteSpace(documentPath) && !LocalPaths.IsNetworkPath(target))
        {
            try
            {
                var root = Path.GetDirectoryName(documentPath);
                if (!string.IsNullOrEmpty(root))
                {
                    return Path.GetFullPath(Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar)));
                }
            }
            catch (Exception)
            {
            }
        }

        return file;
    }

    public static string ExtractHeadingSection(string markdown, string? heading)
    {
        markdown ??= string.Empty;
        heading = (heading ?? string.Empty).Trim();
        if (heading.Length == 0)
        {
            return markdown;
        }

        var map = new LineMap(markdown);
        if (heading.StartsWith('^'))
        {
            return ExtractBlock(map, heading.TrimStart('^').Trim()) ?? markdown;
        }

        var section = TocExtractor.Extract(markdown).FirstOrDefault(node => MatchesHeading(node, heading));
        return section is null
            ? markdown
            : map.Text[map.OffsetOfLine(section.SourceLine)..map.OffsetOfLine(section.SourceEndLine + 1)];
    }

    public static bool ContainsHeading(string markdown, string heading)
    {
        markdown ??= string.Empty;
        heading = (heading ?? string.Empty).Trim();
        if (heading.Length == 0)
        {
            return false;
        }

        if (heading.StartsWith('^'))
        {
            return ExtractBlock(new LineMap(markdown), heading.TrimStart('^').Trim()) is not null;
        }

        return TocExtractor.Extract(markdown).Any(node => MatchesHeading(node, heading));
    }

    public static string NoteTitle(string path, string? markdown = null)
    {
        if (markdown is null && !TryRead(path, out markdown))
        {
            return StemFromPath(path);
        }

        if (FrontMatter.TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("title", out var title) &&
            !string.IsNullOrWhiteSpace(title))
        {
            return title.Trim();
        }

        // A section heading or a quoted title does not name the note.
        var document = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview);
        var lines = new LineMap(markdown);
        var titleLines = document.OfType<HeadingBlock>()
            .Where(heading => heading.Level == 1)
            .Select(heading => lines.LineOfOffset(heading.Span.Start))
            .ToHashSet();
        return TocExtractor.Extract(document, lines.LineCount, lines)
            .FirstOrDefault(node => node.Level == 1 && titleLines.Contains(node.SourceLine))?.Title
            ?? StemFromPath(path);
    }

    private static string? ExtractBlock(LineMap map, string id)
    {
        if (id.Length == 0)
        {
            return null;
        }

        var marker = "^" + id;
        var codeLines = MarkdownFence.CodeLines(map);
        for (var i = 0; i < map.LineCount; i++)
        {
            if (codeLines[i])
            {
                continue;
            }

            var trimmed = map.LineText(i).TrimEnd();
            if (!trimmed.Equals(marker, StringComparison.OrdinalIgnoreCase) &&
                !trimmed.EndsWith(" " + marker, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var startLine = i;
            while (startLine > 0)
            {
                var previous = map.LineText(startLine - 1);
                if (codeLines[startLine - 1] || previous.Trim().Length == 0 || TryAtxHeading(previous, out _, out _))
                {
                    break;
                }

                startLine--;
            }

            return map.Text[map.OffsetOfLine(startLine)..map.OffsetOfLine(i + 1)];
        }

        return null;
    }

    private static bool TryAtxHeading(string line, out int level, out string title)
    {
        level = 0;
        title = string.Empty;
        var trimmed = line.TrimStart();
        var i = 0;
        while (i < trimmed.Length && trimmed[i] == '#')
        {
            i++;
        }

        if (i is < 1 or > 6 || i >= trimmed.Length || trimmed[i] != ' ')
        {
            return false;
        }

        level = i;
        title = trimmed[i..].Trim();
        return title.Length > 0;
    }

    private static bool MatchesHeading(OutlineNode node, string heading)
        => string.Equals(node.Title, heading, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(node.Id, heading, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(MarkdownEditing.HeadingAnchor(node.Title), MarkdownEditing.HeadingAnchor(heading), StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> MarkdownPaths(IEnumerable<string> folders)
        => WorkspaceScanner.EnumerateMarkdownPaths(folders);

    private static bool TryRead(string path, out string text)
        => WorkspaceScanner.TryReadText(path, out text);
}
