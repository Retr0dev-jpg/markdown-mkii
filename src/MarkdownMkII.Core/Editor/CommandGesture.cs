namespace MarkdownMkII.Core.Editor;
[Flags]
public enum GestureModifiers
{
    None = 0,
    Control = 1,
    Shift = 2,
    Alt = 4
}

public readonly record struct CommandGesture(int Key, GestureModifiers Modifiers)
{
    private static readonly Dictionary<string, int> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Enter"] = 13,
        ["Tab"] = 9,
        ["Esc"] = 27,
        ["Escape"] = 27,
        ["Space"] = 32,
        ["Left"] = 37,
        ["Up"] = 38,
        ["Right"] = 39,
        ["Down"] = 40,
        ["PageUp"] = 33,
        ["PageDown"] = 34,
        ["Home"] = 36,
        ["End"] = 35,
        ["Delete"] = 46,
        ["Backspace"] = 8,
        ["/"] = 191,
        ["["] = 219,
        ["]"] = 221,
        ["Plus"] = 187,
        ["Minus"] = 189,
        ["Comma"] = 188,
        ["Period"] = 190
    };
    public static bool TryParse(string? text, out CommandGesture result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;
        var modifiers = GestureModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase))
                modifiers |= GestureModifiers.Control;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                modifiers |= GestureModifiers.Shift;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                modifiers |= GestureModifiers.Alt;
            else
                return false;
        }

        var last = parts[^1];
        int key;
        if (last.Length == 1 && char.IsAsciiLetterOrDigit(last[0]))
            key = char.ToUpperInvariant(last[0]);
        else if (last.Length > 1 && last.StartsWith("F", StringComparison.OrdinalIgnoreCase) && int.TryParse(last[1..], out var function) && function is >= 1 and <= 12)
            key = 111 + function;
        else if (!NamedKeys.TryGetValue(last, out key))
            return false;
        result = new(key, modifiers);
        return true;
    }

    private const int Backspace = 8;
    private const int Tab = 9;
    private const int Escape = 27;
    private const int Space = 32;
    private const int End = 35;
    private const int Home = 36;
    private const int Left = 37;
    private const int Right = 39;
    private const int Delete = 46;
    private const int F1 = 112;
    private const int F4 = 115;
    private const int F12 = 123;

    /// <summary>Whether a command can take the gesture without hiding a text-editing or system shortcut.</summary>
    public bool CanAssign
    {
        get
        {
            var control = Modifiers.HasFlag(GestureModifiers.Control);
            var alt = Modifiers.HasFlag(GestureModifiers.Alt);
            if (Key is 0 or Tab or Escape)
            {
                return false;
            }

            // Ctrl+Alt is AltGr on many keyboard layouts.
            if (control && alt)
            {
                return false;
            }

            // Alt+Space opens the window menu, Alt+F4 closes the window.
            if (alt && Key is Space or F4)
            {
                return false;
            }

            // Select all, copy, paste and cut; with Shift they stay free.
            if (Modifiers == GestureModifiers.Control && Key is 'A' or 'C' or 'V' or 'X')
            {
                return false;
            }

            // Word-wise deletion and caret movement.
            if (control && Key is Backspace or Delete or Left or Right or Home or End)
            {
                return false;
            }

            return control || alt || Key is >= F1 and <= F12;
        }
    }

    public override string ToString()
    {
        if (Key == 0)
            return "";
        var key = Key;
        var prefix = (Modifiers.HasFlag(GestureModifiers.Control) ? "Ctrl+" : "") + (Modifiers.HasFlag(GestureModifiers.Shift) ? "Shift+" : "") + (Modifiers.HasFlag(GestureModifiers.Alt) ? "Alt+" : "");
        var name = Key is >= 48 and <= 90 ? ((char)Key).ToString() : Key is >= 112 and <= 123 ? "F" + (Key - 111) : NamedKeys.FirstOrDefault(p => p.Value == key).Key ?? Key.ToString();
        return prefix + name;
    }
}
