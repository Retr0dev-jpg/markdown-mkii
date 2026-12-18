using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.Views;

/// <summary>Decisions of the editor page that need no control, kept apart so tests can link them.</summary>
internal static class EditorPageRules
{
    /// <summary>
    /// Whether a preview refresh hands the note to <see cref="NoteEditorViewModel.Reparse"/> instead of drawing the last
    /// parse again: the text or an embedded note changed since, or the parse was made in Editor mode without the preview.
    /// A local file's parse also read embedded files and link targets from the disk, which can change at any time, so it
    /// always goes to <c>Reparse</c>, which reuses only the parse of an edit just before.
    /// </summary>
    public static bool NeedsReparse(NoteEditorViewModel tab, NotePreviewContext? previousResources)
        => tab.Parsed?.Text != tab.Text || !tab.HasPreview || tab.IsLocalFile || !SameEmbeds(previousResources, tab.NoteResources);

    /// <summary>
    /// Unfolds the folds that hide either end of the selection, where an edit put it (Enter at the end of a folded
    /// heading), so the text typed there shows; false when none did. The outline must match the text.
    /// </summary>
    public static bool RevealSelection(NoteEditorViewModel tab, int start, int length)
    {
        if (tab.FoldedHeadings.Count == 0) return false;
        var lines = tab.Metrics.Lines;
        var first = lines.LineOfOffset(start);
        var last = lines.LineOfOffset(start + length);
        var revealed = HeadingFold.Reveal(tab.FoldedHeadings, tab.Outline, tab.Text, first);
        return (last != first && HeadingFold.Reveal(tab.FoldedHeadings, tab.Outline, tab.Text, last)) || revealed;
    }

    /// <summary>
    /// The folds as the outline list shows them. Folds move with every edit, while the outline comes from the last
    /// parse, which typing can outdate: pruning against it would drop a moved fold, so the folds are pruned only against
    /// a current outline, and a stale one gets them mapped back to its own lines.
    /// </summary>
    public static IReadOnlySet<int> OutlineFolds(NoteEditorViewModel tab)
    {
        if (tab.Parsed is not { } parsed) return tab.FoldedHeadings;
        if (parsed.Text == tab.Text)
        {
            HeadingFold.Prune(tab.FoldedHeadings, tab.Outline, tab.Text);
            return tab.FoldedHeadings;
        }

        var shown = new HashSet<int>(tab.FoldedHeadings);
        HeadingFold.Remap(shown, tab.Text, parsed.Text);
        return shown;
    }

    /// <summary>
    /// The line in the current text of the outline row for the heading on <paramref name="line"/>, with identifier
    /// <paramref name="id"/>; null when that heading is gone. The list comes from the last parse, which can predate the
    /// latest keystrokes (always so without Live preview): the row's line then follows the edits made since and must
    /// start a heading in a fresh parse. Identifiers change with a renamed heading or a duplicate title typed above.
    /// </summary>
    public static int? CurrentHeadingLine(NoteEditorViewModel tab, int line, string id)
    {
        if (tab.Parsed is not { } parsed || parsed.Text == tab.Text) return line;
        var moved = LineAfterEdits(parsed.Text, tab.Text, line);
        tab.Reparse();
        if (moved is { } current && tab.Outline.Any(node => node.SourceLine == current)) return current;
        // Rewritten together with the lines around it, or moved elsewhere: the identifier nearest to where it was.
        return tab.Outline.Where(node => node.Id == id).MinBy(node => Math.Abs(node.SourceLine - line))?.SourceLine;
    }

    /// <summary>
    /// Where <paramref name="line"/> of <paramref name="before"/> is in <paramref name="after"/>: an unchanged line moves
    /// with the lines added or removed around it, and in a block of changed lines the n-th removed one becomes the n-th
    /// added one (a line edited in place); null when the block added fewer lines.
    /// </summary>
    private static int? LineAfterEdits(string before, string after, int line)
    {
        var rows = TextDiff.Lines(before, after);
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Kind == '+' || rows[i].LeftLine != line) continue;
            if (rows[i].Kind == ' ') return rows[i].RightLine;
            // A block lists its removed lines, then its added ones.
            var first = i;
            while (first > 0 && rows[first - 1].Kind == '-') first--;
            var added = i;
            while (added < rows.Count && rows[added].Kind == '-') added++;
            var end = added;
            while (end < rows.Count && rows[end].Kind == '+') end++;
            var index = added + (i - first);
            return index < end ? rows[index].RightLine : null;
        }

        return null;
    }

    private static bool SameEmbeds(NotePreviewContext? before, NotePreviewContext? after)
        => ReferenceEquals(before, after) || before is not null && after is not null && before.CurrentId == after.CurrentId &&
           before.Embedded.Count == after.Embedded.Count &&
           before.Embedded.All(pair => after.Embedded.TryGetValue(pair.Key, out var note) && note == pair.Value);
}
