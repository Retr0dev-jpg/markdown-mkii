using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel : ObservableObject
{
    private IEditorHost? host;
    private IRelayCommand[]? selectionCommands;
    [ObservableProperty] public partial NoteEditorViewModel? CurrentNote { get; set; }
    public bool HasUnsavedChanges => CurrentNote?.IsDirty == true;

    public void AttachHost(IEditorHost editorHost)
    {
        ArgumentNullException.ThrowIfNull(editorHost);
        host = editorHost;
    }

    /// <summary>
    /// Called when the page unloads: an unloaded page no longer hears the lock, so the view model must neither keep it
    /// (and the note text in its controls) alive nor call it. Commands and navigation work without a host.
    /// </summary>
    public void DetachHost(IEditorHost editorHost)
    {
        if (ReferenceEquals(host, editorHost))
            host = null;
    }

    private void NotifySelectionCommands()
    {
        selectionCommands ??= EditorPalette.Commands(this).Select(item => item.Command).Distinct().ToArray();
        foreach (var command in selectionCommands) command.NotifyCanExecuteChanged();
    }

    private bool HasNote() => CurrentNote is not null;

    private void NavigateToEditor()
    {
        // A Library start page can open a note before an EditorPage has attached its host.
        if (host is null && App.MainWindow is MainWindow window)
            window.NavigateToEditor();
        else
            host?.NavigateToEditor();
    }

}
