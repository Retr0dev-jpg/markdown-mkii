using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Services;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ToggleSlides()
    {
        if (CurrentNote is null)
        {
            return;
        }

        CurrentNote.SlideIndex = CurrentNote.SlideIndex < 0 ? 0 : -1;
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ToggleKanban()
    {
        if (CurrentNote is null)
        {
            return;
        }

        CurrentNote.KanbanMode = !CurrentNote.KanbanMode;
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ToggleFocus()
    {
        if (CurrentNote is null)
        {
            return;
        }

        CurrentNote.FocusMode = !CurrentNote.FocusMode;
        if (CurrentNote.FocusMode)
        {
            CurrentNote.KanbanMode = false;
            CurrentNote.DiffMode = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task ToggleDiffAsync()
    {
        if (CurrentNote is null)
        {
            return;
        }

        var tab = CurrentNote;
        if (!tab.DiffMode)
        {
            var versions = await NoteArchive.Database.RevisionsAsync(tab.NoteId!);
            if (!ReferenceEquals(tab, CurrentNote)) return;
            tab.DiffAgainstText = versions.FirstOrDefault(r => r.Markdown != tab.Text)?.Markdown ?? tab.Text;
        }
        tab.DiffMode = !tab.DiffMode;
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void NextSlide() => CurrentNote?.ShiftSlide(1);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void PreviousSlide() => CurrentNote?.ShiftSlide(-1);

    [RelayCommand]
    public void ToggleImmersive() => host?.ToggleImmersive();

    [RelayCommand]
    public void ExitImmersive() => host?.SetImmersive(false);

    [RelayCommand]
    public Task ShowCommandPaletteAsync() => Views.CommandPaletteDialog.ShowForAsync(this);

    [RelayCommand]
    public void ToggleWordWrap()
        => _ = SettingsService.Instance.UpdateAsync(SettingsArea.Editor, s => s.Editor.WordWrap = !s.Editor.WordWrap);

    [RelayCommand]
    public void SetViewMode(string mode)
    {
        if (CurrentNote is null)
        {
            return;
        }

        CurrentNote.ViewMode = mode switch
        {
            "Editor" => EditorViewMode.Editor,
            "Preview" => EditorViewMode.Preview,
            "SplitVertical" => EditorViewMode.SplitVertical,
            _ => EditorViewMode.Split
        };
    }
}
