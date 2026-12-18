using MarkdownMkII.Core.Text;
using MarkdownMkII.Services.Localization;
using Windows.Storage;
using Windows.System;

namespace MarkdownMkII.Services;

public static class LocalFileLauncher
{
    public static void RevealInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var existsFile = File.Exists(path);
        var existsDir = Directory.Exists(path);
        if (!existsFile && !existsDir)
        {
            return;
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = existsDir ? path : "/select,\"" + path + "\"",
            UseShellExecute = true
        });
    }

    /// <summary>Explains why a link or image on another machine was not opened.</summary>
    public static Task ExplainNetworkPathAsync(string target) =>
        ArchiveDialogs.MessageAsync(Strings.T("LocalFileOpenFailed"), Strings.Format(Strings.DefaultMap, "LocalFileNetworkBlocked", target));

    /// <summary>
    /// Opens a file with its default app; every launch from a note or attachment goes through here. A network path is
    /// refused unless the user chose it in a file dialog (<paramref name="chosenInDialog"/>), which has connected to that
    /// machine already.
    /// </summary>
    public static async Task OpenAsync(string path, bool chosenInDialog = false)
    {
        if (!chosenInDialog && LocalPaths.IsNetworkPath(path))
        {
            // Even resolving the file would send the user's credentials to that host.
            await ExplainNetworkPathAsync(path);
            return;
        }

        var file = await StorageFile.GetFileFromPathAsync(path);
        if (!await Launcher.LaunchFileAsync(file))
        {
            await ArchiveDialogs.MessageAsync(Strings.T("LocalFileOpenFailed"),
                Strings.Format(Strings.DefaultMap, "LocalFileLaunchFailed", Path.GetFileName(path)));
        }
    }

    public static async Task EnsureTextFileAndOpenAsync(string path)
    {
        if (!File.Exists(path))
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, string.Empty);
        }

        await OpenAsync(path);
    }
}
