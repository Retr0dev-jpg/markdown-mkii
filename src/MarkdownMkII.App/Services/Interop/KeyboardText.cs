using System.Runtime.InteropServices;
using MarkdownMkII.Core.Editor;

namespace MarkdownMkII.Services.Interop;

/// <summary>Reads the character a key would produce without changing keyboard composition state.</summary>
internal static class KeyboardText
{
    private const uint PreserveKeyboardState = 4;

    public static char? FromCurrentKey(uint virtualKey, uint scanCode)
    {
        var state = new byte[256];
        return GetKeyboardState(state)
            ? Translate(virtualKey, scanCode, state, GetKeyboardLayout(0))
            : null;
    }

    internal static char? Translate(uint virtualKey, uint scanCode, byte[] state, nint layout)
    {
        // Space can finish a dead-key composition; process/packet keys belong to IME or Unicode input.
        // AltGr arrives as Ctrl+Alt and types the layout's third-level character; Ctrl or Alt alone types none.
        if (virtualKey is <= 0x20 or > 0xFF or 0xE5 or 0xE7 || state.Length < 256 || layout == 0 ||
            IsDown(state, 0x11) != IsDown(state, 0x12) || IsDown(state, 0x5B) || IsDown(state, 0x5C))
        {
            return null;
        }

        var characters = new char[8];
        // Bit 2 prevents ToUnicodeEx from consuming or introducing a pending dead key.
        var count = ToUnicodeEx(virtualKey, scanCode, state, characters, characters.Length, PreserveKeyboardState, layout);
        return count == 1 && !char.IsControl(characters[0]) && !char.IsSurrogate(characters[0])
            ? characters[0]
            : null;
    }

    internal static CommandGesture ForCurrentLayout(CommandGesture gesture)
    {
        var character = gesture.Key switch { 191 => '/', 219 => '[', 221 => ']', 187 => '+', 189 => '-', 188 => ',', 190 => '.', _ => '\0' };
        return character == '\0' ? gesture : FromScan(gesture, VkKeyScanEx(character, GetKeyboardLayout(0)));
    }

    /// <summary>The key and modifiers that type the gesture's character, given VkKeyScanEx's result for that character.</summary>
    internal static CommandGesture FromScan(CommandGesture gesture, short scan)
    {
        if (scan == -1) return gesture;
        // Never borrow AltGr from text entry: such a gesture becomes a key that no press produces, kept distinct
        // per gesture so two of them do not compare as the same shortcut.
        if ((scan & 0x600) != 0) return new(-gesture.Key, gesture.Modifiers);
        var modifiers = (scan & 0x100) != 0 ? gesture.Modifiers | GestureModifiers.Shift : gesture.Modifiers;
        return new(scan & 0xff, modifiers);
    }

    [DllImport("user32.dll", EntryPoint = "VkKeyScanExW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern short VkKeyScanEx(char character, nint layout);

    private static bool IsDown(byte[] state, int key) => (state[key] & 0x80) != 0;

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetKeyboardState([Out] byte[] state);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int ToUnicodeEx(
        uint virtualKey, uint scanCode, byte[] state,
        [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2)] char[] characters,
        int capacity, uint flags, nint layout);
}
