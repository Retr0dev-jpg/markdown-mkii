// The linked ViewModel uses the real parser and MVVM generator. These adapters
// provide paths, diagnostics and localization without loading the Windows UI runtime.
namespace MarkdownMkII.Services
{
    internal static class AppPaths
    {
        public static string SettingsFile { get; } = Path.Combine(Path.GetTempPath(), "mkii-app-tests-" + Guid.NewGuid().ToString("N"), "settings.json");
    }

    internal static class DiagnosticsService
    {
        public static void LogError(string stage, string message, Exception? exception = null) { }
        public static string LogPath { get; } = Path.Combine(Path.GetTempPath(), "mkii-app-tests.log");
    }
}

namespace MarkdownMkII.Services.Localization
{
    internal static class Strings
    {
        public const string DefaultMap = "Resources";
        public static string T(string key) => key;
        public static string Format(string map, string key, params object[] args) => key + ": " + string.Join(", ", args);
    }
}
