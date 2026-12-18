using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    // Like other editors, Ctrl+F always shows and focuses the find bar; Esc or its close button hides it.
    [RelayCommand]
    public void ShowFind()
    {
        if (CurrentNote is not null)
        {
            host?.ShowFind();
        }
    }

    [RelayCommand]
    public async Task GoToLineAsync()
    {
        if (CurrentNote is not { } tab || host is null)
        {
            return;
        }

        var value = await host.PromptAsync(Strings.T("GoToLineTitle"), "1");
        if (!int.TryParse(value, out var line) || line < 1 || !ReferenceEquals(tab, CurrentNote))
        {
            return;
        }

        var map = new LineMap(CurrentNote.Text);
        var offset = map.OffsetOfLine(line - 1);
        host.SetSelection(offset, 0);
        host.FocusEditor();
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ToggleFoldHeading()
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        CurrentNote.EnsureParsed();
        var line = CurrentNote.Parsed?.Lines.LineOfOffset(host.GetSelection().Start) ?? 0;
        CurrentNote.ToggleFold(line);
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void FoldAllHeadings()
    {
        if (CurrentNote is null)
        {
            return;
        }

        CurrentNote.EnsureParsed();
        HeadingFold.FoldAll(CurrentNote.FoldedHeadings, CurrentNote.Outline, CurrentNote.Text);
        CurrentNote.NotifyOutline();
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void UnfoldAllHeadings()
    {
        if (CurrentNote is null)
        {
            return;
        }

        HeadingFold.UnfoldAll(CurrentNote.FoldedHeadings);
        CurrentNote.NotifyOutline();
    }

    public void ToggleFoldHeadingAt(int outlineLine)
    {
        // The outline row comes from the last parse, which typing may have made stale.
        if (CurrentNote?.CurrentLine(outlineLine) is { } line)
        {
            CurrentNote.ToggleFold(line);
        }
    }

    public void GoToSourceLine(int line)
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        var map = new LineMap(CurrentNote.Text);
        var offset = map.OffsetOfLine(Math.Clamp(line, 0, Math.Max(0, map.LineCount - 1)));
        host.SetSelection(offset, 0);
        host.FocusEditor();
    }

    public void GoToHeading(string id)
    {
        if (CurrentNote is null)
        {
            return;
        }

        CurrentNote.EnsureParsed();
        var node = CurrentNote.Outline.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.Title, id, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.Title.Replace(' ', '-'), id, StringComparison.OrdinalIgnoreCase));
        if (node is not null)
        {
            GoToSourceLine(node.SourceLine);
            return;
        }

        var marker = id.StartsWith('^') ? id : "^" + id;
        var map = new LineMap(CurrentNote.Text);
        for (var line = 0; line < map.LineCount; line++)
        {
            var trimmed = map.LineText(line).TrimEnd();
            if (trimmed.Equals(marker, StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith(" " + marker, StringComparison.OrdinalIgnoreCase))
            {
                GoToSourceLine(line);
                return;
            }
        }
    }

    public void GoToFootnote(string label)
    {
        if (CurrentNote is null || host is null || string.IsNullOrWhiteSpace(label))
        {
            return;
        }

        var needle = "[^" + label + "]:";
        var index = CurrentNote.Text.IndexOf(needle, StringComparison.Ordinal);
        if (index < 0)
        {
            return;
        }

        host.SetSelection(index, 0);
        host.FocusEditor();
    }

    [RelayCommand]
    public void SelectLine()
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        var (start, length) = host.GetSelection();
        var range = MarkdownEditing.LineSelection(CurrentNote.Text, start, length);
        host.SetSelection(range.Start, range.Length);
        host.FocusEditor();
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void GoToNextIssue() => GoToIssue(1);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void GoToPreviousIssue() => GoToIssue(-1);

    private void GoToIssue(int direction)
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        CurrentNote.EnsureParsed();
        if (CurrentNote.Parsed is null)
        {
            return;
        }

        var issues = CurrentNote.Parsed.Diagnostics;
        if (issues.Count == 0)
        {
            return;
        }

        var (start, _) = host.GetSelection();
        var line = new LineMap(CurrentNote.Text).LineOfOffset(start);
        MarkdownIssue? target = null;
        if (direction > 0)
        {
            target = issues.FirstOrDefault(issue => issue.Line > line) ?? issues[0];
        }
        else
        {
            for (var i = issues.Count - 1; i >= 0; i--)
            {
                if (issues[i].Line < line)
                {
                    target = issues[i];
                    break;
                }
            }

            target ??= issues[^1];
        }

        GoToSourceLine(target.Line);
        CurrentNote.IssueStatus = EditorRules.IssueKey(target.Code) is { } key
            ? Strings.Format(Strings.DefaultMap, key, EditorRules.IssueSubject(target.Subject))
            : null;
    }

    [RelayCommand]
    public async Task ShowQuickOpenAsync() { var note = await ArchiveDialogs.PickNoteAsync(); if (note is not null) await OpenNoteAsync(note.Id); }

    [RelayCommand]
    public void ShowGoToHeading() => host?.ShowGoToHeading();
}
