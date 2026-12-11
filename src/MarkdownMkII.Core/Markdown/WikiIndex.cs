using Markdig.Syntax;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Markdown;

public static class WikiIndex
{
    private const string AttachmentFolderName = "assets";

    public static string StemFromPath(string path)
        => Path.GetFileNameWithoutExtension(path ?? string.Empty);

    public static string? Resolve(string target, string? documentPath)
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
            return ResolveMedia(target, documentPath);
        }

        if (target.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            target = target[..^3];
        }

        // Anchored like a link: /x on the document's drive, never a drive-relative C:x or the process's current folder.
        var note = target.Length == 0 ? null : LinkResolver.LocalPath(target + ".md", documentPath);
        return note is not null && File.Exists(note) ? note : null;
    }

    /// <summary>
    /// Existing file a local link or embed names, or null. The file as written wins (LICENSE, notes.txt); a .md or
    /// extensionless target then resolves as a note, and <c>[[notes.txt]]</c>, which the wikilink parser turns into
    /// notes.txt.md, finally falls back to the file it names.
    /// </summary>
    internal static string? ResolveDocument(string path, string? documentPath)
    {
        if (path.Length == 0 || LocalPaths.IsNetworkPath(path))
        {
            return null;
        }

        if (LinkResolver.LocalPath(path, documentPath) is { } full && File.Exists(full))
        {
            return full;
        }

        var markdownFile = path.EndsWith(".md", StringComparison.OrdinalIgnoreCase);
        if (!markdownFile && Path.HasExtension(path))
        {
            return null;
        }

        var stem = markdownFile ? path[..^3] : path;
        if (stem.Length > 0 && Resolve(stem, documentPath) is { } note)
        {
            return note;
        }

        return markdownFile && LinkResolver.LocalPath(stem, documentPath) is { } literal && File.Exists(literal) ? literal : null;
    }

    /// <summary>The file a wikilink target names, found the way the preview finds it.</summary>
    internal static string? ResolveWikilink(string target, string? documentPath)
        => IsMediaTarget(target)
            ? Resolve(target, documentPath)
            : ResolveDocument(target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? target : target + ".md", documentPath);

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

    /// <summary>Whether an embed can show a file as text: Markdown and .txt files, and files without an extension (LICENSE).</summary>
    internal static bool IsEmbeddable(string path)
        => DocumentStore.IsMarkdown(path) || !Path.HasExtension(path);

    public static string? ResolveMedia(string target, string? documentPath)
    {
        target = (target ?? string.Empty).Trim().Replace('\\', '/');
        if (target.Length == 0 || LocalPaths.IsNetworkPath(target))
        {
            return null;
        }

        // The file as written, anchored like a link; a relative target may also sit in the attachment folder.
        string[] candidates = Path.IsPathRooted(target) ? [target] : [target, AttachmentFolderName + "/" + Path.GetFileName(target)];
        foreach (var candidate in candidates)
        {
            if (LinkResolver.LocalPath(candidate, documentPath) is { } full && File.Exists(full))
            {
                return full;
            }
        }

        return null;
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

        var outline = TocExtractor.Extract(markdown);
        var index = FindHeading(outline, heading);
        return index < 0
            ? markdown
            : map.Text[map.OffsetOfLine(outline[index].SourceLine)..map.OffsetOfLine(outline[index].SourceEndLine + 1)];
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

        return FindHeading(TocExtractor.Extract(markdown), heading) >= 0;
    }

    /// <summary>
    /// Index of the heading a wikilink heading or a URL fragment names, or -1, as the preview, the warnings and heading
    /// rename resolve it: the first heading with that title (ignoring case), else the one with that id, else the first
    /// with the same anchor. Ids and anchors collide ("C", "C#" and "C++" are all "c"), so a title comes first, and an
    /// empty anchor (an emoji title) names nothing. A Markdown link's fragment names an id first, as in a browser.
    /// </summary>
    /// <param name="alias">Another title of one heading: the title a rename reads, without the heading's block ID.</param>
    internal static int FindHeading(IReadOnlyList<OutlineNode> outline, string heading, bool idFirst = false, (int Index, string? Title) alias = default)
    {
        heading = (heading ?? string.Empty).Trim();
        if (heading.Length == 0)
        {
            return -1;
        }

        var anchor = MarkdownEditing.HeadingAnchor(heading);
        bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        string? Other(int i) => i == alias.Index ? alias.Title : null;
        bool Title(int i) => Same(outline[i].Title, heading) || (Other(i) is { } other && Same(other, heading));
        bool Id(int i) => Same(outline[i].Id, heading);
        bool Anchor(int i) => anchor.Length > 0 &&
            (Same(MarkdownEditing.HeadingAnchor(outline[i].Title), anchor) || (Other(i) is { } other && Same(MarkdownEditing.HeadingAnchor(other), anchor)));

        foreach (var matches in idFirst ? new Func<int, bool>[] { Id, Title, Anchor } : [Title, Id, Anchor])
        {
            for (var i = 0; i < outline.Count; i++)
            {
                if (matches(i))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private const long MaxHeadingFileBytes = 2_000_000;
    private const int MaxCachedHeadingFiles = 64;
    private static readonly Dictionary<string, (DateTime Written, long Length, HeadingIndex Index)> HeadingCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The headings of a Markdown file found by <see cref="ResolveWikilink"/>, read again only when its time or size
    /// changes; null for other files, files over 2 MB and files that cannot be read.
    /// </summary>
    internal static HeadingIndex? HeadingsOf(string path)
    {
        if (!DocumentStore.IsMarkdown(path))
        {
            return null;
        }

        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxHeadingFileBytes)
            {
                return null;
            }

            lock (HeadingCache)
            {
                if (HeadingCache.TryGetValue(info.FullName, out var cached) &&
                    cached.Written == info.LastWriteTimeUtc && cached.Length == info.Length)
                {
                    return cached.Index;
                }
            }

            var text = File.ReadAllText(info.FullName);
            var lines = new LineMap(text);
            var index = new HeadingIndex(TocExtractor.Extract(Markdig.Markdown.Parse(text, PipelineFactory.Preview), lines.LineCount, lines), lines);
            lock (HeadingCache)
            {
                if (HeadingCache.Count >= MaxCachedHeadingFiles)
                {
                    HeadingCache.Clear();
                }

                HeadingCache[info.FullName] = (info.LastWriteTimeUtc, info.Length, index);
            }

            return index;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static readonly ExpiringCache<(string Document, string Target, bool Headings), (string? Path, HeadingIndex? Headings)> RecentWikilinks =
        new(TimeSpan.FromSeconds(3), 4096);

    /// <summary>
    /// <see cref="ResolveWikilink"/> from a local document and, when asked, the headings of the other file it finds.
    /// Diagnostics check every link on every reparse, so each answer is reused for three seconds, like the preview's
    /// links: on a mapped network drive each probe is a round trip.
    /// </summary>
    internal static (string? Path, HeadingIndex? Headings) ProbeWikilink(string target, string document, bool headings)
        => RecentWikilinks.GetOrAdd((document, target, headings), key =>
        {
            var path = ResolveWikilink(key.Target, key.Document);
            return (path, key.Headings && path is not null && !string.Equals(path, key.Document, StringComparison.OrdinalIgnoreCase) ? HeadingsOf(path) : null);
        });

    /// <summary>Forgets the cached headings and wikilink targets of files on disk.</summary>
    public static void ClearHeadingCache()
    {
        lock (HeadingCache)
        {
            HeadingCache.Clear();
        }

        RecentWikilinks.Clear();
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

            if (!IsBlockMarker(map.LineText(i).TrimEnd(), marker))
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

    private static bool IsBlockMarker(string trimmedLine, string marker)
        => trimmedLine.Equals(marker, StringComparison.OrdinalIgnoreCase) ||
           trimmedLine.EndsWith(" " + marker, StringComparison.OrdinalIgnoreCase);

    /// <summary>The headings and <c>^block</c> markers of one note, to answer many heading links with a single parse.</summary>
    internal sealed class HeadingIndex
    {
        private readonly IReadOnlyList<OutlineNode> outline;
        private readonly List<string> markerLines = [];

        public HeadingIndex(IReadOnlyList<OutlineNode> outline, LineMap lines)
        {
            this.outline = outline;
            var code = MarkdownFence.CodeLines(lines);
            for (var i = 0; i < lines.LineCount; i++)
            {
                var trimmed = lines.LineText(i).TrimEnd();
                if (!code[i] && (trimmed.StartsWith('^') || trimmed.Contains(" ^", StringComparison.Ordinal)))
                {
                    markerLines.Add(trimmed);
                }
            }
        }

        public bool Contains(string heading)
        {
            heading = (heading ?? string.Empty).Trim();
            if (!heading.StartsWith('^'))
            {
                return FindHeading(outline, heading) >= 0;
            }

            var id = heading.TrimStart('^').Trim();
            return id.Length > 0 && markerLines.Any(line => IsBlockMarker(line, "^" + id));
        }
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

    private static bool TryRead(string path, out string text)
        => WorkspaceScanner.TryReadText(path, out text);
}
