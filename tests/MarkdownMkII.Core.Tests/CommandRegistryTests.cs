using System.Text.RegularExpressions;
using System.Xml.Linq;
using MarkdownMkII.Core.Editor;

namespace MarkdownMkII.Core.Tests;

public sealed class CommandRegistryTests
{
    [Theory]
    [InlineData("Ctrl+Shift+P", true)]
    [InlineData("Ctrl+Alt+E", false)]
    [InlineData("Ctrl+C", false)]
    [InlineData("Ctrl+Tab", false)]
    [InlineData("Alt+F4", false)]
    [InlineData("Ctrl+Left", false)]
    [InlineData("Shift+A", false)]
    [InlineData("F5", true)]
    [InlineData("Alt+Space", false)]
    [InlineData("Ctrl+Space", true)]
    [InlineData("Ctrl+Shift+Tab", false)]
    [InlineData("Esc", false)]
    [InlineData("Ctrl+Shift+C", true)]
    [InlineData("Ctrl+Backspace", false)]
    [InlineData("Ctrl+Shift+End", false)]
    [InlineData("Alt+F5", true)]
    [InlineData("Shift+F5", true)]
    [InlineData("A", false)]
    [InlineData("Alt+A", true)]
    public void GesturesRespectTextEditingAndSystemKeys(string text, bool allowed)
    {
        Assert.True(CommandGesture.TryParse(text, out var gesture)); Assert.Equal(allowed, gesture.CanAssign);
        Assert.True(CommandGesture.TryParse(gesture.ToString(), out var roundtrip)); Assert.Equal(gesture, roundtrip);
    }

    [Fact]
    public void SearchUsesAccentsSynonymsAndAvailabilityAndDeduplicatesHome()
    {
        CommandSearchEntry[] commands = [new("bold", "Grassetto", "Formato", "forte bold", true), new("open", "Apri nota", "Note", "cerca", true), new("hidden", "Privato", "Note", "", false)];
        Assert.Equal(new[] { "bold" }, CommandSearch.Find(commands, "fòrte", [], []));
        Assert.Equal(new[] { "open", "bold" }, CommandSearch.Find(commands, "", ["open", "hidden"], ["open", "bold"]));
    }

    [Fact]
    public void RecentCommandsThatAreUnavailableDoNotTakeRecentSlots()
    {
        CommandSearchEntry[] commands = [.. new[] { "a1", "a2", "a3", "f1" }.Select(id => new CommandSearchEntry(id, id, "c", "")),
            .. new[] { "u1", "u2", "u3" }.Select(id => new CommandSearchEntry(id, id, "c", "", false))];
        Assert.Equal(new[] { "a1", "a2", "a3", "f1" }, CommandSearch.Find(commands, "", ["u1", "u2", "u3", "a1", "a2", "a3"], ["f1", "a1"]));
    }

    // EditorPalette needs the WinUI view model, so its table is read from the source file.
    private sealed record PaletteEntry(string Id, string LabelKey, string? Shortcut);

    private static readonly Lazy<PaletteEntry[]> Palette = new(() =>
    {
        var source = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "MarkdownMkII.App", "ViewModels", "EditorPalette.cs"));
        var entries = Regex.Matches(source, @"^\s*new\(""(?<id>[^""]+)"",\s*Strings\.T\(""(?<key>[^""]+)""\),(?<rest>.*?)\),?\s*$", RegexOptions.Multiline)
            .Select(m => new PaletteEntry(m.Groups["id"].Value, m.Groups["key"].Value,
                Regex.Match(m.Groups["rest"].Value, @",\s*""(?<shortcut>[^""]+)""\s*$") is { Success: true } shortcut ? shortcut.Groups["shortcut"].Value : null))
            .ToArray();
        Assert.True(entries.Length > 150, "The palette table could not be read.");
        return entries;
    });

    // Menus and command search build dictionaries keyed by id, which throw on a duplicate at run time.
    [Fact]
    public void PaletteIdsAreUnique()
        => Assert.Empty(Palette.Value.GroupBy(e => e.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key));

    [Fact]
    public void DefaultShortcutsAreValidAssignableAndUnique()
    {
        var gestures = new Dictionary<CommandGesture, string>();
        foreach (var entry in Palette.Value.Where(e => e.Shortcut is not null))
        {
            Assert.True(CommandGesture.TryParse(entry.Shortcut, out var gesture), entry.Id + ": " + entry.Shortcut);
            Assert.True(gesture.CanAssign, entry.Id + ": " + entry.Shortcut);
            Assert.True(gestures.TryAdd(gesture, entry.Id), entry.Id + " and " + gestures.GetValueOrDefault(gesture) + " share " + entry.Shortcut);
        }
    }

    [Fact]
    public void EveryPaletteLabelExistsInBothLanguages()
    {
        foreach (var language in new[] { "it", "en-US" })
        {
            var strings = ReadStrings(language);
            Assert.Empty(Palette.Value.Where(e => !strings.ContainsKey(e.LabelKey)).Select(e => language + ": " + e.LabelKey));
        }
    }

    [Fact]
    public void PaletteLabelsAreDistinctInEveryLanguage()
    {
        var entries = Palette.Value;
        Assert.Empty(entries.GroupBy(e => e.LabelKey).Where(g => g.Count() > 1).Select(g => g.Key));
        foreach (var language in new[] { "it", "en-US" })
        {
            var strings = ReadStrings(language);
            var duplicates = entries.GroupBy(e => strings.GetValueOrDefault(e.LabelKey)).Where(g => g.Count() > 1)
                .Select(g => language + ": " + g.Key + " (" + string.Join(", ", g.Select(e => e.Id)) + ")");
            Assert.Empty(duplicates);
        }
    }

    // On Italian, German and French keyboards '[' and ']' need AltGr, which the dispatcher never borrows from typing.
    [Fact]
    public void DefaultShortcutsAvoidKeysThatNeedAltGrOnEuropeanLayouts()
        => Assert.Empty(Palette.Value.Where(e => e.Shortcut is { } s && (s.EndsWith('[') || s.EndsWith(']'))).Select(e => e.Id + " " + e.Shortcut));

    private static Dictionary<string, string> ReadStrings(string language)
        => XDocument.Load(Path.Combine(FindRepoRoot(), "src", "MarkdownMkII.App", "Strings", language, "Resources.resw")).Root!
            .Elements("data").ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
