using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    public bool TryContinueBlock()
    {
        if (CurrentNote is null || host is null)
        {
            return false;
        }

        var (start, length) = host.GetSelection();
        if (length != 0)
        {
            return false;
        }

        var result = MarkdownEditing.ContinueBlockOnEnter(CurrentNote.Text, start);
        if (result is not { } edit)
        {
            return false;
        }

        ApplyResult(CurrentNote, edit);
        return true;
    }

    public void ApplyEdit(Func<string, int, int, EditResult> transform)
    {
        if (CurrentNote is { } tab && host is not null) ApplyEdit(tab, transform);
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    public void Undo() => ApplyHistory(undo: true);

    [RelayCommand(CanExecute = nameof(CanRedo))]
    public void Redo() => ApplyHistory(undo: false);

    private bool CanUndo() => CurrentNote?.CanUndo == true;
    private bool CanRedo() => CurrentNote?.CanRedo == true;

    private void ApplyHistory(bool undo)
    {
        if (CurrentNote is not { } tab) return;
        var edit = undo ? tab.Undo() : tab.Redo();
        if (edit is { } restored)
            host?.ApplyText(restored.Text, restored.SelectionStart, restored.SelectionLength);
    }

    private void ApplyEdit(NoteEditorViewModel tab, Func<string, int, int, EditResult> transform, bool focus = true)
    {
        if (!ReferenceEquals(tab, CurrentNote)) return;
        var selection = ReferenceEquals(tab, CurrentNote)
            ? host?.GetSelection() ?? (tab.CaretStart, 0)
            : (tab.CaretStart, 0);
        var start = Math.Clamp(selection.Item1, 0, tab.Text.Length);
        var length = Math.Clamp(selection.Item2, 0, tab.Text.Length - start);
        tab.UpdateSelection(start, length);
        var result = MarkdownEditing.CarrySelection(tab.Text, transform(tab.Text, start, length), start, length);
        ApplyResult(tab, result, focus);
    }

    private void ApplyResult(NoteEditorViewModel tab, EditResult result, bool focus = true)
    {
        var changed = !string.Equals(tab.Text, result.Text, StringComparison.Ordinal);
        var edit = tab.ApplyEdit(result);
        if (!ReferenceEquals(tab, CurrentNote) || host is null) return;

        if (changed)
            host.ApplyText(edit.Text, edit.SelectionStart, edit.SelectionLength);
        else
            host.SetSelection(edit.SelectionStart, edit.SelectionLength);
        if (focus) host.FocusEditor();
    }

    [RelayCommand] public void InsertTabSpaces() => ApplyEdit((t, s, l) => MarkdownEditing.InsertText(t, s, l, new string(' ', SettingsService.Instance.Editor.TabSize)));
    [RelayCommand] public void Indent() => ApplyEdit((t, s, l) => MarkdownEditing.Indent(t, s, l, SettingsService.Instance.Editor.TabSize));
    [RelayCommand] public void Unindent() => ApplyEdit((t, s, l) => MarkdownEditing.Unindent(t, s, l, SettingsService.Instance.Editor.TabSize));

    public bool TryAdvanceTableCell(bool reverse)
    {
        if (CurrentNote is null || host is null)
        {
            return false;
        }

        var (start, length) = host.GetSelection();
        var result = MarkdownEditing.AdvanceTableCell(CurrentNote.Text, start, length, reverse);
        if (result is not { } edit)
        {
            return false;
        }

        ApplyResult(CurrentNote, edit);

        return true;
    }

    public bool TryToggleTask()
    {
        if (CurrentNote is null || host is null)
        {
            return false;
        }

        var (start, _) = host.GetSelection();
        var result = MarkdownEditing.ToggleTaskAtCaret(CurrentNote.Text, start);
        if (result is not { } edit)
        {
            return false;
        }

        ApplyResult(CurrentNote, edit);
        return true;
    }

    public bool TryExpandSnippet()
    {
        if (CurrentNote is null || host is null)
        {
            return false;
        }

        var (start, _) = host.GetSelection();
        var result = MarkdownSnippets.TryExpand(CurrentNote.Text, start, fileName: CurrentNote.SnippetFileName);
        if (result is null)
        {
            return false;
        }

        ApplyEdit((_, _, _) => result.Value);
        return true;
    }

    public void CycleKanbanCard(int boardLine)
    {
        if (PreviewLine(boardLine) is { } line)
            ApplyEdit((text, _, _) => MarkdownKanban.Toggle(text, line));
    }

    public void MoveKanbanCard(int boardLine, int delta)
    {
        if (PreviewLine(boardLine) is { } line)
            ApplyEdit((text, _, _) => MarkdownKanban.Move(text, line, delta));
    }

    // The preview and the board can be older than the text (Live preview off): find the clicked line again.
    private int? PreviewLine(int previewLine)
    {
        if (CurrentNote?.CurrentLine(previewLine) is { } line) return line;
        host?.RefreshPreviewNow();
        return null;
    }

    public bool TryAutoPair(char opening)
    {
        if (CurrentNote is null || host is null)
        {
            return false;
        }

        var (start, length) = host.GetSelection();
        var result = MarkdownEditing.TryAutoPair(CurrentNote.Text, start, length, opening);
        if (result is not { } edit)
        {
            return false;
        }

        ApplyResult(CurrentNote, edit);
        return true;
    }

    public void SetTaskChecked(int previewLine, bool isChecked)
    {
        if (CurrentNote is not { } tab || PreviewLine(previewLine) is not { } line)
        {
            return;
        }

        var result = MarkdownEditing.SetTaskChecked(tab.Text, line, isChecked);
        ApplyResult(tab, result);
    }
}
