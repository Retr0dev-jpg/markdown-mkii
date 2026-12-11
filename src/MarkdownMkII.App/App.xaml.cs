using MarkdownMkII.Core.Services;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.Globalization;

namespace MarkdownMkII;

public partial class App : Application
{
    private MainWindow? window;
    private Microsoft.UI.Dispatching.DispatcherQueue? dispatcher;

    public static Window? MainWindow { get; private set; }

    public App()
    {
        Services.Interop.ProcessHardening.ExcludeHeapFromCrashReports();
        ApplyLanguageOverride();
        InitializeComponent();
        LocalizationService.Initialize();

        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private static void ApplyLanguageOverride()
    {
        try
        {
            ApplicationLanguages.PrimaryLanguageOverride = LocalizationService.EffectiveLanguage(
                SettingsService.Instance.Appearance.Language, Windows.System.UserProfile.GlobalizationPreferences.Languages);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("App", "Interface language not applied", ex);
        }
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var current = AppInstance.GetCurrent();
        var main = AppInstance.FindOrRegisterForKey("MarkdownMkII");
        if (!main.IsCurrent)
        {
            try
            {
                await main.RedirectActivationToAsync(current.GetActivatedEventArgs());
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("App", "Activation redirect failed", ex);
            }

            Environment.Exit(0);
            return;
        }

        // Activated is raised on a background thread, possibly while the window below is still being built.
        dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        main.Activated += OnRedirectedActivation;
        window = new MainWindow();
        MainWindow = window;
        window.Activate();
        window.ShowEmptyWorkspace();
        _ = HandleActivationAsync(current.GetActivatedEventArgs());
        _ = SafeTask.RunAsync("Updates", AppUpdates.CheckAtStartupAsync);
    }

    private void OnRedirectedActivation(object? sender, AppActivationArguments e)
        => dispatcher?.TryEnqueue(() => _ = HandleActivationAsync(e));

    private static async Task HandleActivationAsync(AppActivationArguments activated)
    {
        try
        {
            if (activated.Kind != ExtendedActivationKind.File ||
                activated.Data is not Windows.ApplicationModel.Activation.IFileActivatedEventArgs fileArgs ||
                App.MainWindow is not MainWindow main)
            {
                App.MainWindow?.Activate();
                return;
            }

            var paths = fileArgs.Files.OfType<Windows.Storage.StorageFile>().Select(f => f.Path).ToArray();
            // A cold start delivers the file before the window content has loaded. Explorer can also hand
            // over files while a dialog is open; they wait for it, since only one dialog can be shown at a time.
            await main.ContentLoaded;
            await ArchiveDialogs.DialogsClosedAsync();
            if (main.IsClosed) return;
            if (paths is [var single] && DocumentStore.IsMarkdown(single)) await main.Editor.OpenLocalFileAsync(single);
            else await ArchiveDialogs.ImportAsync(paths);
            main.Activate();
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("App", "Opening files in the running instance failed", ex);
        }
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // e.Message repeats the exception message, which the log redacts when protection is configured.
        DiagnosticsService.LogError("App.UnhandledException", "Unhandled UI exception", e.Exception);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        DiagnosticsService.LogError(
            "AppDomain.UnhandledException",
            e.IsTerminating ? "Fatal exception on a background thread" : "Exception on a background thread",
            e.ExceptionObject as Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        DiagnosticsService.LogError("TaskScheduler.UnobservedTaskException", "Unobserved task exception", e.Exception);
        e.SetObserved();
    }
}
