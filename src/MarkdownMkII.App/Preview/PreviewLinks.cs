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

    /// <summary>
    /// True when the target, or a relative target of a document on a share, names another machine. Even File.Exists
    /// on such a path opens an SMB or WebDAV session that sends the user's Windows credentials to that host.
    /// </summary>
    private static bool ReachesNetwork(string url, string? documentPath) =>
        LocalPaths.IsNetworkPath(url) ||
        (LocalPaths.IsNetworkPath(documentPath) && !Path.IsPathRooted(url) && !Uri.TryCreate(url, UriKind.Absolute, out _));
}
