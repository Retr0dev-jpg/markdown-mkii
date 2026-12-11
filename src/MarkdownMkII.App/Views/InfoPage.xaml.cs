using System.Runtime.InteropServices;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace MarkdownMkII.Views;

public sealed partial class InfoPage : Page
{
    private const string Stage = "Info";

    public InfoViewModel ViewModel { get; } = new();

    public InfoPage()
    {
        InitializeComponent();
    }

    private async void OnCopyPath(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string path }) return;
        var data = new DataPackage();
        data.SetText(path);
        try
        {
            try
            {
                Clipboard.SetContent(data);
            }
            catch (COMException)
            {
                // Another program can hold the clipboard for a moment.
                await Task.Delay(150);
                Clipboard.SetContent(data);
            }
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError(Stage, "Path not copied", ex);
            await ShowFailureAsync("ErrorClipboard");
        }
    }

    private async void OnOpenPath(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string path }) return;
        try
        {
            if (!await Windows.System.Launcher.LaunchFolderPathAsync(Path.GetDirectoryName(path)))
                await ShowFailureAsync("ErrorOpenFolder");
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError(Stage, "Folder not opened", ex);
            await ShowFailureAsync("ErrorOpenFolder");
        }
    }

    private static Task ShowFailureAsync(string key)
        => SafeTask.RunAsync(Stage, () => ArchiveDialogs.MessageAsync(Strings.T("ArchiveActionFailed"), Strings.T(key)));
}
