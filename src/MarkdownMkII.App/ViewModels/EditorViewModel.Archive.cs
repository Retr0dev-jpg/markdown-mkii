using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.Storage;
using Windows.ApplicationModel.DataTransfer;

namespace MarkdownMkII.ViewModels;
public partial class EditorViewModel
{
    private readonly SemaphoreSlim navigationGate = new(1, 1);
    private readonly MarkdownMkII.Core.Editor.LatestSaveQueue<PendingSave> saves = new();
    private sealed record PendingSave(NoteEditorViewModel Tab, EditorSaveSnapshot Snapshot, long Version);
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer saveDelay;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer saveDeadline;
    private readonly SaveRetryPolicy saveRetry = new();
    [ObservableProperty]
    public partial string? SaveError { get; set; }

    [ObservableProperty]
    public partial bool IsSaving { get; set; }
    public string SaveStatus => SaveError is not null ? SaveError : IsSaving || HasUnsavedChanges ? Strings.T("ArchiveSaving") : Strings.T("WorkspaceSaved");

    public EditorViewModel()
    {
        NoteSecurity.Changed += (_, _) => NotifySecurityCommands();
        saves.StateChanged += (_, _) => IsSaving = saves.IsSaving;
        NoteArchive.Changed += async (_, change) =>
        {
            var tab = CurrentNote;
            if (tab?.NoteId is null || (change.Kind != ArchiveChangeKind.Reset && !change.Ids.Contains(tab.NoteId)))
                return;
            try
            {
                var summary = change.Summaries.FirstOrDefault(n => n.Id == tab.NoteId) ?? await NoteArchive.Database.SummaryAsync(tab.NoteId);
                if (summary is not null && ReferenceEquals(tab, CurrentNote))
                    tab.UpdateArchiveMetadata(summary);
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("Archive", "Updating the note metadata failed", ex);
            }
        };
        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        saveDelay = dispatcher.CreateTimer();
        saveDelay.IsRepeating = false;
        saveDelay.Interval = TimeSpan.FromMilliseconds(750);
        saveDeadline = dispatcher.CreateTimer();
        saveDeadline.IsRepeating = false;
        saveDeadline.Interval = SaveRetryPolicy.FirstDelay;
        saveDelay.Tick += async (_, _) => await FlushAsync();
        saveDeadline.Tick += async (_, _) => await FlushAsync();
    }

    partial void OnCurrentNoteChanged(NoteEditorViewModel? oldValue, NoteEditorViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.PropertyChanged -= OnTabStateChanged;
        if (newValue is not null)
            newValue.PropertyChanged += OnTabStateChanged;
        NotifySelectionCommands();
        NotifySecurityCommands();
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(SaveStatus));
    }

    private void OnTabStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NoteEditorViewModel.Text))
        {
            SaveError = null;
            saveDelay.Stop();
            saveDelay.Start();
            if (!saveDeadline.IsRunning)
                saveDeadline.Start();
        }

        if (e.PropertyName is nameof(NoteEditorViewModel.Text) or nameof(NoteEditorViewModel.IsDirty))
        {
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(SaveStatus));
        }

        if (e.PropertyName == nameof(NoteEditorViewModel.CanUndo))
            UndoCommand.NotifyCanExecuteChanged();
        if (e.PropertyName == nameof(NoteEditorViewModel.CanRedo))
            RedoCommand.NotifyCanExecuteChanged();
    }

    partial void OnSaveErrorChanged(string? value) => OnPropertyChanged(nameof(SaveStatus));
    partial void OnIsSavingChanged(bool value) => OnPropertyChanged(nameof(SaveStatus));
    /// <param name="protectCopy">The note's protection is about to change: a copy kept after a failed save is protected.</param>
    public async Task<bool> FlushAsync(bool checkpoint = false, bool protectCopy = false)
    {
        if (HasVolatileProtectedDraft && CurrentNote is null) { SaveError = Strings.T("SecurityPendingSave"); return false; }
        var requested = checkpoint;
        checkpoint |= SaveError is not null;
        saveDelay.Stop();
        saveDeadline.Stop();
        try
        {
            var wrote = await saves.FlushAsync(force =>
            {
                if (CurrentNote is not { } tab || (tab.NoteId is null && !tab.IsLocalFile) ||
                    ((!force || tab.IsLocalFile) && !tab.IsDirty))
                    return null;
                return new PendingSave(tab, tab.CaptureSaveSnapshot(), tab.Version);
            }, async (pending, force) =>
            {
                if (pending.Tab.IsLocalFile)
                {
                    await SaveLocalFileAsync(pending);
                    return;
                }
                var saved = await NoteArchive.Database.SaveAsync(pending.Tab.NoteId!, pending.Snapshot.Text, pending.Version, force);
                if (saved.Markdown != pending.Snapshot.Text && pending.Tab.Text == pending.Snapshot.Text)
                {
                    ApplyEdit(pending.Tab, (text, start, length) => MarkdownEditing.MapSelection(text, saved.Markdown, start, length), focus: false);
                    pending.Tab.CompleteArchiveSave(new EditorSaveSnapshot(saved.Markdown), saved.Version);
                }
                else pending.Tab.CompleteArchiveSave(pending.Snapshot, saved.Version);
                OnNoteSaved(saved.Summary.Id);
                if (saved.Version != pending.Version)
                {
                    pending.Tab.UpdateArchiveMetadata(saved.Summary);
                    NoteArchive.NotifyChanged(ArchiveChangeKind.Content, saved.Summary);
                }
            }, checkpoint);

            // Cleared only once this flush has saved: a flush queued behind a failing one must neither hide nor outlive that failure.
            SaveError = null;
            saveRetry.Succeed();
            saveDeadline.Interval = SaveRetryPolicy.FirstDelay;
            if (wrote && CurrentNote?.IsLocalFile != true) _ = RetryProtectionMaintenanceAsync();
            return true;
        }
        catch (LocalFileConflictException)
        {
            SaveError = Strings.T("LocalFileSaveFailed");
            return await ResolveLocalConflictAsync(requested) && await FlushAsync(requested, protectCopy);
        }
        catch (Exception ex)
        {
            var local = CurrentNote?.IsLocalFile == true;
            SaveError = Strings.T(local ? "LocalFileSaveFailed" : "ArchiveSaveFailed");
            // A persistent failure (read-only file, full disk) would otherwise log and retry every few seconds forever.
            if (saveRetry.Fail(ex))
                DiagnosticsService.LogError(local ? "LocalFile" : "Archive", local ? "Saving the local file failed" : "Saving the note failed", ex);
            // Asked before a retry is scheduled: a retry while the save-failure dialog is open would change what it keeps or discards.
            if (requested && await LeaveAfterFailedSaveAsync(ex, protectCopy))
                return true;
            // A conflict, a deleted note or a locked archive fails the same way on every retry.
            if (ex is not (NoteConflictException or NoteLockedException or KeyNotFoundException) && CurrentNote?.IsDirty == true)
            {
                saveDeadline.Interval = saveRetry.Delay;
                saveDeadline.Start();
            }
            return false;
        }
    }

    /// <summary>
    /// Switching or closing needs a save that just failed. With nothing unsaved only a history checkpoint is lost, so the
    /// editor may move on; otherwise the user can keep the changes in a copy or discard them instead of being stuck.
    /// </summary>
    private async Task<bool> LeaveAfterFailedSaveAsync(Exception error, bool protectCopy)
    {
        if (CurrentNote is not { } tab || (tab.IsDirty && !await ResolveSaveFailureAsync(tab, error, protectCopy)))
            return false;
        SaveError = null;
        return true;
    }

    private DateTimeOffset lastMaintenanceAttempt = DateTimeOffset.MinValue;

    // Cleanup after a failed protection change runs outside the save, so it can never make a save fail.
    private async Task RetryProtectionMaintenanceAsync()
    {
        if (NoteSecurity.Blocking || DateTimeOffset.UtcNow - lastMaintenanceAttempt < TimeSpan.FromMinutes(5)) return;
        lastMaintenanceAttempt = DateTimeOffset.UtcNow;
        try
        {
            if ((await NoteArchive.Database.ProtectionSettingsAsync()).MaintenancePending)
                await NoteSecurity.RetryMaintenanceAsync();
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Security", "Archive maintenance postponed", ex);
        }
    }

    [RelayCommand]
    private void RefreshPreview() => host?.RefreshPreviewNow();
    public void RefreshPreviewNow() => host?.RefreshPreviewNow();
    [RelayCommand]
    private void ShowReplace() => host?.ShowReplace();
    [RelayCommand]
    private void ToggleInspector() => host?.ToggleInspector();
    [RelayCommand]
    private void ToggleTask() => TryToggleTask();
    [RelayCommand]
    private Task ZoomInAsync() => ZoomAsync(1);
    [RelayCommand]
    private Task ZoomOutAsync() => ZoomAsync(-1);
    private static Task ZoomAsync(int delta) => SettingsService.Instance.UpdateAsync(MarkdownMkII.Core.Models.SettingsArea.Editor, s => s.Editor.FontSize = Math.Clamp(s.Editor.FontSize + delta, 10, 32));
    [RelayCommand]
    public Task SaveAsync() => FlushAsync();
    // Also called without a command wrapper (graph, links), so it reports its own failures.
    public async Task OpenNoteAsync(string id)
    {
        string? failure = null;
        try
        {
            if (NoteSecurity.Blocking || !await NoteSecurity.EnsureNoteAccessAsync(id)) return;
            if (HasVolatileProtectedDraft && !await NoteSecurity.EnsureUnlockedAsync()) return;
            var session = NoteArchive.Database.SessionVersion;
            await navigationGate.WaitAsync();
            try
            {
                if (NoteSecurity.Blocking) return;
                if (CurrentNote?.NoteId == id)
                {
                    NavigateToEditor();
                    return;
                }

                var note = await NoteArchive.Database.GetAsync(id);
                if (note is null || note.Summary.Trashed)
                    return;
                // Load first; edits made while reading must be included in the final flush.
                if (!await FlushAsync(true))
                    return;
                if (NoteSecurity.Blocking || session != NoteArchive.Database.SessionVersion) return;
                var previous = CurrentNote;
                var tab = new NoteEditorViewModel();
                tab.LoadArchiveNote(note);
                CurrentNote = tab;
                if (previous?.Metadata?.IsProtected == true) previous.ClearSensitiveState();
                NavigateToEditor();
            }
            finally
            {
                navigationGate.Release();
            }
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Archive", "Opening the note failed", ex);
            failure = ex.Message;
        }

        // Not the save status: its Retry button would retry a save, not the open.
        if (failure is not null)
            await ArchiveDialogs.MessageAsync(Strings.T("NoteOpenFailed"), failure);
    }

    [RelayCommand]
    public Task NewDocumentAsync() => CreateAndOpenAsync(Strings.T("Untitled"), string.Empty);

    /// <summary>Creates a note only once the editor can switch to it, so a refused switch leaves no orphan note.</summary>
    private async Task CreateAndOpenAsync(string title, string markdown)
    {
        if (NoteSecurity.Blocking) return;
        if (HasVolatileProtectedDraft && !await NoteSecurity.EnsureUnlockedAsync()) return;
        if (!await FlushAsync(true) || NoteSecurity.Blocking)
            return;
        var note = await NoteArchive.Database.CreateAsync(title, markdown);
        NoteArchive.NotifyChanged(ArchiveChangeKind.Inserted, note.Summary);
        await OpenNoteAsync(note.Summary.Id);
    }

    [RelayCommand]
    public Task CloseEditorAsync() => CloseEditorCoreAsync(protectCopy: false);

    /// <summary>
    /// Closes the note before its protection changes. A copy kept after a failed save is protected, so the newest
    /// edits of a note being protected never stay in a public note.
    /// </summary>
    internal Task CloseForProtectionChangeAsync() => CloseEditorCoreAsync(protectCopy: true);

    private async Task CloseEditorCoreAsync(bool protectCopy)
    {
        await navigationGate.WaitAsync();
        try
        {
            if (!await FlushAsync(true, protectCopy))
            {
                NavigateToEditor();
                return;
            }

            var previous = CurrentNote;
            CurrentNote = null;
            if (previous?.Metadata?.IsProtected == true) previous.ClearSensitiveState();
            if (App.MainWindow is MainWindow window)
                window.ShowEmptyWorkspace();
        }
        finally
        {
            navigationGate.Release();
        }
    }

    [RelayCommand]
    public Task OpenAsync() => ArchiveDialogs.ImportAsync();
    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public Task ExportMarkdownAsync() => CurrentNote?.NoteId is { } id ? ArchiveDialogs.ExportAsync([id]) : Task.CompletedTask;
    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task ExportHtmlAsync()
    {
        // A lock while the picker is open clears the tab, so its id is read before awaiting.
        if (CurrentNote is not { NoteId: { } id } tab)
            return;
        var file = await FilePickerService.SaveHtmlAsync(tab.Title + ".html");
        if (file is null || NoteSecurity.Blocking)
            return;
        await ArchiveDialogs.ExportHtmlAsync(id, file.Path);
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task RenameAsync()
    {
        if (CurrentNote?.NoteId is not { } id)
            return;
        await ArchiveDialogs.RenameAsync(id);
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task DuplicateDocumentAsync()
    {
        if (CurrentNote?.NoteId is not { } id || !await FlushAsync(true))
            return;
        await ArchiveDialogs.DuplicateAsync(id);
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task ToggleStarAsync()
    {
        if (CurrentNote?.NoteId is not { } id)
            return;
        await ArchiveDialogs.ToggleFavoriteAsync(id);
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task RestoreHistoryAsync()
    {
        // A checkpoint stores the current text as a version first: within a minute of the last version an
        // ordinary save would not, and the restored text would then overwrite it for good.
        if (CurrentNote is not { NoteId: { } id } tab || host is null || !await FlushAsync(true))
            return;
        if (!ReferenceEquals(tab, CurrentNote) || NoteSecurity.Blocking)
            return;
        var items = await NoteArchive.Database.RevisionsAsync(id);
        // Leaving the editor while the versions load detaches its page, and a lock closes the note.
        if (host is not { } picker || !ReferenceEquals(tab, CurrentNote) || NoteSecurity.Blocking)
            return;
        if (items.Count == 0)
        {
            await ArchiveDialogs.MessageAsync(Strings.T("CmdHistory.Label"), Strings.T("HistoryEmpty"));
            return;
        }

        var labels = items.Select((r, i) => $"{r.Created.LocalDateTime:g} · {i + 1}").ToArray();
        var chosen = await picker.PickAsync(Strings.T("CmdHistory.Label"), Strings.T("HistorySearch"), labels);
        var index = Array.IndexOf(labels, chosen);
        if (index < 0)
            return;
        ApplyEdit(tab, (_, _, _) => new EditResult(items[index].Markdown, 0, 0));
    }

    [RelayCommand]
    public async Task ImageAsync()
    {
        var file = await FilePickerService.OpenImageAsync();
        if (file is not null)
            await InsertPastedImageAsync(file.Path);
    }

    // Paste and drop call this directly; a lock during the copy makes the archive refuse the attachment.
    public async Task InsertPastedImageAsync(string path)
    {
        if (CurrentNote is not { } tab)
            return;
        try
        {
            if (tab.FilePath is { } documentPath)
            {
                ApplyEdit(tab, (t, s, l) => MarkdownEditing.InsertImage(t, s, l,
                    MarkdownMkII.Core.Preview.LinkResolver.ToMarkdownRelativePath(documentPath, path),
                    Path.GetFileNameWithoutExtension(path)));
                return;
            }
            string id;
            await using (var stream = File.OpenRead(path))
                id = await NoteArchive.Database.AddAttachmentAsync(stream, Path.GetFileName(path), noteId: tab.NoteId);
            if (!ReferenceEquals(CurrentNote, tab))
                return;
            ApplyEdit(tab, (t, s, l) => MarkdownEditing.InsertImage(t, s, l, "attachment://" + id, Path.GetFileNameWithoutExtension(path)));
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Image not attached", ex);
            var reason = ex is AttachmentTooLargeException
                ? Strings.Format(Strings.DefaultMap, "ArchiveAttachmentTooLarge", NoteDatabase.MaxAttachmentBytes / (1024 * 1024))
                : ErrorMessages.Text(ex);
            await ArchiveDialogs.MessageAsync(Strings.T("ArchiveActionFailed"), reason);
        }
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task WikiAsync()
    {
        if (CurrentNote is not { } tab)
            return;
        var note = await ArchiveDialogs.PickNoteAsync();
        if (note is null || !ReferenceEquals(tab, CurrentNote))
            return;
        // With hidden details a protected title must not be copied into another note's text.
        var label = note.IsProtected && (await NoteArchive.Database.ProtectionSettingsAsync()).HideDetails
            ? Strings.T("SecurityProtectedNote")
            : note.Title;
        if (!ReferenceEquals(tab, CurrentNote)) return;
        ApplyEdit(tab, (t, s, l) => EditorRules.InsertNoteLink(t, s, l, note.Id, label));
    }

    // Preview and panel clicks call this directly, so failures are reported here.
    public Task OpenTargetAsync(string target) => ArchiveDialogs.RunAsync(() => OpenTargetCoreAsync(target));

    private async Task OpenTargetCoreAsync(string target)
    {
        var(path, heading) = MarkdownMkII.Core.Preview.LinkResolver.SplitFragment(target);
        if (path.Length == 0)
        {
            if (heading is not null)
                GoToHeading(heading);
            return;
        }

        // Even checking that such a file exists would send the user's credentials to that machine.
        if (LocalPaths.IsNetworkPath(path))
        {
            await LocalFileLauncher.ExplainNetworkPathAsync(path);
            return;
        }

        if (CurrentNote?.FilePath is { } documentPath &&
            MarkdownMkII.Core.Preview.LinkResolver.TryResolveLocal(path, documentPath) is { } localPath)
        {
            if (!DocumentStore.IsMarkdown(localPath))
            {
                if (await ConfirmLaunchAsync(localPath))
                    await LocalFileLauncher.OpenAsync(localPath);
                return;
            }
            await OpenLocalFileAsync(localPath);
            if (heading is not null && string.Equals(CurrentNote?.FilePath, localPath, StringComparison.OrdinalIgnoreCase))
                GoToHeading(heading);
            return;
        }
        if (path.StartsWith("wiki:", StringComparison.OrdinalIgnoreCase))
            path = Uri.UnescapeDataString(path[5..].TrimStart('/'));
        if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            path = path[..^3];
        var matches = await NoteArchive.Database.ResolveAsync(path);
        if (matches.Count == 0 && !NoteArchive.Database.IsUnlocked && (await NoteArchive.Database.ProtectionSettingsAsync()).Configured)
        {
            if (!await NoteSecurity.EnsureUnlockedAsync()) return;
            matches = await NoteArchive.Database.ResolveAsync(path);
        }
        var selected = matches.Count == 1 ? matches[0] : matches.Count > 1 ? await ArchiveDialogs.PickNoteAsync(matches) : null;
        if (selected is null)
            return;
        await OpenNoteAsync(selected.Id);
        if (CurrentNote?.NoteId == selected.Id && heading is not null)
            GoToHeading(heading);
    }

    private readonly HashSet<string> launchFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A local document can come from anywhere: other files it links to open only after a confirmation, once per folder and session.</summary>
    private async Task<bool> ConfirmLaunchAsync(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? path;
        if (launchFolders.Contains(folder)) return true;
        if (host is null || !await host.ConfirmAsync(Strings.T("LocalFileLaunchTitle"),
                Strings.Format(Strings.DefaultMap, "LocalFileLaunchBody", path), Strings.T("LocalFileLaunchOpen")))
            return false;
        launchFolders.Add(folder);
        return true;
    }

    [RelayCommand]
    public async Task GoToDefinitionAsync()
    {
        if (CurrentNote is not { } tab || host is null)
            return;
        var(start, _) = host.GetSelection();
        var wiki = WikiLinks.AtCaret(tab.Text, start);
        if (wiki is { } link)
        {
            await OpenTargetAsync(link.Target + (link.Heading is null ? "" : "#" + link.Heading));
            return;
        }

        var markdown = WikiLinks.MarkdownLinkAt(tab.Text, start);
        if (markdown is { } md)
            await OpenTargetAsync(md.Url);
    }

    [RelayCommand]
    public async Task RenameHeadingAsync()
    {
        if (CurrentNote is not { } tab || host is null)
            return;
        var title = await host.PromptAsync(Strings.T("CmdRenameHeading.Label"), "");
        if (string.IsNullOrWhiteSpace(title))
            return;
        ApplyEdit(tab, (t, s, l) => MarkdownEditing.RenameHeading(t, s, title)?.Result ?? new(t, s, l));
    }

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public async Task ExtractToNoteAsync()
    {
        if (CurrentNote is not { NoteId: { } sourceId } tab || host is null)
            return;
        var (start, length) = host.GetSelection();
        start = Math.Clamp(start, 0, tab.Text.Length);
        length = Math.Clamp(length, 0, tab.Text.Length - start);
        if (length == 0)
            return;
        var selected = tab.Text.Substring(start, length);
        var title = (await host.PromptAsync(Strings.T("CmdExtractNote.Label"), Strings.T("Untitled")))?.Trim();
        // The text can change while the prompt is open, for example when a save rewrites attachment links.
        if (string.IsNullOrEmpty(title) || !ReferenceEquals(tab, CurrentNote) || NoteSecurity.Blocking || !EditorRules.Holds(tab.Text, start, selected))
            return;
        var note = tab.Metadata?.IsProtected == true
            ? await NoteArchive.Database.CreateProtectedAsync(title, selected, sourceId)
            : await NoteArchive.Database.CreateAsync(title, selected);
        NoteArchive.NotifyChanged(ArchiveChangeKind.Inserted, note.Summary);
        var link = EditorRules.NoteLink(EditorRules.EscapeLinkText(title), note.Summary.Id);
        ApplyEdit(tab, (t, s, l) => EditorRules.Holds(t, start, selected) ? MarkdownEditing.InsertText(t, start, selected.Length, link) : new EditResult(t, s, l));
    }

    [RelayCommand]
    public void CopyHtml()
    {
        if (CurrentNote is not { } tab)
            return;
        var html = MarkdownMkII.Core.DocumentParser.ToHtml(tab.Text);
        _ = CopyToClipboardAsync(html, html);
    }

    /// <summary>Copies note content, asking first when the note is protected.</summary>
    private async Task CopyToClipboardAsync(string text, string? html = null)
    {
        try
        {
            var source = CopySource.Of(CurrentNote);
            if (!await NoteSecurity.ConfirmCopyAsync(source.Tab)) return;
            // A lock while the confirmation was open closes the note; its text must not be copied afterwards.
            if (!source.CanCopy(CurrentNote, NoteSecurity.Blocking || !NoteArchive.Database.IsUnlocked)) return;
            var package = new DataPackage();
            package.SetText(text);
            if (html is not null) package.SetHtmlFormat(HtmlFormatHelper.CreateHtmlFormat(html));
            MarkdownMkII.Services.Interop.ProtectedClipboard.SetContent(package, source.IsProtected);
        }
        catch (Exception ex) { DiagnosticsService.LogError("Editor", "Copy to the clipboard failed", ex); }
    }

    private bool HasArchiveNote() => CurrentNote?.NoteId is not null;
    [RelayCommand]
    public Task NewDailyAsync() => PeriodicAsync(MarkdownTemplates.DailyId, DateTime.Today);
    [RelayCommand]
    public Task NewYesterdayAsync() => PeriodicAsync(MarkdownTemplates.DailyId, DateTime.Today.AddDays(-1));
    [RelayCommand]
    public Task NewTomorrowAsync() => PeriodicAsync(MarkdownTemplates.DailyId, DateTime.Today.AddDays(1));
    [RelayCommand]
    public Task NewWeeklyAsync() => PeriodicAsync(MarkdownTemplates.WeeklyId, DateTime.Today);
    [RelayCommand]
    public Task NewMonthlyAsync() => PeriodicAsync(MarkdownTemplates.MonthlyId, DateTime.Today);
    [RelayCommand]
    public Task NewQuarterlyAsync() => PeriodicAsync(MarkdownTemplates.QuarterlyId, DateTime.Today);
    [RelayCommand]
    public Task NewYearlyAsync() => PeriodicAsync(MarkdownTemplates.YearlyId, DateTime.Today);
    private async Task PeriodicAsync(string template, DateTime day)
    {
        if (NoteSecurity.Blocking) return;
        var title = EditorRules.PeriodicTitle(template, day);
        var matches = await NoteArchive.Database.ResolveAsync(title);
        // With hidden details a protected note has no public title, so it is found only once unlocked.
        if (matches.Count == 0 && !NoteArchive.Database.IsUnlocked && await NoteArchive.Database.ProtectionSettingsAsync() is { Configured: true, HideDetails: true })
        {
            if (!await NoteSecurity.EnsureUnlockedAsync()) return;
            matches = await NoteArchive.Database.ResolveAsync(title);
        }

        if (matches.FirstOrDefault()?.Id is { } id)
            await OpenNoteAsync(id);
        else
            await CreateAndOpenAsync(title, MarkdownTemplates.Render(template, title, TemplateText.FromResources(Strings.T)));
    }

    [RelayCommand]
    public Task NewFromTemplateAsync()
        => CreateAndOpenAsync(Strings.T("Untitled"), MarkdownTemplates.Render(SettingsService.Instance.Library.DefaultTemplate, Strings.T("Untitled"), TemplateText.FromResources(Strings.T)));
}
