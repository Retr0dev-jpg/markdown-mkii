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

    private static bool SameEmbeds(NotePreviewContext? before, NotePreviewContext? after)
        => ReferenceEquals(before, after) || before is not null && after is not null && before.CurrentId == after.CurrentId &&
           before.Embedded.Count == after.Embedded.Count &&
           before.Embedded.All(pair => after.Embedded.TryGetValue(pair.Key, out var note) && note == pair.Value);
}
