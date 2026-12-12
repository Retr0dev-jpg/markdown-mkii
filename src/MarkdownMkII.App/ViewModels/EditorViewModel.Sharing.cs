using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public void Print() => host?.Print();

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public void CopyWikilink()
    {
        if (CurrentNote is not { NoteId: { } id } tab)
        {
            return;
        }

        var stem = "note://" + id;
        var (start, _) = host?.GetSelection() ?? (0, 0);
        var map = new LineMap(tab.Text);
        var raw = map.LineText(map.LineOfOffset(Math.Clamp(start, 0, tab.Text.Length)));
        var level = MarkdownEditing.HeadingLevel(raw);
        var heading = level is >= 1 and <= 6 ? raw.TrimStart()[level..].Trim() : string.Empty;
        _ = CopyToClipboardAsync(heading.Length == 0 ? "[[" + stem + "|" + tab.Title + "]]" : "[[" + stem + "#" + heading + "|" + heading + "]]");
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void CopyQuote()
    {
        if (CurrentNote is null)
        {
            return;
        }

        var (start, length) = host?.GetSelection() ?? (0, 0);
        start = Math.Clamp(start, 0, CurrentNote.Text.Length);
        length = Math.Clamp(length, 0, CurrentNote.Text.Length - start);
        var snippet = length > 0 ? CurrentNote.Text.Substring(start, length) : CurrentNote.Text;
        _ = CopyToClipboardAsync(MarkdownEditing.AsQuote(snippet));
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void CopyMarkdown()
    {
        if (CurrentNote is null)
        {
            return;
        }

        _ = CopyToClipboardAsync(CurrentNote.Text);
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public void Share() => host?.Share();

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void CopyHeadingLink()
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        CurrentNote.EnsureParsed();
        var (start, _) = host.GetSelection();
        var line = new LineMap(CurrentNote.Text).LineOfOffset(start);
        var node = CurrentNote.Outline.LastOrDefault(item => item.SourceLine <= line) ??
                   CurrentNote.Outline.FirstOrDefault();
        var title = node?.Title ?? CurrentNote.Title;
        var id = node?.Id ?? MarkdownEditing.HeadingAnchor(title);
        _ = CopyToClipboardAsync($"[{title}](#{id})");
    }
}
