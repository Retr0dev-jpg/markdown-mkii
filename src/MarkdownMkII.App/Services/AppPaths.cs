using System.Runtime.InteropServices;
using Windows.Storage;

namespace MarkdownMkII.Services;

public static class AppPaths
{
    // Resolved once: the archive, drafts, Windows Hello file, caches and log must always share one folder.
    private static readonly Lazy<string> root = new(ResolveRoot);

    public static string Root => root.Value;

    public static string SettingsFile => Path.Combine(Root, "settings.json");

    public static string LogFile => Path.Combine(Root, "diagnostics.log");

    private static string ResolveRoot()
    {
#if DEBUG
        // Keep manual UI verification separate from the user's notes and settings.
        var developmentRoot = Environment.GetEnvironmentVariable("MARKDOWN_MKII_DATA_DIR");
        // MSIX F5 activation does not propagate launchSettings environment variables.
        // A local, ignored marker also supports isolated debugger verification.
        if (string.IsNullOrWhiteSpace(developmentRoot))
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (!File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx"))) continue;
                var marker = Path.Combine(directory.FullName, ".artifacts", "debug-data-root.txt");
                if (File.Exists(marker)) developmentRoot = File.ReadAllText(marker).Trim();
                break;
            }
        if (!string.IsNullOrWhiteSpace(developmentRoot) && Path.IsPathFullyQualified(developmentRoot))
            return developmentRoot;
#endif
        try
        {
            return ApplicationData.Current.LocalFolder.Path;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            // Unpackaged builds (installer, portable) have no package identity. Not logged: the log lives here.
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Markdown MkII");
        }
    }
}
