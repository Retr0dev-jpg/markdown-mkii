using System.Runtime.InteropServices;
using MarkdownMkII.Core.Editor;
using MarkdownMkII.Services.Interop;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class KeyboardTextTests
{
    // VkKeyScanEx results: on the Italian layout '[' is AltGr+è (0x06BA) and ']' is AltGr++ (0x06BB).
    private const short ItalianOpenBracket = 0x06BA;
    private const short ItalianCloseBracket = 0x06BB;

    [Fact]
    public void GesturesThatNeedAltGrDoNotConflictWithEachOther()
    {
        CommandGesture.TryParse("Ctrl+]", out var assigned);
        CommandGesture.TryParse("Ctrl+Shift+[", out var foldHeading);
        Assert.NotEqual(KeyboardText.FromScan(foldHeading, ItalianOpenBracket), KeyboardText.FromScan(assigned, ItalianCloseBracket));
        Assert.Equal(KeyboardText.FromScan(assigned, ItalianCloseBracket), KeyboardText.FromScan(assigned, ItalianCloseBracket));
    }

    [Fact]
    public void AGestureThatNeedsAltGrMatchesNoKeyPress()
    {
        CommandGesture.TryParse("Ctrl+]", out var gesture);
        var translated = KeyboardText.FromScan(gesture, ItalianCloseBracket);
        Assert.True(translated.Key <= 0);
        Assert.NotEqual(default, translated);
    }

    [Fact]
    public void TypeableCharactersMapToTheirKeyAndShift()
    {
        CommandGesture.TryParse("Ctrl+[", out var bracket);
        Assert.Equal(new CommandGesture(219, GestureModifiers.Control), KeyboardText.FromScan(bracket, 0x00DB));
        CommandGesture.TryParse("Ctrl+/", out var slash);
        // German layout: '/' is Shift+7.
        Assert.Equal(new CommandGesture(0x37, GestureModifiers.Control | GestureModifiers.Shift), KeyboardText.FromScan(slash, 0x0137));
        Assert.Equal(slash, KeyboardText.FromScan(slash, -1));
    }

    [Fact]
    public void TranslateIgnoresModifiedKeysAndMissingState()
    {
        if (!OperatingSystem.IsWindows()) return;
        var layout = GetKeyboardLayout(0);
        var state = new byte[256];
        Assert.Null(KeyboardText.Translate(0x41, 0x1E, state, 0));
        Assert.Null(KeyboardText.Translate(0x41, 0x1E, new byte[255], layout));
        Assert.Null(KeyboardText.Translate(0x20, 0x39, state, layout));
        Assert.Null(KeyboardText.Translate(0xE5, 0, state, layout));
        foreach (var modifier in new[] { 0x11, 0x12, 0x5B, 0x5C })
        {
            var held = new byte[256];
            held[modifier] = 0x80;
            Assert.Null(KeyboardText.Translate(0x41, 0x1E, held, layout));
        }
        if (layout != 0) Assert.True(KeyboardText.Translate(0x41, 0x1E, state, layout) is { } letter && char.IsLetter(letter));
    }

    /// <summary>AltGr arrives as Ctrl+Alt: on the Italian layout AltGr+è types '[', which automatic pairing must see.</summary>
    [Fact]
    public void CtrlAltTypesTheAltGrCharacterOfTheLayout()
    {
        if (!OperatingSystem.IsWindows()) return;
        // Only a loaded layout translates keys, and loading one would change the user's input languages.
        const nint italian = 0x04100410;
        if (!LoadedLayouts().Contains(italian)) return;
        var altGr = new byte[256];
        altGr[0x11] = altGr[0x12] = 0x80;
        Assert.Equal('[', KeyboardText.Translate(0xBA, 0x1A, altGr, italian));
        foreach (var modifier in new[] { 0x11, 0x12 })
        {
            var held = new byte[256];
            held[modifier] = 0x80;
            Assert.Null(KeyboardText.Translate(0xBA, 0x1A, held, italian));
        }
    }

    private static nint[] LoadedLayouts()
    {
        var layouts = new nint[Math.Max(0, GetKeyboardLayoutList(0, null))];
        return layouts[..Math.Max(0, GetKeyboardLayoutList(layouts.Length, layouts))];
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetKeyboardLayoutList(int count, [Out] nint[]? layouts);
}
