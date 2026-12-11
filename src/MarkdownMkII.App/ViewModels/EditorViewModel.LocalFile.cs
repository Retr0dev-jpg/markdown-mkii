using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;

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
        var overwrite = localOverwrite?.Allows(path, File.GetLastWriteTimeUtc(path)) == true;
        if (!overwrite && DocumentStore.IsNewerOnDisk(path, tab.FileWriteTimeUtc))
            throw new LocalFileConflictException();
        await localFiles.SaveAsync(path, pending.Snapshot.Text, tab.FileProfile);
        localOverwrite = null;
        tab.CompleteLocalSave(pending.Snapshot, File.GetLastWriteTimeUtc(path));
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
                    localOverwrite = new(path, File.GetLastWriteTimeUtc(path));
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            DiagnosticsService.LogError("LocalFile", "The local file conflict was not resolved", ex);
            return false;
        }
        finally
        {
            localConflictOpen = false;
        }
    }
}

internal sealed class LocalFileConflictException() : IOException("The file was changed by another program.");
