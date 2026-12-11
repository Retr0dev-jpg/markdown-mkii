using System.Globalization;
using Microsoft.Windows.Globalization;

namespace MarkdownMkII.Services.Localization;

public static partial class LocalizationService
{
    private const string Stage = "Localization";
    private const string FallbackCultureName = "it-IT";

    public static string StartupLanguage { get; private set; } = string.Empty;

    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo(FallbackCultureName);

    private static IReadOnlyList<(string Tag, string DisplayName)>? supportedLanguages;

    public static IReadOnlyList<(string Tag, string DisplayName)> SupportedLanguages =>
        supportedLanguages ??= SupportedTags.Select(t => (t.Tag, Strings.Get(Strings.DefaultMap, t.Resource))).ToArray();

    public static bool RestartRequired
    {
        get
        {
            IReadOnlyList<string> system;
            try
            {
                system = Windows.System.UserProfile.GlobalizationPreferences.Languages;
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError(Stage, "Windows languages unavailable", ex);
                system = [];
            }

            return ChangesLanguage(StartupLanguage, SettingsService.Instance.Appearance.Language, system);
        }
    }

    public static void Initialize()
    {
        StartupLanguage = SettingsService.Instance.Appearance.Language;
        Culture = ResolveCulture();
    }

    private static CultureInfo ResolveCulture()
    {
        try
        {
            var languages = ApplicationLanguages.Languages;
            if (languages.Count > 0 && !string.IsNullOrWhiteSpace(languages[0]))
            {
                return CultureInfo.GetCultureInfo(languages[0]);
            }
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError(Stage, "Active language could not be determined", ex);
        }

        return CultureInfo.GetCultureInfo(FallbackCultureName);
    }
}
