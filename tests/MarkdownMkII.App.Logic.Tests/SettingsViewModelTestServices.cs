// Stand-ins for the services the linked SettingsViewModel reaches outside the settings themselves.
namespace MarkdownMkII.Services
{
    internal static class LocalFileLauncher
    {
        public static Task EnsureTextFileAndOpenAsync(string path) => Task.CompletedTask;
    }
}

namespace MarkdownMkII.Services.Localization
{
    // The real class is partial: LocalizationService.Languages.cs is linked too, and adds the language rules.
    public static partial class LocalizationService
    {
        public static IReadOnlyList<(string Tag, string DisplayName)> SupportedLanguages { get; } = [("it-IT", "Italiano"), ("en-US", "English")];
        public static bool RestartRequired => false;
    }
}
