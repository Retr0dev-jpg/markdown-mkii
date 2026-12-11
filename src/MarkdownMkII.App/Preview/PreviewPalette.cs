using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace MarkdownMkII.Preview;

/// <summary>
/// Theme brushes for one render. The app theme is set on the window content, while Application.Current.Resources
/// follows the Windows theme, so brushes come from the theme dictionary that matches the preview.
/// </summary>
internal sealed class PreviewPalette
{
    private readonly Dictionary<string, Brush> brushes = new(StringComparer.Ordinal);
    private readonly string[] themeNames;

    private PreviewPalette(bool dark)
    {
        IsDark = dark;
        // WinUI names the dark dictionary "Default".
        themeNames = dark ? ["Dark", "Default"] : ["Light"];
    }

    public bool IsDark { get; }

    /// <summary>Palette of the window content, which carries the app theme.</summary>
    public static PreviewPalette Current() => new(App.MainWindow?.Content is FrameworkElement root
        ? root.ActualTheme == ElementTheme.Dark
        : Application.Current.RequestedTheme == ApplicationTheme.Dark);

    public Brush Brush(string key)
    {
        if (!brushes.TryGetValue(key, out var brush))
        {
            brush = Find(Application.Current.Resources, key) as Brush ?? (Brush)Application.Current.Resources[key];
            brushes[key] = brush;
        }

        return brush;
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
