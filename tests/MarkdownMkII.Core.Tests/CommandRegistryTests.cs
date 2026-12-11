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
}
