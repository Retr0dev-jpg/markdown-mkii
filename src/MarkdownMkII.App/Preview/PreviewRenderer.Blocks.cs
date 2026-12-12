using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
    private UIElement RenderFrontMatter(FrontMatterIr front, EditorViewModel? editor)
    {
        var expander = new Expander { Header = Strings.T("FrontMatter"), IsExpanded = false };
        var table = new StackPanel { Spacing = 4 };
        foreach (var pair in front.Fields)
        {
            var key = pair.Key;
            var row = new HyperlinkButton
            {
                Content = pair.Key + ": " + pair.Value,
                FontSize = BodySize,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            row.Click += async (_, _) =>
            {
                if (editor is not null)
                {
                    await editor.EditFrontMatterAsync(key);
                }
            };
            table.Children.Add(row);
        }

        expander.Content = table;
        return expander;
    }

    private UIElement RenderHeading(HeadingBlockIr heading, EditorViewModel? editor)
    {
        var block = new RichTextBlock { IsTextSelectionEnabled = selectable };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(block,
            (Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel)Math.Clamp(heading.Level, 1, 9));
        var paragraph = new Paragraph
        {
            FontSize = zoom * (heading.Level switch { 1 => 32, 2 => 24, 3 => 20, 4 => 18, _ => 16 }),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        };
        var outer = inlineFontSize;
        inlineFontSize = paragraph.FontSize;
        try { AddInlines(paragraph.Inlines, heading.Inlines, editor); }
        finally { inlineFontSize = outer; }
        block.Blocks.Add(paragraph);
        return block;
    }

    private UIElement RenderParagraph(ParagraphBlockIr paragraph, EditorViewModel? editor)
    {
        var block = new RichTextBlock { IsTextSelectionEnabled = selectable, TextWrapping = TextWrapping.Wrap, FontSize = BodySize };
        var p = new Paragraph();
        AddInlines(p.Inlines, paragraph.Inlines, editor);
        block.Blocks.Add(p);
        return block;
    }

    private UIElement RenderQuote(QuoteBlockIr quote, EditorViewModel? editor)
    {
        var inner = new StackPanel { Spacing = 8 };
        foreach (var child in quote.Children)
        {
            inner.Children.Add(RenderBlock(child, editor));
        }

        return new Border
        {
            BorderBrush = palette.Brush("AccentFillColorDefaultBrush"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(12, 4, 0, 4),
            Child = inner
        };
    }

    private UIElement RenderCode(CodeBlockIr code)
    {
        var language = (code.Language ?? string.Empty).Trim();
        var isDiagram = language.Equals("mermaid", StringComparison.OrdinalIgnoreCase) ||
                        language.Equals("plantuml", StringComparison.OrdinalIgnoreCase) ||
                        language.Equals("dot", StringComparison.OrdinalIgnoreCase);
        var header = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(language)
                ? Strings.T("CodeFence")
                : isDiagram ? language + " · " + Strings.T("DiagramStub") : language,
            FontSize = BodySize,
            Opacity = 0.7,
            Margin = new Thickness(0, 0, 0, 6)
        };
        var body = new RichTextBlock
        {
            FontFamily = new FontFamily("Cascadia Code"),
            FontSize = BodySize,
            IsTextSelectionEnabled = selectable,
            TextWrapping = TextWrapping.NoWrap
        };
        var paragraph = new Paragraph();
        foreach (var run in CodeRuns.Build(code.Code, code.Tokens))
        {
            var text = code.Code.Substring(run.Start, run.Length);
            // Plain text keeps the theme's text color.
            paragraph.Inlines.Add(palette.Token(run.Kind) is { } brush ? new Run { Text = text, Foreground = brush } : new Run { Text = text });
        }

        body.Blocks.Add(paragraph);
        var scroller = new ScrollViewer
        {
            Content = body,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(scroller);
        return new Border
        {
            Background = palette.Brush("CardBackgroundFillColorDefaultBrush"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = stack
        };
    }

    private UIElement RenderFootnote(FootnoteBlockIr note, EditorViewModel? editor)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock
        {
            Text = "[" + note.Label + "]",
            FontSize = BodySize,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Opacity = 0.8
        });
        foreach (var child in note.Children)
        {
            stack.Children.Add(RenderBlock(child, editor));
        }

        return stack;
    }

    private UIElement RenderFigure(FigureBlockIr figure, EditorViewModel? editor)
    {
        var stack = new StackPanel { Spacing = 8 };
        foreach (var child in figure.Children)
        {
            stack.Children.Add(RenderBlock(child, editor));
        }

        if (figure.Caption is { Count: > 0 } caption)
        {
            var text = new RichTextBlock { IsTextSelectionEnabled = selectable, Opacity = 0.75, FontSize = BodySize };
            var p = new Paragraph();
            AddInlines(p.Inlines, caption, editor);
            text.Blocks.Add(p);
            stack.Children.Add(text);
        }

        return stack;
    }

    private UIElement RenderContainer(CustomContainerIr container, EditorViewModel? editor)
    {
        var inner = new StackPanel { Spacing = 8 };
        foreach (var child in container.Children)
        {
            inner.Children.Add(RenderBlock(child, editor));
        }

        var kind = (container.Info ?? string.Empty).Trim().ToLowerInvariant();
        var backgroundKey = kind switch
        {
            "warning" or "warn" or "caution" => "SystemFillColorCautionBackgroundBrush",
            "danger" or "error" => "SystemFillColorCriticalBackgroundBrush",
            "tip" or "success" or "ok" => "SystemFillColorSuccessBackgroundBrush",
            "info" or "note" => "SystemFillColorAttentionBackgroundBrush",
            _ => "CardBackgroundFillColorDefaultBrush"
        };
        var background = palette.Brush(backgroundKey);

        if (!string.IsNullOrEmpty(container.Info))
        {
            inner.Children.Insert(0, new TextBlock
            {
                Text = container.Info,
                FontSize = BodySize,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Opacity = 0.8
            });
        }

        return new Border
        {
            Background = background,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = inner
        };
    }

    private UIElement RenderStub(string kind, string preview)
        => new Border
        {
            Background = palette.Brush("CardBackgroundFillColorDefaultBrush"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(preview)
                    ? Strings.Format(Strings.DefaultMap, "PreviewStub", kind)
                    : preview,
                FontFamily = new FontFamily("Cascadia Code"),
                FontSize = BodySize,
                TextWrapping = TextWrapping.Wrap
            }
        };
}
