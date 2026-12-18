using MarkdownMkII.Core.Editor;

namespace MarkdownMkII.Services;

/// <summary>
/// Stored shortcuts name some keys by the US character they type ("Ctrl+/"); the dispatcher maps such a name to
/// the key that types the character on the current layout. <c>match</c> is that mapping
/// (<see cref="Interop.KeyboardText.ForCurrentLayout"/>), passed in so the rules do not depend on the layout.
/// </summary>
internal static class ShortcutGestures
{
    private static readonly int[] CharacterKeys = [191, 219, 221, 187, 189, 188, 190];

    /// <summary>The gesture to save for a key pressed while recording, or null when no saved text would fire on it.</summary>
    public static CommandGesture? ToStored(CommandGesture pressed, Func<CommandGesture, CommandGesture> match)
    {
        if (pressed.Key == 0)
            return null;
        if (CommandGesture.TryParse(pressed.ToString(), out var named) && named == pressed && match(named) == pressed)
            return named;
        // The key types one of the named characters on this layout, for example Shift+7 for "/" in Italian.
        var unshifted = pressed.Modifiers & ~GestureModifiers.Shift;
        foreach (var key in CharacterKeys)
            foreach (var candidate in new CommandGesture[] { new(key, unshifted), new(key, pressed.Modifiers) })
                if (match(candidate) == pressed)
                    return candidate;
        return null;
    }

    /// <summary>Whether two saved gestures fire on the same key. One that the layout cannot type fires on none.</summary>
    public static bool SameKey(CommandGesture stored, CommandGesture other, Func<CommandGesture, CommandGesture> match)
    {
        var target = match(stored);
        return target.Key != 0 && match(other) == target;
    }
}
