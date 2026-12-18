using System.Runtime.InteropServices;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    private readonly DocumentStore localFiles = new();
    private LocalOverwriteConsent? localOverwrite;
    private bool localConflictOpen;
    private bool localConflictDismissed;

    /// <summary>Opens a Markdown file for editing in place, without importing it into the archive.</summary>
    public async Task OpenLocalFileAsync(string path)
    {
        if (NoteSecurity.Blocking) return;
        if (HasVolatileProtectedDraft && !await NoteSecurity.EnsureUnlockedAsync()) return;
        string? failure = null;
        await navigationGate.WaitAsync();
        try
        {
            if (NoteSecurity.Blocking) return;
            path = Path.GetFullPath(path);
            if (string.Equals(CurrentNote?.FilePath, path, StringComparison.OrdinalIgnoreCase))
            {
                NavigateToEditor();
                return;
            }

            var file = await localFiles.LoadAsync(path);
            if (!await FlushAsync(true) || NoteSecurity.Blocking)
                return;
            var previous = CurrentNote;
            var tab = new NoteEditorViewModel();
            tab.LoadLocalFile(file);
            localConflictDismissed = false;
            CurrentNote = tab;
            if (previous?.Metadata?.IsProtected == true) previous.ClearSensitiveState();
            NavigateToEditor();
        }
        catch (DocumentTooLargeException ex)
        {
            DiagnosticsService.LogError("LocalFile", "Opening the local file failed", ex);
            failure = Strings.Format(Strings.DefaultMap, "LocalFileTooLarge", DocumentStore.MaxFileBytes / (1024 * 1024));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            DiagnosticsService.LogError("LocalFile", "Opening the local file failed", ex);
            failure = ex.Message;
        }
        finally
        {
            navigationGate.Release();
        }

        if (failure is not null)
            await ArchiveDialogs.MessageAsync(Strings.T("LocalFileOpenFailed"), failure);
    }

    private async Task SaveLocalFileAsync(PendingSave pending)
    {
        var tab = pending.Tab;
        var path = tab.FilePath!;
        // A failed overwrite is retried only while the disk still holds the version the user chose to replace.
        var overwrite = localOverwrite?.Allows(path, DocumentStore.GetLastWriteTimeUtc(path)) == true;
        if (!overwrite && DocumentStore.IsNewerOnDisk(path, tab.FileWriteTimeUtc))
            throw new LocalFileConflictException();
        // The stamp read right after the write: reading it here, after the await, could take another program's write for ours.
        var saved = await localFiles.SaveAsync(path, pending.Snapshot.Text, tab.FileProfile);
        localOverwrite = null;
        tab.CompleteLocalSave(pending.Snapshot, saved.LastWriteTimeUtc, saved.Profile);
    }

    /// <summary>Asks whether to reload or overwrite a file changed by another program; true when the conflict is resolved.</summary>
    private async Task<bool> ResolveLocalConflictAsync(bool checkpoint)
    {
        // Automatic saves stop asking once the user has cancelled; closing or switching asks again.
        if (localConflictOpen || (!checkpoint && localConflictDismissed) || CurrentNote is not { FilePath: { } path } tab)
            return false;
        localConflictOpen = true;
        try
        {
            switch (await ArchiveDialogs.LocalFileChangedAsync(Path.GetFileName(path)))
            {
                case LocalFileChoice.Overwrite:
                    localConflictDismissed = false;
                    localOverwrite = new(path, DocumentStore.GetLastWriteTimeUtc(path));
                    return true;
                case LocalFileChoice.Reload:
                    var file = await localFiles.LoadAsync(path);
                    if (!ReferenceEquals(tab, CurrentNote)) return false;
                    ApplyEdit(tab, (_, _, _) => new EditResult(file.Text, 0, 0), focus: false);
                    tab.MarkLocalFileLoaded(file);
                    localConflictDismissed = false;
                    return true;
                default:
                    localConflictDismissed = true;
                    return false;
            }
        }
        // COMException: another ContentDialog is already open.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            DiagnosticsService.LogError("LocalFile", "The local file conflict was not resolved", ex);
            return false;
        }
        finally
        {
            localConflictOpen = false;
        }
    }

    private enum SaveFailureChoice { Cancel, SaveCopy, Discard }

    private bool saveFailureOpen;

    /// <summary>Offers to keep the changes in a copy or to discard them; true when nothing is left unsaved.</summary>
    private async Task<bool> ResolveSaveFailureAsync(NoteEditorViewModel tab, Exception error, bool protectCopy)
    {
        if (saveFailureOpen || NoteSecurity.Blocking || tab.SavedText is null)
            return false;
        saveFailureOpen = true;
        // Nothing is saved while the user decides; cancelling schedules the retry again.
        saveDelay.Stop();
        saveDeadline.Stop();
        try
        {
            var choice = await AskSaveFailureAsync(tab.FilePath is { } path ? Path.GetFileName(path) : tab.Title, error.Message);
            if (choice == SaveFailureChoice.Cancel || NoteSecurity.Blocking || !ReferenceEquals(tab, CurrentNote))
                return false;
            // A save already running when the dialog opened may have stored the changes.
            if (!tab.IsDirty)
                return true;
            if (choice == SaveFailureChoice.SaveCopy)
            {
                if (!await SaveCopyAsync(tab, protectCopy))
                    return false;
                // A local document now edits its copy; typing during the picker is saved there next.
                if (tab.IsLocalFile)
                    return !tab.IsDirty;
            }

            // Discarded, or kept in the copy: the note returns to the text saved last, as an edit that can be undone.
            if (ReferenceEquals(tab, CurrentNote) && tab.SavedText is { } savedText)
                ApplyEdit(tab, (_, _, _) => new EditResult(savedText, 0, 0), focus: false);
            saveRetry.Succeed();
            return !tab.IsDirty;
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Keeping the unsaved changes failed", ex);
            try { await ArchiveDialogs.MessageAsync(Strings.T("ArchiveActionFailed"), ErrorMessages.Text(ex)); }
            catch (COMException) { }
            return false;
        }
        finally
        {
            saveFailureOpen = false;
        }
    }

    private async Task<bool> SaveCopyAsync(NoteEditorViewModel tab, bool protect)
    {
        var snapshot = tab.CaptureSaveSnapshot();
        if (tab.FilePath is { } path)
        {
            var file = await FilePickerService.SaveMarkdownAsync(Path.GetFileName(path));
            if (file is null || !ReferenceEquals(tab, CurrentNote))
                return false;
            var saved = await localFiles.SaveAsync(file.Path, snapshot.Text, tab.FileProfile);
            tab.MoveLocalFile(file.Path, saved.LastWriteTimeUtc, snapshot, saved.Profile);
            localOverwrite = null;
            localConflictDismissed = false;
            return true;
        }

        var title = tab.Title + " " + Strings.T("ArchiveCopySuffix");
        var note = protect || tab.Metadata?.IsProtected == true
            ? await NoteArchive.Database.CreateProtectedAsync(title, snapshot.Text, tab.NoteId)
            : await NoteArchive.Database.CreateAsync(title, snapshot.Text);
        NoteArchive.NotifyChanged(ArchiveChangeKind.Inserted, note.Summary);
        return true;
    }

    private static async Task<SaveFailureChoice> AskSaveFailureAsync(string name, string reason)
    {
        if (App.MainWindow?.Content is not FrameworkElement root)
            return SaveFailureChoice.Cancel;
        var dialog = new ContentDialog
        {
            Title = Strings.T("SaveFailedTitle"),
            Content = new TextBlock { Text = Strings.Format(Strings.DefaultMap, "SaveFailedBody", name, reason), TextWrapping = TextWrapping.Wrap, MaxWidth = 520 },
            PrimaryButtonText = Strings.T("SaveFailedCopy"),
            SecondaryButtonText = Strings.T("SaveFailedDiscard"),
            CloseButtonText = Strings.T("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme
        };
        // The window can be closed while a prompt is open: the gate waits for it, as WinUI shows one dialog at a time.
        return await ArchiveDialogs.ShowAsync(dialog) switch
        {
            ContentDialogResult.Primary => SaveFailureChoice.SaveCopy,
            ContentDialogResult.Secondary => SaveFailureChoice.Discard,
            _ => SaveFailureChoice.Cancel
        };
    }
}

internal sealed class LocalFileConflictException() : IOException("The file was changed by another program.");
