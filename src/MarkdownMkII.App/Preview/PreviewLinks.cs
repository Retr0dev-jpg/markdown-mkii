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

/// <summary>Where an image comes from; <see cref="Data"/> carries its bytes in the URL itself.</summary>
public enum ImageTarget { Local, Remote, Attachment, Network, Data }

public static class PreviewLinks
{
    /// <summary>Largest decoded data: image the preview shows; the URL is decoded again at every refresh.</summary>
    public const int MaxDataImageBytes = 2 * 1024 * 1024;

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
        if (IsData(url)) return ImageTarget.Data;
        if (ReachesNetwork(url, documentPath)) return ImageTarget.Network;
        if (LinkResolver.IsRemote(url)) return ImageTarget.Remote;
        return ImageTarget.Local;
    }

    /// <summary>
    /// The bytes of the image in a data: URL, base64 or percent-encoded; null when the URL holds no image, its data is
    /// malformed, or it decodes to more than <paramref name="maxBytes"/>.
    /// </summary>
    public static byte[]? DataImageBytes(string url, int maxBytes = MaxDataImageBytes)
    {
        var comma = url.IndexOf(',');
        if (!IsData(url) || comma < 0)
        {
            return null;
        }

        var parameters = url[5..comma].Split(';', StringSplitOptions.TrimEntries);
        var payload = url.AsSpan(comma + 1);
        // No encoding takes more than three characters per byte, so an oversized URL is never decoded.
        if (!parameters[0].StartsWith("image/", StringComparison.OrdinalIgnoreCase) || payload.IsEmpty || payload.Length > 3L * maxBytes)
        {
            return null;
        }

        ReadOnlySpan<char> text = payload.Contains('%') ? Uri.UnescapeDataString(payload.ToString()) : payload;
        if (!parameters.Skip(1).Contains("base64", StringComparer.OrdinalIgnoreCase))
        {
            var length = System.Text.Encoding.UTF8.GetByteCount(text);
            if (length > maxBytes)
            {
                return null;
            }

            var bytes = new byte[length];
            System.Text.Encoding.UTF8.GetBytes(text, bytes);
            return bytes;
        }

        var size = text.Length / 4 * 3 - (text.EndsWith("==") ? 2 : text.EndsWith("=") ? 1 : 0);
        if (size <= 0 || size > maxBytes)
        {
            return null;
        }

        var buffer = new byte[size];
        if (!Convert.TryFromBase64Chars(text, buffer, out var written) || written == 0)
        {
            return null;
        }

        // Spaces inside the data make the estimate larger than the result.
        return written == size ? buffer : buffer[..written];
    }

    /// <summary>The URL as the preview prints it: a data: URL, possibly megabytes long, shows only its start.</summary>
    public static string DisplayUrl(string url)
    {
        const int shown = 64;
        if (!IsData(url))
        {
            return url;
        }

        var end = url.IndexOf(',') + 1;
        if (end <= 0 || end > shown)
        {
            end = Math.Min(url.Length, shown);
        }

        if (end >= url.Length)
        {
            return url;
        }

        if (char.IsHighSurrogate(url[end - 1]))
        {
            end--;
        }

        return url[..end] + "…";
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

    private static bool IsData(string url) => url.StartsWith("data:", StringComparison.OrdinalIgnoreCase);
}
