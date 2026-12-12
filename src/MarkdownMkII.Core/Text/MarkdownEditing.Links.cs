namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    /// <param name="title">Optional link title, written in quotes after the URL.</param>
    /// <param name="label">Link text used when nothing is selected; without it the URL's host is used.</param>
    public static EditResult InsertLink(string text, int start, int length, string url, string? title = null, string? label = null)
    {
        text ??= string.Empty;
        url ??= "https://";
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length);
        // A selection is Markdown already and keeps balanced brackets; other text is escaped so it cannot end the label.
        var linkText = length > 0 && HasBalancedBrackets(selected) ? selected
            : EscapeLinkText(length > 0 ? selected : string.IsNullOrEmpty(label) ? SuggestLinkLabel(url) : label);
        var titlePart = string.IsNullOrWhiteSpace(title)
            ? string.Empty
            : " \"" + title.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        var inserted = $"[{linkText}]({url}{titlePart})";
        return Replace(text, start, length, inserted, start + 1, linkText.Length);
    }

    private static string EscapeLinkText(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length + 4);
        foreach (var ch in value)
        {
            if (ch is '\\' or '[' or ']')
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static bool HasBalancedBrackets(string value)
    {
        var depth = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\')
            {
                // A final backslash would escape the closing bracket of the label.
                if (++i == value.Length) return false;
            }
            else if (value[i] == '[')
            {
                depth++;
            }
            else if (value[i] == ']' && --depth < 0)
            {
                return false;
            }
        }

        return depth == 0;
    }

    private static string SuggestLinkLabel(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return "link";
        }

        if (uri.Scheme != Uri.UriSchemeMailto)
        {
            return uri.Host;
        }

        // The host of a mailto URL is only the mail domain: show the whole address.
        var address = url[(url.IndexOf(':') + 1)..];
        var query = address.IndexOf('?');
        return Uri.UnescapeDataString(query < 0 ? address : address[..query]);
    }

    public static bool LooksLikeWebUrl(string value)
    {
        value = (value ?? string.Empty).Trim();
        // Uri escapes spaces and line breaks after the host instead of rejecting them, so text around a URL would pass.
        if (value.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return false;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               uri.Host.Length > 0 &&
               (uri.Scheme == Uri.UriSchemeHttp ||
                uri.Scheme == Uri.UriSchemeHttps ||
                uri.Scheme == Uri.UriSchemeMailto);
    }

    public static EditResult InsertImage(string text, int start, int length, string path, string? alt = null)
    {
        text ??= string.Empty;
        path ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        var selected = text.Substring(start, length);
        // As in InsertLink: a given alt text (often a file name) is escaped, a selection only when its brackets do not balance.
        var label = alt is null && length > 0 && HasBalancedBrackets(selected)
            ? selected
            : EscapeLinkText(alt ?? (length > 0 ? selected : "image"));
        var inserted = $"![{label}]({path})";
        return Replace(text, start, length, inserted, start, inserted.Length);
    }
}
