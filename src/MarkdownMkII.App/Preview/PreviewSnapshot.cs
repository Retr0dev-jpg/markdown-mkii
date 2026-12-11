using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Preview;

/// <summary>Checks whether a preview drawn from an earlier text can still act on the current text.</summary>
public static class PreviewSnapshot
{
    /// <summary>
    /// True when <paramref name="line"/> of the current text still reads as it did in the text the preview was drawn
    /// from. Edits elsewhere keep a line valid; an edit that moved or changed it does not.
    /// </summary>
    public static bool SameLine(string? rendered, string? current, int line)
    {
        if (rendered is null || current is null || line < 0)
        {
            return false;
        }

        if (string.Equals(rendered, current, StringComparison.Ordinal))
        {
            return true;
        }

        var before = new LineMap(rendered);
        var after = new LineMap(current);
        return line < before.LineCount && line < after.LineCount &&
               string.Equals(before.LineText(line), after.LineText(line), StringComparison.Ordinal);
    }
}
