using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
    /// <summary>Default RichTextBlock size, which body paragraphs use.</summary>
    private const double BodyFontSize = 14;

    private double zoom = 1;
    private string? embeddedDocumentPath;
    /// <summary>Folder anchor for relative images when the document is a file on disk.</summary>
    private string? localDocumentPath;

    /// <summary>Font size of the block whose inlines are being built; inline formulas match it.</summary>
    private double inlineFontSize = BodyFontSize;

    /// <summary>Body text at the preview zoom; every text element sets it, since panels pass no font size down.</summary>
    private double BodySize => BodyFontSize * zoom;

    /// <summary>Brushes of the render in progress, resolved for the theme the preview is shown in.</summary>
    private PreviewPalette palette = null!;

    /// <summary>The note and text whose line numbers the rendered blocks carry.</summary>
    private NoteEditorViewModel? renderedNote;
    private string? renderedText;

    /// <summary>Off for a protected note: text copied from the preview would skip the editor's plaintext confirmation.</summary>
    private bool selectable = true;

    /// <summary>
    /// File-system checks of local links and images, run after the render: a refresh follows every typing pause, and
    /// probing on the UI thread stalls the editor on slow disks.
    /// </summary>
    private List<(Func<string?> Probe, Action<string?> Apply)> probes = [];

    public UIElement Render(PreviewDocument document, EditorViewModel? editor, double zoomLevel = 1)
    {
        var panel = Render(document, editor, zoomLevel, PreviewPalette.Current());
        if (probes.Count > 0)
        {
            var batch = probes;
            probes = [];
            _ = SafeTask.RunAsync("Preview", async () =>
            {
                var results = await Task.Run(() => batch.Select(item => item.Probe()).ToArray());
                for (var i = 0; i < batch.Count; i++)
                {
                    batch[i].Apply(results[i]);
                }
            });
        }

        return panel;
    }

    private UIElement Render(PreviewDocument document, EditorViewModel? editor, double zoomLevel, PreviewPalette colors)
    {
        zoom = Math.Clamp(zoomLevel, 0.7, 2);
        inlineFontSize = BodySize;
        palette = colors;
        localDocumentPath = editor?.CurrentNote?.FilePath;
        renderedNote = editor?.CurrentNote;
        renderedText = renderedNote?.Parsed?.Text;
        selectable = renderedNote?.Metadata?.IsProtected != true;
        var panel = new StackPanel { Spacing = 12 * zoom };
        foreach (var block in document.Blocks)
        {
            panel.Children.Add(RenderBlock(block, editor));
        }

        if (panel.Children.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Strings.T("PreviewEmpty"),
                Opacity = 0.6,
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"]
            });
        }

        return panel;
    }

    public IReadOnlyList<UIElement> RenderPages(PreviewDocument document, EditorViewModel? editor, double zoomLevel = 1)
    {
        var print = PreviewPalette.Print();
        var slices = ScrollMapper.Paginate(document.Blocks, 72);
        List<UIElement> pages = slices.Count == 0
            ? [Render(document, editor, zoomLevel, print)]
            : slices
                .Select(blocks => Render(
                    new PreviewDocument(blocks, document.FrontMatter, document.FrontMatterRaw),
                    editor,
                    zoomLevel,
                    print))
                .ToList();
        foreach (var page in pages.OfType<FrameworkElement>())
        {
            // Text and control templates follow the element theme; the palette covers brushes set in code.
            page.RequestedTheme = ElementTheme.Light;
        }

        // Pages are handed to the printer right away.
        foreach (var (probe, apply) in probes)
        {
            apply(probe());
        }

        probes = [];
        return pages;
    }

    private UIElement RenderBlock(PreviewBlock block, EditorViewModel? editor)
    {
        UIElement element;
        try
        {
            element = RenderBlockContent(block, editor);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // XAML rejects some content at insertion; one block must not cost the whole preview.
            DiagnosticsService.LogError("Preview", "Block not rendered", ex);
            element = RenderStub(block.GetType().Name, string.Empty);
        }

        if (element is FrameworkElement framework)
        {
            framework.Tag = block.SourceLine;
            var line = block.SourceLine;
            if (editor is not null && embeddedDocumentPath is null && block is not ListBlockIr)
            {
                framework.Tapped += (sender, args) =>
                {
                    // The innermost block wins: an enclosing quote or callout must not move the caret again.
                    args.Handled = true;
                    if (IsOnControl(args.OriginalSource as UIElement, framework) ||
                        (sender is RichTextBlock text && IsOnHyperlink(text, args)))
                    {
                        return;
                    }

                    editor.GoToSourceLine(line);
                };
            }
        }

        return element;
    }

    /// <summary>OriginalSource is a part of a control template, so look for the control among its ancestors.</summary>
    private static bool IsOnControl(UIElement? source, UIElement block)
    {
        for (DependencyObject? node = source; node is UIElement && !ReferenceEquals(node, block); node = VisualTreeHelper.GetParent(node))
        {
            if (node is ButtonBase or ScrollBar or Image)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A Hyperlink is not a UIElement: a tap on it reaches the RichTextBlock, which must leave it to the link.</summary>
    private static bool IsOnHyperlink(RichTextBlock block, TappedRoutedEventArgs args)
    {
        var pointer = block.GetPositionFromPoint(args.GetPosition(block));
        return pointer is not null && block.Blocks.OfType<Paragraph>().Any(paragraph => Contains(paragraph.Inlines, pointer.Offset));

        static bool Contains(InlineCollection inlines, int offset) => inlines.Any(inline => inline switch
        {
            Hyperlink link => offset >= link.ContentStart.Offset && offset <= link.ContentEnd.Offset,
            Span span => Contains(span.Inlines, offset),
            _ => false
        });
    }

    private UIElement RenderBlockContent(PreviewBlock block, EditorViewModel? editor)
    {
        return block switch
        {
            FrontMatterIr front => RenderFrontMatter(front, editor),
            HeadingBlockIr heading => RenderHeading(heading, editor),
            ParagraphBlockIr paragraph => RenderParagraph(paragraph, editor),
            QuoteBlockIr quote => RenderQuote(quote, editor),
            ListBlockIr list => RenderList(list, editor),
            CodeBlockIr code => RenderCode(code),
            TableBlockIr table => RenderTable(table, editor),
            ThematicBreakIr => new Rectangle
            {
                Height = 1,
                Fill = palette.Brush("DividerStrokeColorDefaultBrush"),
                Margin = new Thickness(0, 8, 0, 8)
            },
            HtmlStubIr html => RenderStub(html.Kind, html.Preview),
            FigureBlockIr figure => RenderFigure(figure, editor),
            MathBlockIr math => MathView.Block(math.Expression, math.Layout, BodySize, palette, selectable),
            DiagramBlockIr diagram => DiagramView.Render(diagram, palette, BodySize * palette.TextScale, selectable),
            DefinitionListIr definitions => RenderDefinitions(definitions, editor),
            CustomContainerIr container => RenderContainer(container, editor),
            FootnoteBlockIr note => RenderFootnote(note, editor),
            _ => RenderStub(block.GetType().Name, string.Empty)
        };
    }
}
