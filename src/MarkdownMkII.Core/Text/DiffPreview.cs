namespace MarkdownMkII.Core.Text;

/// <summary>
/// The diff view of a note: the changes from <c>previous</c> to <c>current</c> ('+' added, '-' removed), each with
/// a few unchanged lines around it as in a unified diff. A longer unchanged run becomes one <see cref="Gap"/> row.
/// </summary>
public static class DiffPreview
{
    public const char Gap = '…';

    /// <returns>No rows when the versions are identical.</returns>
    public static IReadOnlyList<DiffLine> Rows(string? previous, string current, int context = 3)
    {
        var lines = TextDiff.Lines(previous, current);
        var keep = new bool[lines.Count];
        var changed = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Kind == ' ')
            {
                continue;
            }

            changed = true;
            for (var near = Math.Max(0, i - context); near <= Math.Min(lines.Count - 1, i + context); near++)
            {
                keep[near] = true;
            }
        }

        var rows = new List<DiffLine>();
        if (!changed)
        {
            return rows;
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (keep[i])
            {
                rows.Add(lines[i]);
            }
            else if (rows.Count == 0 || rows[^1].Kind != Gap)
            {
                rows.Add(lines[i] with { Kind = Gap, Text = string.Empty });
            }
        }

        return rows;
    }
}
