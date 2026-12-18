namespace MarkdownMkII.Preview;

/// <summary>Checks whether a preview drawn from an earlier text can still act on the current text.</summary>
public static class PreviewSnapshot
{
    /// <summary>
    /// True when the note's last parse is still the text the preview was drawn from. The view model maps a clicked line
    /// from that parse to the current text; a parse made after the preview (a command, or <c>EnsureParsed</c> before the
    /// redraw) would map it from another text.
    /// </summary>
    public static bool MatchesParse(string? rendered, string? parsed)
        => rendered is not null && string.Equals(rendered, parsed, StringComparison.Ordinal);
}
