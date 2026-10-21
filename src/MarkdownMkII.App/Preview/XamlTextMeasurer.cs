using MarkdownMkII.Core.Preview;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MkMermaid.Text;
using Windows.Foundation;
using FontStyle = Windows.UI.Text.FontStyle;

namespace MarkdownMkII.Preview;

/// <summary>Measures diagram labels with the TextBlock that later draws them, so boxes fit the real font.</summary>
internal sealed class XamlTextMeasurer : ITextMeasurer
{
    public const string Family = "Segoe UI";

    public static XamlTextMeasurer Instance { get; } = new();

    private static readonly Lru<(string Text, double Size, bool Bold, bool Italic), TextMetrics> Cache = new(4096);

    private readonly FontFamily font = new(Family);

    // CSS list written to SVG exports; first entry is the font measured here.
    public string FontFamily => "'Segoe UI', sans-serif";

    /// <summary>UI thread only: creates XAML elements.</summary>
    public TextMetrics Measure(string text, double fontSize, bool bold, bool italic) =>
        Cache.GetOrAdd((text, fontSize, bold, italic), key =>
        {
            var block = Create(key.Text, key.Size, key.Bold, key.Italic);
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var ascent = block.BaselineOffset;
            return new TextMetrics(block.DesiredSize.Width, ascent, Math.Max(0, block.DesiredSize.Height - ascent));
        });

    public TextBlock Create(string text, double fontSize, bool bold, bool italic) => new()
    {
        Text = text,
        FontFamily = font,
        FontSize = fontSize,
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        FontStyle = italic ? FontStyle.Italic : FontStyle.Normal,
        TextWrapping = Microsoft.UI.Xaml.TextWrapping.NoWrap,
        IsTextScaleFactorEnabled = false
    };

    public static void Clear() => Cache.Clear();
}
