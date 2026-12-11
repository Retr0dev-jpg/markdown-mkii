using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Preview;

/// <summary>Where a preview link or image points, decided from the URL alone without touching the file system.</summary>
public enum PreviewTarget
{
    /// <summary>Empty, or a note or local file that the editor resolves.</summary>
    Other,
    Anchor,
    /// <summary>http, https or mailto, opened by the default app.</summary>
    Web,
    Attachment,
    /// <summary>Another machine (UNC, device path, file://host): never opened or probed.</summary>
    Network
}

public enum ImageTarget { Local, Remote, Attachment, Network }

public static class PreviewLinks
{
    public static bool IsAttachment(string? url) =>
        url is not null &&
        (url.StartsWith("attachment:", StringComparison.OrdinalIgnoreCase) ||
         url.StartsWith(PreviewBuilder.AttachmentNameScheme, StringComparison.OrdinalIgnoreCase));

    public static PreviewTarget Classify(string? url, string? documentPath = null)
    {
        if (string.IsNullOrWhiteSpace(url)) return PreviewTarget.Other;
        if (url.StartsWith('#')) return PreviewTarget.Anchor;
        if (IsAttachment(url)) return PreviewTarget.Attachment;
        if (ReachesNetwork(url, documentPath)) return PreviewTarget.Network;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto))
            return PreviewTarget.Web;
        return PreviewTarget.Other;
    }

    public static ImageTarget ClassifyImage(string? url, string? documentPath)
    {
        url ??= string.Empty;
        if (IsAttachment(url)) return ImageTarget.Attachment;
        if (ReachesNetwork(url, documentPath)) return ImageTarget.Network;
        if (LinkResolver.IsRemote(url)) return ImageTarget.Remote;
        return ImageTarget.Local;
    }

    /// <summary>SVG is XML text; the raster formats BitmapImage decodes start with binary signatures.</summary>
    public static bool LooksLikeSvg(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || data.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return true;
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            data = data[3..];
        }

        var start = data.IndexOfAnyExcept((ReadOnlySpan<byte>)[(byte)' ', (byte)'\t', (byte)'\r', (byte)'\n']);
        return start >= 0 && data[start] == (byte)'<';
    }

    /// <summary>Readable text of inlines for accessible names: link and alt text, code and formula sources.</summary>
    public static string PlainText(IEnumerable<PreviewInline> inlines)
    {
        var text = new System.Text.StringBuilder();
        Append(inlines);
        return text.ToString().Trim();

        void Append(IEnumerable<PreviewInline> items)
        {
            foreach (var item in items)
            {
                switch (item)
                {
                    case TextInline plain: text.Append(plain.Text); break;
                    case CodeInline code: text.Append(code.Code); break;
                    case MathInline math: text.Append(math.Expression); break;
                    case LineBreakInline: text.Append(' '); break;
                    case FootnoteRefInline note: text.Append('[').Append(note.Label).Append(']'); break;
                    case WikiEmbedInline embed: text.Append(embed.Target); break;
                    case LinkInline link: Append(link.Children); break;
                    case StrongInline strong: Append(strong.Children); break;
                    case EmphasisInline emphasis: Append(emphasis.Children); break;
                    case StrikethroughInline strike: Append(strike.Children); break;
                    case MarkedInline marked: Append(marked.Children); break;
                    case SuperscriptInline sup: Append(sup.Children); break;
                    case SubscriptInline sub: Append(sub.Children); break;
                    case InsertedInline inserted: Append(inserted.Children); break;
                }
            }
        }
    }

    /// <summary>
    /// True when the target, or a relative target of a document on a share, names another machine. Even File.Exists
    /// on such a path opens an SMB or WebDAV session that sends the user's Windows credentials to that host.
    /// </summary>
    private static bool ReachesNetwork(string url, string? documentPath) =>
        LocalPaths.IsNetworkPath(url) ||
        (LocalPaths.IsNetworkPath(documentPath) && !Path.IsPathRooted(url) && !Uri.TryCreate(url, UriKind.Absolute, out _));
}
