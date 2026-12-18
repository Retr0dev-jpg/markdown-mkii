using System.Text;
using System.Diagnostics;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.Storage;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace MarkdownMkII.Services;

public static class NoteSecurity
{
    private static MainWindow? window;
    private static FrameworkElement? root;
    private static Microsoft.UI.Dispatching.DispatcherQueueTimer? idleTimer;
    private static Interop.SecuritySessionMonitor? monitor;
    private static long lastInput = Stopwatch.GetTimestamp();
    private static long epoch;
    private static bool monitorAvailable;
    private static Task<bool>? unlocking;
    private static Task? locking;
    private static CancellationTokenSource operations = new();
    public static CancellationToken OperationsToken => operations.Token;
    private static int idleMinutes = IdleLock.DefaultMinutes;
    public static bool Blocking { get; private set; }
    public static event EventHandler? Clearing;
    public static event EventHandler? Changed;
    private static nint Handle => WinRT.Interop.WindowNative.GetWindowHandle(window!);

    internal static void Initialize(MainWindow owner, FrameworkElement surface)
    {
        window = owner;
        root = surface;
        root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, _) => Touch()), true);
        root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => Touch()), true);
        root.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler((_, _) => Touch()), true);
        root.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, _) => Touch()), true);
        idleTimer = owner.DispatcherQueue.CreateTimer();
        idleTimer.Interval = TimeSpan.FromSeconds(1);
        idleTimer.Tick += (_, _) =>
        {
            // Dialog input bypasses the main tree; file pickers are separate windows and pause the clock.
            if (idlePauses > 0 || Interop.UserActivity.HadRecentInput(Handle, TimeSpan.FromSeconds(2))) Touch();
            if (NoteArchive.Database.IsUnlocked && Stopwatch.GetElapsedTime(lastInput) >= TimeSpan.FromMinutes(idleMinutes)) _ = LockAsync();
        };
        idleTimer.Start();
        try { monitor = new(Handle, () => _ = LockAsync()); monitorAvailable = true; }
        catch (Exception ex)
        {
            monitorAvailable = false;
            DiagnosticsService.LogError("Security", "Windows session monitoring is unavailable", ex);
        }
        NoteArchive.Database.ProtectionChanged += OnProtectionChanged;
    }

    private static void OnProtectionChanged(object? sender, EventArgs e)
    {
        if (window is not { IsClosed: false } owner) return;
        owner.DispatcherQueue.TryEnqueue(() =>
        {
            if (owner.IsClosed) return;
            if (NoteArchive.Database.IsUnlocked && operations.IsCancellationRequested) operations = new();
            NoteArchive.NotifyChanged();
            Changed?.Invoke(null, EventArgs.Empty);
        });
    }

    internal static void Dispose()
    {
        NoteArchive.Database.ProtectionChanged -= OnProtectionChanged;
        epoch++;
        operations.Cancel();
        idleTimer?.Stop();
        monitor?.Dispose();
    }
    public static void Touch() => lastInput = Stopwatch.GetTimestamp();

    private static int idlePauses;

    /// <summary>Suspends the idle lock while a system file picker (a separate window) is open.</summary>
    public static IDisposable PauseIdle()
    {
        Interlocked.Increment(ref idlePauses);
        return new IdlePause();
    }

    private sealed class IdlePause : IDisposable
    {
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 1) return;
            Interlocked.Decrement(ref idlePauses);
            Touch();
        }
    }
    private static int reportedIdleMinutes = IdleLock.DefaultMinutes;

    public static async Task RefreshSettingsAsync(bool notify = false)
    {
        int stored;
        try { stored = (await NoteArchive.Database.ProtectionSettingsAsync()).IdleMinutes; }
        catch (Exception ex) when (ex is OverflowException or InvalidCastException or FormatException)
        {
            DiagnosticsService.LogError("Security", "Idle interval in the archive is unreadable; using the default", ex);
            stored = IdleLock.DefaultMinutes;
        }
        idleMinutes = IdleLock.Effective(stored);
        if (idleMinutes != stored && reportedIdleMinutes != stored)
        {
            reportedIdleMinutes = stored;
            DiagnosticsService.LogError("Security", "Unsupported idle interval in the archive; using the default");
        }
        if (notify) Changed?.Invoke(null, EventArgs.Empty);
    }
    public static Task<bool> EnsureUnlockedAsync()
    {
        if (unlocking is not null) return unlocking;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        unlocking = completion.Task;
        _ = CompleteUnlockAsync(completion);
        return completion.Task;
    }
    private static async Task CompleteUnlockAsync(TaskCompletionSource<bool> completion)
    {
        try
        {
            if (NoteArchive.Database.IsUnlocked && !Blocking)
            {
                await window!.Editor.RestoreProtectedDraftAsync();
                completion.SetResult(NoteArchive.Database.IsUnlocked && !window.Editor.HasProtectedDraft && !Blocking);
            }
            else completion.SetResult(await UnlockCoreAsync());
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Security", "Unlock failed", ex);
            completion.SetResult(false);
        }
        finally { unlocking = null; }
    }
    private static readonly PasswordThrottle passwordChecks = new();

    private static async Task<bool> UnlockCoreAsync()
    {
        var generation = epoch;
        try
        {
            if (locking is not null) await locking;
            if (Blocking) return false;
            if (!monitorAvailable) { await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.T("SecurityMonitoringFailed")); return false; }
            var settings = await NoteArchive.Database.ProtectionSettingsAsync();
            if (!settings.Configured) return await ConfigureAsync();
            var password = new PasswordBox { PlaceholderText = Strings.T("SecurityPassword"), MinWidth = 300 };
            var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(password);
            content.Children.Add(error);
            var dialog = Dialog("SecurityUnlock", content, "SecurityUnlock");
            dialog.DefaultButton = ContentDialogButton.Primary;
            if (await WindowsHelloProtection.IsEnabledAsync()) dialog.SecondaryButtonText = Strings.T("SecurityHello");
            var result = false;
            async Task TryUnlock(ContentDialogButtonClickEventArgs args, bool hello)
            {
                var deferral = args.GetDeferral();
                args.Cancel = true;
                dialog.IsPrimaryButtonEnabled = false;
                dialog.IsSecondaryButtonEnabled = false;
                try
                {
                    if (hello)
                    {
                        await WindowsHelloProtection.UnlockAsync(Handle);
                        passwordChecks.Record(accepted: true);
                    }
                    else if (!await passwordChecks.CheckAsync(() => NoteArchive.Database.TryUnlockAsync(password.Password)))
                    { error.Text = Strings.T("SecurityUnlockFailed"); return; }
                    if (generation != epoch) { await NoteArchive.Database.LockAsync(); return; }
                    result = true;
                    Touch();
                    await RefreshSettingsAsync();
                    args.Cancel = false;
                }
                catch (Exception ex)
                {
                    // A wrong password returns false above; an exception is an error and must not read as one.
                    DiagnosticsService.LogError("Security", hello ? "Windows Hello unlock failed" : "Password unlock failed", ex);
                    error.Text = Strings.T(hello ? "SecurityHelloFailed" : "SecurityActionFailed");
                }
                finally
                {
                    password.Password = "";
                    dialog.IsPrimaryButtonEnabled = true;
                    dialog.IsSecondaryButtonEnabled = true;
                    deferral.Complete();
                }
            }
            dialog.PrimaryButtonClick += async (_, args) => await TryUnlock(args, false);
            dialog.SecondaryButtonClick += async (_, args) => await TryUnlock(args, true);
            dialog.Opened += (_, _) => password.Focus(FocusState.Programmatic);
            try { await ArchiveDialogs.ShowAsync(dialog); }
            finally { password.Password = ""; }
            return result && await FinishUnlockAsync(generation);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Security", "Unlock failed", ex);
            if (window is not null) window.Editor.SaveError = Strings.T("SecurityActionFailed");
            return false;
        }
    }

    // Every path that opens a session (unlock, recovery, renewal) ends here: the integrity review, the
    // pending draft and the damaged-notes warning.
    private static async Task<bool> FinishUnlockAsync(long generation)
    {
        if (generation != epoch || !await ReviewIntegrityAsync()) return false;
        await window!.Editor.RestoreProtectedDraftAsync();
        if (generation == epoch && NoteArchive.Database.DamagedNoteIds.Count is > 0 and var damaged)
            await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.Format(Strings.DefaultMap, "SecurityDamagedNotes", damaged));
        return generation == epoch && !window.Editor.HasProtectedDraft;
    }

    /// <summary>
    /// Shown when the unlock found protected records changed outside the app: the user accepts the
    /// archive as it is now or locks it again, for example to restore a backup.
    /// </summary>
    private static async Task<bool> ReviewIntegrityAsync()
    {
        if (NoteArchive.Database.IntegrityReport is not { } report) return true;
        var parts = new List<string>();
        if (report.Unverifiable) parts.Add(Strings.T("SecurityIntegrityUnverifiable"));
        if (report.RolledBack) parts.Add(Strings.T("SecurityIntegrityRolledBack"));
        if (report.NoteIds.Count > 0)
        {
            var titles = new List<string>();
            foreach (var id in report.NoteIds.Take(10))
            {
                var title = (await NoteArchive.Database.SummaryAsync(id))?.Title;
                titles.Add("• " + (string.IsNullOrWhiteSpace(title) ? Strings.T("SecurityIntegrityMissingNote") : title));
            }
            if (report.NoteIds.Count > 10) titles.Add(Strings.Format(Strings.DefaultMap, "SecurityIntegrityMore", report.NoteIds.Count - 10));
            parts.Add(Strings.T("SecurityIntegrityChanged") + "\n" + string.Join("\n", titles));
        }
        parts.Add(Strings.T("SecurityIntegrityAdvice"));
        var dialog = Dialog("SecurityIntegrityTitle",
            new TextBlock { Text = string.Join("\n\n", parts), TextWrapping = TextWrapping.Wrap, MaxWidth = 480 }, "SecurityIntegrityAccept");
        dialog.CloseButtonText = Strings.T("SecurityIntegrityLock");
        dialog.DefaultButton = ContentDialogButton.Close;
        if (await ArchiveDialogs.ShowAsync(dialog) == ContentDialogResult.Primary)
        {
            try
            {
                await NoteArchive.Database.AcceptIntegrityAsync();
                return true;
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("Security", "Accepting the archive state failed", ex);
                await FailureAsync();
            }
        }
        await LockAsync();
        return false;
    }

    public static async Task<bool> EnsureNoteAccessAsync(string id)
    {
        if (Blocking) return false;
        try
        {
            var summary = await NoteArchive.Database.SummaryAsync(id);
            return summary is not null && (!summary.IsProtected || await EnsureUnlockedAsync());
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Security", "Note access check failed", ex);
            if (window is not null) window.Editor.SaveError = Strings.T("ArchiveOpenFailed");
            return false;
        }
    }

    public static async Task<bool> ConfigureAsync()
    {
        if (!monitorAvailable) { await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.T("SecurityMonitoringFailed")); return false; }
        var generation = epoch;
        var result = await CredentialsAsync("SecurityConfigure", current: false, recovery: false);
        if (result is null) return false;
        try
        {
            var prepared = await NoteArchive.Database.PrepareCredentialsAsync(CredentialChange.Configure, "", result.Value.New);
            if (prepared is null) return false;
            if (!await ShowRecoveryCodeAsync(prepared, generation)) return false;
            // Setup opens a session too: on a file this device sealed before, protected writes wait for this review.
            return generation == epoch && await ReviewIntegrityAsync();
        }
        catch (Exception ex) { await FailureAsync("Protection setup failed", ex); return false; }
    }

    public static async Task ChangePasswordAsync()
    {
        var changed = await CredentialsAsync("SecurityChangePassword", current: true, recovery: false,
            authenticate: (oldPassword, password) => NoteArchive.Database.TryChangePasswordAsync(oldPassword, password));
        if (changed is not null) await RetireHelloAsync();
    }

    // Credential changes rotate the master key, so an existing Windows Hello wrapper can no longer open the archive.
    private static async Task RetireHelloAsync()
    {
        try
        {
            // The enrollment is removed even when its key is unreadable: it wraps the previous master key.
            if (!await WindowsHelloProtection.IsEnrolledAsync()) return;
            await WindowsHelloProtection.DisableAsync();
        }
        catch (Exception ex) { DiagnosticsService.LogError("Security", "Windows Hello could not be turned off", ex); }
        Changed?.Invoke(null, EventArgs.Empty);
        await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.T("SecurityHelloRetired"));
    }

    public static async Task RecoverAsync()
    {
        // Recovery opens a session, so it needs the same Windows lock monitoring as an unlock.
        if (!monitorAvailable) { await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.T("SecurityMonitoringFailed")); return; }
        var generation = epoch;
        PreparedCredentials? prepared = null;
        var values = await CredentialsAsync("SecurityRecover", current: false, recovery: true, authenticate: async (code, password) =>
        {
            prepared = await NoteArchive.Database.PrepareCredentialsAsync(CredentialChange.Recover, code, password);
            return prepared is not null;
        });
        if (values is null) { if (prepared is not null) await NoteArchive.Database.CancelCredentialsAsync(prepared); return; }
        try
        {
            if (prepared is null) { await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.T("SecurityUnlockFailed")); return; }
            if (!await ShowRecoveryCodeAsync(prepared, generation)) return;
            await RetireHelloAsync();
            await FinishUnlockAsync(generation);
        }
        catch (Exception ex) { await FailureAsync("Recovery failed", ex); }
    }

    public static async Task RenewRecoveryAsync()
    {
        // The commit opens a new session, so renewal starts from an unlocked, reviewed archive.
        if (!await EnsureUnlockedAsync()) return;
        PreparedCredentials? prepared = null;
        var generation = epoch;
        var password = await PasswordAsync("SecurityRenewRecovery", async value =>
        {
            prepared = await NoteArchive.Database.PrepareCredentialsAsync(CredentialChange.RenewRecovery, value);
            return prepared is not null;
        });
        if (password is null) { if (prepared is not null) await NoteArchive.Database.CancelCredentialsAsync(prepared); return; }
        try
        {
            if (prepared is null) { await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.T("SecurityUnlockFailed")); return; }
            if (!await ShowRecoveryCodeAsync(prepared, generation)) return;
            await RetireHelloAsync();
            await FinishUnlockAsync(generation);
        }
        catch (Exception ex) { await FailureAsync("Recovery code renewal failed", ex); }
    }

    public static async Task ToggleHelloAsync()
    {
        if (await WindowsHelloProtection.IsEnabledAsync())
        {
            if (await EnsureUnlockedAsync()) await WindowsHelloProtection.DisableAsync();
        }
        else
        {
            await PasswordAsync("SecurityEnableHello", value => WindowsHelloProtection.EnableAsync(value, Handle));
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static async Task ProtectNoteAsync(string id, bool remove = false)
    {
        if (Blocking) return;
        // Read before the first await: a lock that starts later, even while the editor flushes the note, wins.
        var generation = epoch;
        if (!await EnsureUnlockedAsync()) return;
        if (remove && !await ConfirmPlaintextAsync(removing: true)) return;
        if (window!.Editor.CurrentNote?.NoteId == id)
        {
            await window.Editor.CloseForProtectionChangeAsync();
            if (window.Editor.CurrentNote is not null) return;
        }
        if (Blocking || generation != epoch) return;
        Blocking = true;
        try
        {
            await ClearAttachmentCacheAsync();
            if (remove) await NoteArchive.Database.UnprotectAsync(id);
            else await NoteArchive.Database.ProtectAsync(id);
        }
        catch (Exception ex) { await FailureAsync("Protection change failed", ex); return; }
        finally
        {
            // A lock that started during the conversion owns Blocking until it completes.
            if (generation == epoch) Blocking = false;
            NoteArchive.NotifyChanged();
        }
        if (generation == epoch) await window.Editor.OpenNoteAsync(id);
    }

    public static Task LockAsync()
    {
        if (locking is not null) return locking;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        locking = completion.Task;
        _ = CompleteLockAsync(completion);
        return completion.Task;
    }
    private static async Task CompleteLockAsync(TaskCompletionSource completion)
    {
        try { await LockCoreAsync(); completion.SetResult(); }
        catch (Exception ex) { completion.SetException(ex); }
        finally { locking = null; }
    }
    // Locking must always complete: keys are wiped even if sealing fails, and the UI is released as soon
    // as no key remains in memory. A tab that could not be sealed is held by the view model outside the
    // editor, unsaved, until the next unlock.
    private static async Task LockCoreAsync()
    {
        epoch++;
        Blocking = true;
        operations.Cancel();
        var sealFailed = false;
        try
        {
            CloseDialogs();
            Clearing?.Invoke(null, EventArgs.Empty);
        }
        catch (Exception ex) { DiagnosticsService.LogError("Security", "Clearing the interface on lock failed", ex); }
        // Clipboard access needs the UI thread, which this part still runs on.
        Interop.ProtectedClipboard.ClearIfProtected();

        try { await window!.Editor.SealAndCloseProtectedAsync(); }
        catch (Exception ex)
        {
            sealFailed = true;
            DiagnosticsService.LogError("Security", "Sealing the protected draft failed", ex);
        }

        // Formula, diagram and label caches are keyed by note text, protected notes included.
        Preview.PreviewCaches.Clear();
        try { await ClearAttachmentCacheAsync(); }
        catch (Exception ex) { DiagnosticsService.LogError("Security", "Attachment cache not cleared", ex); }

        try { await NoteArchive.Database.LockAsync(); }
        catch (Exception ex) { DiagnosticsService.LogError("Security", "Locking the notes failed", ex); }
        finally
        {
            Blocking = NoteArchive.Database.IsUnlocked;
            if (!Blocking) operations = new();
            if (sealFailed) window!.Editor.SaveError = Strings.T("SecurityPendingSave");
            NoteArchive.NotifyChanged();
            Changed?.Invoke(null, EventArgs.Empty);
        }
        if (!Blocking) _ = Task.Run(Interop.ProcessHardening.ReleaseFreedMemory);
    }

    public static async Task<bool> AuthorizeExportAsync(IEnumerable<string> ids)
    {
        if (Blocking) return false;
        IReadOnlyList<NoteSummary> notes;
        try { notes = await NoteArchive.Database.SummariesAsync(ids); }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Security", "Export check failed", ex);
            if (window is not null) window.Editor.SaveError = Strings.T("ArchiveOpenFailed");
            return false;
        }
        // One query and at most one unlock for the whole selection; notes deleted meanwhile are skipped.
        if (notes.Count == 0) return false;
        var protectedContent = notes.Any(note => note.IsProtected);
        if (protectedContent && !await EnsureUnlockedAsync()) return false;
        protectedContent = protectedContent || await NoteArchive.Database.HasProtectedContentAsync(notes.Select(n => n.Id).ToList());
        return !protectedContent || await ConfirmPlaintextAsync();
    }

    private static (string? NoteId, long Session) copyConsent;

    /// <summary>Asks once per protected note and unlock session before its text goes to the clipboard.</summary>
    public static async Task<bool> ConfirmCopyAsync(NoteEditorViewModel? tab)
    {
        if (tab?.Metadata?.IsProtected != true || tab.NoteId is not { } id) return true;
        if (Blocking || !NoteArchive.Database.IsUnlocked) return false;
        var session = NoteArchive.Database.SessionVersion;
        if (copyConsent == (id, session)) return true;
        if (!await ConfirmPlaintextAsync()) return false;
        copyConsent = (id, session);
        return true;
    }

    public static async Task<bool> ConfirmPlaintextAsync(bool removing = false) => await ArchiveDialogs.ShowAsync(Dialog(removing ? "SecurityUnprotect" : "SecurityPlaintextTitle",
        new TextBlock { Text = Strings.T(removing ? "SecurityUnprotectBody" : "SecurityPlaintextBody"), TextWrapping = TextWrapping.Wrap, MaxWidth = 460 }, removing ? "SecurityUnprotect" : "SecurityContinue")) == ContentDialogResult.Primary;

    public static async Task ApplySettingsAsync(bool hidden, int minutes)
    {
        if (!await EnsureUnlockedAsync()) return;
        await ClearAttachmentCacheAsync();
        await NoteArchive.Database.SetProtectionSettingsAsync(hidden, minutes);
        idleMinutes = minutes;
        NoteArchive.NotifyChanged();
    }

    public static async Task RetryMaintenanceAsync()
    {
        await ClearAttachmentCacheAsync();
        await NoteArchive.Database.CompleteProtectionMaintenanceAsync();
        NoteArchive.NotifyChanged();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Deletes the attachment copies opened in other programs. A copy still open there (a PDF in a viewer)
    /// is logged and deleted at the next clear, so it never makes the caller fail.
    /// </summary>
    internal static async Task ClearAttachmentCacheAsync()
    {
        await ArchiveAssets.CacheGate.WaitAsync();
        try { await Task.Run(() => FileCleanup.DeleteContents(Path.GetFullPath(Path.Combine(AppPaths.Root, "attachment-cache")))); }
        finally { ArchiveAssets.CacheGate.Release(); }
    }

    private static ContentDialog Dialog(string title, object content, string primary) => new()
    {
        Title = Strings.T(title), Content = content, XamlRoot = root!.XamlRoot,
        RequestedTheme = root.ActualTheme, PrimaryButtonText = Strings.T(primary), CloseButtonText = Strings.T("Cancel")
    };
    private static Task FailureAsync() => ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.T("SecurityActionFailed"));
    private static Task FailureAsync(string message, Exception exception)
    {
        DiagnosticsService.LogError("Security", message, exception);
        return FailureAsync();
    }
    private static async Task<bool> ShowRecoveryCodeAsync(PreparedCredentials prepared, long generation)
    {
        var panel = new StackPanel { Spacing = 12, MaxWidth = 480 };
        panel.Children.Add(new TextBlock { Text = Strings.T("RecoveryDownloadDescription"), TextWrapping = TextWrapping.Wrap });
        var value = new TextBox { Text = prepared.RecoveryCode, IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
        // A copied code stays out of clipboard history and the cloud clipboard, and is cleared on lock.
        value.CopyingToClipboard += (_, e) =>
        {
            if (value.SelectedText is not { Length: > 0 } selected) return;
            e.Handled = true;
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(selected);
            Interop.ProtectedClipboard.SetContent(package, isProtected: true);
        };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(value); panel.Children.Add(error);
        var dialog = Dialog("SecurityRecoveryCode", panel, "SecurityCodeSaved");
        dialog.SecondaryButtonText = Strings.T("RecoveryDownload");
        dialog.IsPrimaryButtonEnabled = false;
        var committed = false;
        var commitStarted = false;
        var closed = false;
        var downloaded = false;
        // Files holding this code; removed if the dialog ends before activation was even attempted.
        var written = new List<string>();
        dialog.SecondaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral(); args.Cancel = true;
            dialog.IsSecondaryButtonEnabled = false;
            try
            {
                var file = await FilePickerService.SaveRecoveryAsync(RecoveryDocument.FileName(prepared));
                if (file is null || generation != epoch) return;
                await RecoveryDocument.WriteAsync(file.Path, prepared, OperationsToken);
                if (closed || generation != epoch) { FileCleanup.Delete([file.Path]); return; }
                if (!written.Contains(file.Path, StringComparer.OrdinalIgnoreCase)) written.Add(file.Path);
                downloaded = true; error.Text = Strings.T("RecoveryDownloaded");
                dialog.IsPrimaryButtonEnabled = true;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("Security", "Recovery file not saved", ex);
                error.Text = Strings.T("RecoveryDownloadFailed");
            }
            finally { dialog.IsSecondaryButtonEnabled = true; deferral.Complete(); }
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral(); args.Cancel = true;
            dialog.IsPrimaryButtonEnabled = dialog.IsSecondaryButtonEnabled = false;
            try
            {
                if (!downloaded || generation != epoch) return;
                // From here the code may become active even if the commit reports a failure, so its files are kept.
                commitStarted = true;
                await NoteArchive.Database.CommitCredentialsAsync(prepared);
                committed = true; Touch(); args.Cancel = false;
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("Security", "Credential change not committed", ex);
                error.Text = Strings.T("SecurityActionFailed");
            }
            finally
            {
                dialog.IsPrimaryButtonEnabled = downloaded && generation == epoch;
                dialog.IsSecondaryButtonEnabled = true; deferral.Complete();
            }
        };
        List<string> left = [];
        try { if (generation == epoch) await ArchiveDialogs.ShowAsync(dialog); return committed; }
        finally
        {
            closed = true;
            value.Text = "";
            if (!commitStarted) left = FileCleanup.Delete(written);
            await NoteArchive.Database.CancelCredentialsAsync(prepared);
            if (left.Count > 0)
                await ArchiveDialogs.MessageAsync(Strings.T("SecurityTitle"), Strings.Format(Strings.DefaultMap, "RecoveryFileNotRemoved", string.Join("\n", left)));
        }
    }
    private static async Task<string?> PasswordAsync(string title, Func<string, Task<bool>>? authenticate = null)
    {
        var box = new PasswordBox { PlaceholderText = Strings.T("SecurityPassword"), MinWidth = 300 };
        var panel = new StackPanel { Spacing = 12 };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(box); panel.Children.Add(error);
        var dialog = Dialog(title, panel, "SecurityContinue");
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (authenticate is null) return;
            var deferral = args.GetDeferral(); args.Cancel = true; dialog.IsPrimaryButtonEnabled = false;
            try { if (await passwordChecks.CheckAsync(() => authenticate(box.Password))) args.Cancel = false; else error.Text = Strings.T("SecurityUnlockFailed"); }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("Security", "Password check failed", ex);
                error.Text = Strings.T("SecurityActionFailed");
            }
            finally { dialog.IsPrimaryButtonEnabled = true; deferral.Complete(); }
        };
        dialog.Opened += (_, _) => box.Focus(FocusState.Programmatic);
        try { return await ArchiveDialogs.ShowAsync(dialog) == ContentDialogResult.Primary ? box.Password : null; }
        finally { box.Password = ""; }
    }
    private static async Task<(string Current, string New)?> CredentialsAsync(string title, bool current, bool recovery, Func<string, string, Task<bool>>? authenticate = null)
    {
        var panel = new StackPanel { Spacing = 12, MinWidth = 320, MaxWidth = 480 };
        var old = new PasswordBox { PlaceholderText = Strings.T("SecurityCurrentPassword") };
        var code = new PasswordBox { PlaceholderText = Strings.T("SecurityRecoveryCode") };
        var password = new PasswordBox { PlaceholderText = Strings.T("SecurityNewPassword") };
        var confirm = new PasswordBox { PlaceholderText = Strings.T("SecurityConfirmPassword") };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        if (current) panel.Children.Add(old);
        if (recovery) panel.Children.Add(code);
        panel.Children.Add(password); panel.Children.Add(confirm); panel.Children.Add(error);
        var dialog = Dialog(title, panel, "SecurityContinue");
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            if (!PasswordPolicy.IsAcceptable(password.Password) || password.Password != confirm.Password)
            { e.Cancel = true; error.Text = Strings.T("SecurityPasswordRules"); return; }
            if (authenticate is null) return;
            var deferral = e.GetDeferral(); e.Cancel = true; dialog.IsPrimaryButtonEnabled = false;
            try
            {
                if (await passwordChecks.CheckAsync(() => authenticate(recovery ? code.Password : old.Password, password.Password))) e.Cancel = false;
                else error.Text = Strings.T("SecurityUnlockFailed");
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("Security", "Credential check failed", ex);
                error.Text = Strings.T("SecurityActionFailed");
            }
            finally { dialog.IsPrimaryButtonEnabled = true; deferral.Complete(); }
        };
        try
        {
            return await ArchiveDialogs.ShowAsync(dialog) == ContentDialogResult.Primary ? (recovery ? code.Password : old.Password, password.Password) : null;
        }
        finally { old.Password = ""; code.Password = ""; password.Password = ""; confirm.Password = ""; }
    }

    private static void CloseDialogs()
    {
        if (root?.XamlRoot is not { } xamlRoot) return;
        void Hide(DependencyObject value)
        {
            if (value is ContentDialog dialog) { dialog.Hide(); return; }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(value); i++) Hide(VisualTreeHelper.GetChild(value, i));
        }
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
        { if (popup.Child is not null) Hide(popup.Child); popup.IsOpen = false; }
    }
}
