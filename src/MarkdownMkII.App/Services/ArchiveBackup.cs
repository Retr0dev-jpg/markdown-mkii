using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Services.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MarkdownMkII.Services;
public static class ArchiveBackup
{
    public static async Task CreateAsync()
    {
        if (await TryCreateAsync())
            await ArchiveDialogs.MessageAsync(Strings.T("ArchiveBackupTitle"), Strings.T("ArchiveBackupDone"));
    }

    /// <summary>Saves a backup where the user chooses; false when unsaved edits block it or the picker is cancelled.</summary>
    public static async Task<bool> TryCreateAsync()
    {
        var editor = ((MainWindow)App.MainWindow!).Editor;
        if (!await editor.FlushAsync(true))
            return false;
        var destination = await FilePickerService.SaveBackupAsync();
        if (destination is null)
            return false;
        await CreateAtAsync(destination.Path);
        return true;
    }

    private static async Task CreateAtAsync(string destination)
    {
        await SettingsService.Instance.FlushAsync();
        var temp = Path.Combine(AppPaths.Root, "backup-" + Guid.NewGuid().ToString("N") + ".db");
        var outputPath = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var preferences = JsonSerializer.Serialize(SettingsService.Instance.Current, SettingsService.JsonOptions);
        try
        {
            await NoteArchive.Database.BackupAsync(temp);
            await Task.Run(() =>
            {
                using var output = File.Create(outputPath);
                using var zip = new ZipArchive(output, ZipArchiveMode.Create);
                zip.CreateEntryFromFile(temp, "notes.db", CompressionLevel.Fastest);
                using var writer = new StreamWriter(zip.CreateEntry("settings.json", CompressionLevel.Fastest).Open());
                writer.Write(preferences);
            });
            File.Move(outputPath, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
            if (File.Exists(outputPath))
                File.Delete(outputPath);
        }
    }

    public static async Task RestoreAsync()
    {
        var source = await FilePickerService.OpenBackupAsync();
        if (source is null)
            return;
        var root = (FrameworkElement)App.MainWindow!.Content;
        var dialog = new ContentDialog
        {
            Title = Strings.T("ArchiveRestoreBackup"),
            Content = Strings.T("ArchiveRestoreDescription"),
            PrimaryButtonText = Strings.T("ArchiveRestoreBackup"),
            CloseButtonText = Strings.T("Cancel"),
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme
        };
        if (await ArchiveDialogs.ShowAsync(dialog) != ContentDialogResult.Primary)
            return;
        var editor = ((MainWindow)App.MainWindow!).Editor;
        // Closed before anything is copied, so no edit typed during the restore escapes the safety backup.
        if (!await editor.FlushAsync(true) || !await CloseEditorAsync(editor))
        {
            await ArchiveDialogs.MessageAsync(Strings.T("ArchiveRestoreBackup"), Strings.T("ArchiveRestoreUnsaved"));
            return;
        }
        var database = Path.Combine(AppPaths.Root, "restore-" + Guid.NewGuid().ToString("N") + ".db");
        var rollback = database + ".previous";
        var previousSettings = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(SettingsService.Instance.Current, SettingsService.JsonOptions), SettingsService.JsonOptions)!;
        string? safety = null;
        var replacing = false;
        var keepRollback = false;
        try
        {
            AppSettings settings;
            using (var zip = ZipFile.OpenRead(source.Path))
            {
                var archive = zip.GetEntry("notes.db") ?? throw new InvalidDataException("notes.db");
                var preferences = zip.GetEntry("settings.json") ?? throw new InvalidDataException("settings.json");
                using (var input = preferences.Open())
                    settings = await JsonSerializer.DeserializeAsync<AppSettings>(input, SettingsService.JsonOptions) ?? throw new InvalidDataException("settings.json");
                await Task.Run(() => archive.ExtractToFile(database));
            }
            // Before the safety backup and the lock: a file the restore would refuse changes nothing.
            await NoteArchive.Database.ValidateRestoreAsync(database);

            safety = Path.Combine(AppPaths.Root, SafetyPrefix + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..6] + ".mkii-backup");
            await CreateAtAsync(safety);
            await Task.Run(PruneSafetyBackups);
            await NoteArchive.Database.BackupAsync(rollback);
            await NoteSecurity.LockAsync();
            replacing = true;
            await NoteArchive.Database.RestoreAsync(database);
            await SettingsService.Instance.RestorePreferencesAsync(settings);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Archive", "Archive restore failed", ex);
            var invalid = ex is InvalidDataException or JsonException;
            // NoteDatabase.RestoreAsync throws InvalidDataException only while validating, before it changes the archive.
            if (replacing && !invalid) keepRollback = !await TryRollBackAsync(rollback, previousSettings);
            await ArchiveDialogs.MessageAsync(Strings.T("ArchiveActionFailed"), keepRollback
                ? Strings.Format(Strings.DefaultMap, "ArchiveRestoreRollbackFailed", safety!)
                : Strings.T(invalid ? "ArchiveRestoreInvalid" : "ArchiveRestoreFailed"));
            return;
        }
        finally
        {
            // A rollback that failed keeps its source for manual recovery.
            FileCleanup.Delete(keepRollback ? [database] : [database, rollback]);
        }

        // The backup is in place; these steps only refresh state, so a failure here never reverts it.
        try { await WindowsHelloProtection.DisableAsync(); }
        catch (Exception ex) { DiagnosticsService.LogError("Archive", "Windows Hello not turned off after a restore", ex); }
        await RefreshAfterRestoreAsync();
        await ArchiveDialogs.MessageAsync(Strings.T("ArchiveRestoreBackup"), Strings.T("ArchiveRestoreDone"));
    }

    private static async Task<bool> CloseEditorAsync(ViewModels.EditorViewModel editor)
    {
        await editor.CloseEditorAsync();
        return editor.CurrentNote is null;
    }

    private const string SafetyPrefix = "before-restore-";
    private const int SafetyBackupsKept = 3;

    // Each safety backup is a full copy, still readable with the credentials of its time; older ones are superseded.
    private static void PruneSafetyBackups()
    {
        try
        {
            FileCleanup.Delete(Directory.EnumerateFiles(AppPaths.Root, SafetyPrefix + "*.mkii-backup")
                .OrderByDescending(File.GetLastWriteTimeUtc).Skip(SafetyBackupsKept).ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticsService.LogError("Archive", "Older safety backups not removed", ex);
        }
    }

    private static async Task<bool> TryRollBackAsync(string rollback, AppSettings previousSettings)
    {
        try
        {
            await NoteArchive.Database.RestoreAsync(rollback);
            await SettingsService.Instance.RestorePreferencesAsync(previousSettings);
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Archive", "Previous archive not put back after a failed restore", ex);
            return false;
        }
        finally { await RefreshAfterRestoreAsync(); }
    }

    private static async Task RefreshAfterRestoreAsync()
    {
        try { await NoteSecurity.RefreshSettingsAsync(notify: true); }
        catch (Exception ex) { DiagnosticsService.LogError("Archive", "Protection settings not reloaded after a restore", ex); }
        NoteArchive.NotifyChanged();
    }
}
