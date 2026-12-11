using MarkdownMkII.Core.Models;
using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class LanguagePreferenceTests
{
    /// <summary>Settings reset any other stored language to Match system, so the picker must offer exactly these.</summary>
    [Fact]
    public void ThePickerOffersTheLanguagesSettingsKeep()
    {
        Assert.Equal(AppSettingsNormalizer.SupportedLanguages, LocalizationService.SupportedTags.Select(language => language.Tag));
        Assert.Equal(LocalizationService.SupportedTags.Length, LocalizationService.SupportedTags.Select(language => language.Resource).Distinct().Count());
        Assert.All(LocalizationService.SupportedTags, language => Assert.StartsWith("Language", language.Resource, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", new[] { "it-IT" }, "it")]
    [InlineData("", new[] { "en-GB", "it-IT" }, "en-US")]
    [InlineData("", new[] { "de-DE" }, "it")]
    [InlineData("en-US", new[] { "it-IT" }, "en-US")]
    public void MatchSystemResolvesToTheFirstSupportedLanguage(string preference, string[] system, string expected)
        => Assert.Equal(expected, LocalizationService.EffectiveLanguage(preference, system));

    [Theory]
    [InlineData("", "it", new[] { "it-IT" }, false)]
    [InlineData("en-US", "", new[] { "en-GB" }, false)]
    [InlineData("", "en-US", new[] { "it-IT" }, true)]
    [InlineData("it", "", new[] { "en-US" }, true)]
    [InlineData("it", "en-US", new string[0], true)]
    public void RestartIsNeededOnlyWhenTheInterfaceLanguageChanges(string startup, string current, string[] system, bool expected)
        => Assert.Equal(expected, LocalizationService.ChangesLanguage(startup, current, system));
}
