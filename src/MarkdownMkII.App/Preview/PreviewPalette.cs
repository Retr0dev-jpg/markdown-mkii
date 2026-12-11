using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;
using Color = Windows.UI.Color;

namespace MarkdownMkII.Preview;

/// <summary>
/// Theme brushes for one render. The app theme is set on the window content, while Application.Current.Resources
/// follows the Windows theme, so brushes come from the theme dictionary that matches the preview.
/// </summary>
internal sealed class PreviewPalette
{
    private static AccessibilitySettings? accessibility;
    private static UISettings? system;
    private static bool failureLogged;

    private readonly Dictionary<string, Brush> brushes = new(StringComparer.Ordinal);
    private readonly Dictionary<CodeTokenKind, Brush?> tokens = [];
    private readonly string[] themeNames;

    private PreviewPalette(bool dark, bool highContrast)
    {
        IsDark = dark;
        HighContrast = highContrast;
        TextScale = Read(() => (system ??= new UISettings()).TextScaleFactor, 1.0, "Text scale not read");
        // WinUI names the dark dictionary "Default".
        themeNames = highContrast ? ["HighContrast"] : dark ? ["Dark", "Default"] : ["Light"];
    }

    /// <summary>Dark background: picks the diagram theme and code colors.</summary>
    public bool IsDark { get; }

    /// <summary>A Windows contrast theme: code tokens keep its text color instead of fixed colors.</summary>
    public bool HighContrast { get; }

    /// <summary>
    /// Windows text size. Text elements apply it themselves; drawn formulas and diagram labels are scaled by it
    /// explicitly so they stay in proportion with the text around them.
    /// </summary>
    public double TextScale { get; }

    public static bool IsHighContrast => Read(() => (accessibility ??= new AccessibilitySettings()).HighContrast, false, "Contrast setting not read");

    /// <summary>Palette of the window content, which carries the app theme; a contrast theme overrides it.</summary>
    public static PreviewPalette Current()
    {
        if (IsHighContrast)
        {
            var window = SystemColor(UIElementType.Window);
            return new(0.2126 * window.R + 0.7152 * window.G + 0.0722 * window.B < 128, highContrast: true);
        }

        return new(App.MainWindow?.Content is FrameworkElement root
            ? root.ActualTheme == ElementTheme.Dark
            : Application.Current.RequestedTheme == ApplicationTheme.Dark, highContrast: false);
    }

    /// <summary>Paper is white whatever the screen theme: dark text, light-theme code colors and diagrams.</summary>
    public static PreviewPalette Print() => new(dark: false, highContrast: false);

    public static Color SystemColor(UIElementType element) =>
        Read(() => (system ??= new UISettings()).UIElementColor(element), Microsoft.UI.Colors.Black, "System color not read");

    public Brush Brush(string key)
    {
        if (!brushes.TryGetValue(key, out var brush))
        {
            // The application dictionary, which follows the Windows theme, is the fallback.
            brush = Read(() => Find(Application.Current.Resources, key), null, "Theme brush lookup failed") as Brush ??
                    (Brush)Application.Current.Resources[key];
            brushes[key] = brush;
        }

        return brush;
    }

    /// <summary>Brush of a code token, shared by the whole render; null for plain text, which keeps the text color.</summary>
    public Brush? Token(CodeTokenKind kind)
    {
        if (!tokens.TryGetValue(kind, out var brush))
        {
            brush = !HighContrast && TokenColor(kind, IsDark) is { } color ? new SolidColorBrush(color) : null;
            tokens[kind] = brush;
        }

        return brush;
    }

    private static Color? TokenColor(CodeTokenKind kind, bool dark) => kind switch
    {
        CodeTokenKind.Keyword => dark ? Color.FromArgb(255, 86, 156, 214) : Color.FromArgb(255, 0, 0, 255),
        CodeTokenKind.String => dark ? Color.FromArgb(255, 206, 145, 120) : Color.FromArgb(255, 163, 21, 21),
        CodeTokenKind.Comment => dark ? Color.FromArgb(255, 87, 166, 74) : Color.FromArgb(255, 0, 128, 0),
        CodeTokenKind.Number => dark ? Color.FromArgb(255, 181, 206, 168) : Color.FromArgb(255, 9, 134, 88),
        CodeTokenKind.TypeName => dark ? Color.FromArgb(255, 78, 201, 176) : Color.FromArgb(255, 43, 145, 175),
        CodeTokenKind.Punctuation => dark ? Color.FromArgb(255, 200, 200, 200) : Color.FromArgb(255, 80, 80, 80),
        _ => null
    };

    /// <summary>Display settings refine the colors; if Windows cannot provide one, the preview still renders.</summary>
    private static T Read<T>(Func<T> read, T fallback, string failure)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!failureLogged)
            {
                failureLogged = true;
                DiagnosticsService.LogError("Preview", failure, ex);
            }

            return fallback;
        }
    }

    private object? Find(ResourceDictionary dictionary, string key)
    {
        foreach (var name in themeNames)
        {
            if (dictionary.ThemeDictionaries.TryGetValue(name, out var themed) &&
                themed is ResourceDictionary theme &&
                theme.TryGetValue(key, out var value))
            {
                return value;
            }
        }

        // Later merged dictionaries win, as in XAML lookups.
        for (var i = dictionary.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            if (Find(dictionary.MergedDictionaries[i], key) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
