using MarkdownMkII.Core.Models;

namespace MarkdownMkII.Services.Localization;

public static partial class LocalizationService
{
    private const string DefaultLanguage = "it";

    /// <summary>The languages a stored preference may hold, as the settings normalizer keeps them, with the key of each name.</summary>
    internal static readonly (string Tag, string Resource)[] SupportedTags =
        [.. AppSettingsNormalizer.SupportedLanguages.Select(tag => (tag, NameKey(tag)))];

    // A language added without a name shows its tag instead of failing at startup; LanguagePreferenceTests flags it.
    private static string NameKey(string tag) => tag switch
    {
        "" => "LanguageSystemDefault",
        "it" => "LanguageItalian",
        "en-US" => "LanguageEnglish",
        _ => tag
    };

    /// <summary>
    /// The interface language to apply for a stored preference. "Follow Windows" is resolved here from the
    /// Windows language list: clearing the persisted override does not reliably drop a language chosen
    /// in an earlier session, so an explicit supported tag is always applied.
    /// </summary>
    public static string EffectiveLanguage(string preference, IEnumerable<string> systemLanguages)
    {
        if (preference.Length != 0) return preference;
        foreach (var language in systemLanguages)
        {
            var primary = language.Split('-')[0];
            foreach (var (tag, _) in SupportedTags)
                if (tag.Length != 0 && string.Equals(tag.Split('-')[0], primary, StringComparison.OrdinalIgnoreCase))
                    return tag;
        }
        return DefaultLanguage;
    }

    /// <summary>Whether changing the preference changes the interface language: "Follow Windows" and the system's own language are the same.</summary>
    public static bool ChangesLanguage(string startup, string current, IEnumerable<string> systemLanguages)
    {
        var system = systemLanguages.ToArray();
        return !string.Equals(EffectiveLanguage(startup, system), EffectiveLanguage(current, system), StringComparison.OrdinalIgnoreCase);
    }
}
