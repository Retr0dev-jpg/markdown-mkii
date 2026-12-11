using MarkdownMkII.Core.Editor;
using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class ShortcutRecordingTests
{
    // How KeyboardText.ForCurrentLayout reads the keys named after US characters: the key that types the
    // character on that layout, with Shift if needed; null where it needs AltGr.
    private static readonly Dictionary<int, (int Key, bool Shift)?> Us = new()
    {
        [191] = (191, false), [219] = (219, false), [221] = (221, false), [187] = (187, true),
        [189] = (189, false), [188] = (188, false), [190] = (190, false)
    };

    private static readonly Dictionary<int, (int Key, bool Shift)?> Italian = new()
    {
        [191] = (55, true), [219] = null, [221] = null, [187] = (187, false),
        [189] = (189, false), [188] = (188, false), [190] = (190, false)
    };

    private static Func<CommandGesture, CommandGesture> Layout(Dictionary<int, (int Key, bool Shift)?> table) => gesture =>
    {
        if (!table.TryGetValue(gesture.Key, out var typed)) return gesture;
        if (typed is not { } key) return default;
        return new(key.Key, key.Shift ? gesture.Modifiers | GestureModifiers.Shift : gesture.Modifiers);
    };

    private static CommandGesture Press(int key, GestureModifiers modifiers) => new(key, modifiers);

    [Theory]
    [InlineData(191, GestureModifiers.Control, "Ctrl+/")]
    [InlineData(187, GestureModifiers.Control | GestureModifiers.Shift, "Ctrl+Shift+Plus")]
    [InlineData(66, GestureModifiers.Control | GestureModifiers.Shift, "Ctrl+Shift+B")]
    [InlineData(187, GestureModifiers.Control, null)]
    [InlineData(192, GestureModifiers.Control, null)]
    [InlineData(97, GestureModifiers.Control, null)]
    [InlineData(124, GestureModifiers.None, null)]
    public void UsLayoutStoresWhatTheMatcherMapsBack(int key, GestureModifiers modifiers, string? expected)
        => Assert.Equal(expected, ShortcutGestures.ToStored(Press(key, modifiers), Layout(Us))?.ToString());

    [Theory]
    [InlineData(55, GestureModifiers.Control | GestureModifiers.Shift, "Ctrl+Shift+7")]
    [InlineData(187, GestureModifiers.Control, "Ctrl+Plus")]
    [InlineData(191, GestureModifiers.Control, null)]
    [InlineData(219, GestureModifiers.Control, null)]
    [InlineData(186, GestureModifiers.Control, null)]
    public void ItalianLayoutStoresWhatTheMatcherMapsBack(int key, GestureModifiers modifiers, string? expected)
        => Assert.Equal(expected, ShortcutGestures.ToStored(Press(key, modifiers), Layout(Italian))?.ToString());

    [Fact]
    public void EveryStoredGestureParsesBackAndFiresOnTheRecordedKey()
    {
        foreach (var table in new[] { Us, Italian })
        {
            var layout = Layout(table);
            for (var key = 1; key <= 254; key++)
                for (var modifiers = 0; modifiers < 8; modifiers++)
                {
                    var pressed = Press(key, (GestureModifiers)modifiers);
                    if (ShortcutGestures.ToStored(pressed, layout) is not { } stored) continue;
                    Assert.True(CommandGesture.TryParse(stored.ToString(), out var parsed), stored.ToString());
                    Assert.Equal(stored, parsed);
                    Assert.Equal(pressed, layout(stored));
                }
        }
    }

    [Fact]
    public void ConflictsCompareTheKeysTheGesturesFireOn()
    {
        var italian = Layout(Italian);
        Assert.True(ShortcutGestures.SameKey(Parse("Ctrl+Shift+7"), Parse("Ctrl+/"), italian));
        Assert.False(ShortcutGestures.SameKey(Parse("Ctrl+["), Parse("Ctrl+Shift+["), italian));
        Assert.True(ShortcutGestures.SameKey(Parse("Ctrl+Shift+Plus"), Parse("Ctrl+Plus"), Layout(Us)));
        Assert.False(ShortcutGestures.SameKey(Parse("Ctrl+B"), Parse("Ctrl+Shift+B"), Layout(Us)));
    }

    private static CommandGesture Parse(string text)
    {
        Assert.True(CommandGesture.TryParse(text, out var gesture), text);
        return gesture;
    }
}
