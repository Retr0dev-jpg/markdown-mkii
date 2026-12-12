using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
    private UIElement RenderEmbed(WikiEmbedInline embed, EditorViewModel? editor)
    {
        var label = embed.Target + (string.IsNullOrEmpty(embed.Heading) ? string.Empty : "#" + embed.Heading);
        var header = new HyperlinkButton
        {
            Content = embed.Missing
                ? Strings.Format(Strings.DefaultMap, "WikiEmbedMissing", label)
                : "[[" + label + "]]",
            Padding = new Thickness(0),
            FontSize = 12 * zoom
        };
        header.Click += async (_, _) =>
        {
            if (editor is null)
            {
                return;
            }

            await editor.OpenTargetAsync(embed.Url + (embed.Heading is null ? "" : "#" + embed.Heading));
        };

        var inner = new StackPanel { Spacing = 8 };
        inner.Children.Add(header);
        var previousDocumentPath = embeddedDocumentPath;
        var outerFontSize = inlineFontSize;
        embeddedDocumentPath = embed.Url;
        // An embed in a heading holds body blocks: they must not take the heading size.
        inlineFontSize = BodySize;
        try
        {
            foreach (var child in embed.Children)
                inner.Children.Add(RenderBlock(child, editor));
        }
        finally
        {
            embeddedDocumentPath = previousDocumentPath;
            inlineFontSize = outerFontSize;
        }

        return new Border
        {
            Background = palette.Brush("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = palette.Brush("DividerStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 4, 0, 4),
            Child = inner
        };
    }
}
