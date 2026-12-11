using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Services;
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
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using System.Runtime.InteropServices;
using Windows.System;
using Path = System.IO.Path;

namespace MarkdownMkII.Preview;

public sealed class PreviewRenderer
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

    private UIElement RenderList(ListBlockIr list, EditorViewModel? editor)
    {
        var panel = new StackPanel { Spacing = 6 };
        var number = list.StartNumber;
        foreach (var item in list.Items)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement marker;
            if (item.Checked is { } check)
            {
                // Embedded source lines belong to another document; edit it via the embed header.
                var box = new CheckBox { IsChecked = check, MinWidth = 32, IsEnabled = editor is not null && embeddedDocumentPath is null };
                var line = item.SourceLine;
                var (note, text) = (renderedNote, renderedText);
                box.Click += (_, _) =>
                {
                    if (editor is null)
                    {
                        return;
                    }

                    // SetTaskChecked maps the line from the note's last parse to the current text: right only for the parse drawn here.
                    if (!ReferenceEquals(editor.CurrentNote, note) || !PreviewSnapshot.MatchesParse(text, note?.Parsed?.Text))
                    {
                        box.IsChecked = check;
                        editor.RefreshPreviewNow();
                        return;
                    }

                    editor.SetTaskChecked(line, box.IsChecked == true);
                };
                marker = box;
            }
            else
            {
                marker = new TextBlock
                {
                    Text = list.Ordered ? list.Marker(number) : "•",
                    FontSize = BodySize,
                    Margin = new Thickness(0, 2, 8, 0),
                    MinWidth = 24
                };
            }

            number++;

            var content = new StackPanel { Spacing = 6 };
            foreach (var child in item.Children)
            {
                content.Children.Add(RenderBlock(child, editor));
            }

            Grid.SetColumn(content, 1);
            row.Children.Add(marker);
            row.Children.Add(content);
            panel.Children.Add(row);
        }

        return panel;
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

    private UIElement RenderTable(TableBlockIr table, EditorViewModel? editor)
    {
        var grid = new Grid();
        var columns = Math.Min(PreviewBuilder.MaxTableColumns, table.Grid.TotalColumns);
        for (var c = 0; c < columns; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var rowIndex = 0;
        void AddRow(IReadOnlyList<IReadOnlyList<IReadOnlyList<PreviewInline>>> source, bool header)
        {
            foreach (var row in source)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var c = 0; c < Math.Min(columns, row.Count); c++)
                {
                    var cell = new Border
                    {
                        BorderBrush = palette.Brush("DividerStrokeColorDefaultBrush"),
                        BorderThickness = new Thickness(0, 0, 1, 1),
                        Padding = new Thickness(8, 4, 8, 4)
                    };
                    var text = new RichTextBlock { IsTextSelectionEnabled = selectable, FontSize = BodySize };
                    var p = new Paragraph();
                    if (header)
                    {
                        p.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    }

                    if (c < table.Grid.Alignments.Count)
                    {
                        p.TextAlignment = table.Grid.Alignments[c] switch
                        {
                            TableAlignment.Center => TextAlignment.Center,
                            TableAlignment.Right => TextAlignment.Right,
                            _ => TextAlignment.Left
                        };
                    }

                    AddInlines(p.Inlines, row[c], editor);
                    text.Blocks.Add(p);
                    cell.Child = text;
                    Grid.SetRow(cell, rowIndex);
                    Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }

                rowIndex++;
            }
        }

        AddRow(table.Grid.Header, true);
        AddRow(table.Grid.Rows, false);
        var scroller = new ScrollViewer
        {
            Content = grid,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        if (table.Grid.Truncated)
        {
            var stack = new StackPanel();
            stack.Children.Add(scroller);
            stack.Children.Add(new TextBlock
            {
                Text = Strings.Format(Strings.DefaultMap, "TableTruncated", table.Grid.TotalRows, table.Grid.TotalColumns),
                FontSize = BodySize,
                Opacity = 0.7,
                Margin = new Thickness(0, 8, 0, 0)
            });
            return stack;
        }

        return scroller;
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

    private UIElement RenderDefinitions(DefinitionListIr list, EditorViewModel? editor)
    {
        var stack = new StackPanel { Spacing = 8 };
        foreach (var item in list.Items)
        {
            var term = new RichTextBlock { IsTextSelectionEnabled = selectable, FontSize = BodySize };
            var p = new Paragraph { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            AddInlines(p.Inlines, item.Term, editor);
            term.Blocks.Add(p);
            stack.Children.Add(term);
            foreach (var definition in item.Definitions)
            {
                stack.Children.Add(RenderBlock(definition, editor));
            }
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

    private void AddInlines(InlineCollection target, IReadOnlyList<PreviewInline> inlines, EditorViewModel? editor = null)
    {
        foreach (var inline in inlines)
        {
            foreach (var element in CreateInlines(inline, editor, inLink: false))
            {
                target.Add(element);
            }
        }
    }

    /// <param name="inLink">Inside link text: a Hyperlink cannot hold another Hyperlink, so links and footnotes become text.</param>
    private IEnumerable<Microsoft.UI.Xaml.Documents.Inline> CreateInlines(PreviewInline inline, EditorViewModel? editor, bool inLink)
    {
        switch (inline)
        {
            case TextInline text:
                yield return new Run { Text = text.Text };
                yield break;
            case StrongInline strong:
                foreach (var child in WrapSpan(strong.Children, span => span.FontWeight = Microsoft.UI.Text.FontWeights.Bold, editor, inLink))
                {
                    yield return child;
                }

                yield break;
            case EmphasisInline em:
                foreach (var child in WrapSpan(em.Children, span => span.FontStyle = Windows.UI.Text.FontStyle.Italic, editor, inLink))
                {
                    yield return child;
                }

                yield break;
            case StrikethroughInline strike:
                foreach (var child in WrapSpan(strike.Children, span => { }, editor, inLink))
                {
                    if (child is Span span)
                    {
                        span.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
                    }

                    yield return child;
                }

                yield break;
            case CodeInline code:
                yield return new Run
                {
                    Text = code.Code,
                    FontFamily = new FontFamily("Cascadia Code")
                };
                yield break;
            case LinkInline { IsImage: true } image:
                yield return CreateImage(image, inLink);
                yield break;
            case LinkInline link when inLink:
                foreach (var child in WrapSpan(link.Children, _ => { }, editor, inLink))
                {
                    yield return child;
                }

                yield break;
            case LinkInline link:
                yield return CreateLink(link, editor);
                yield break;
            case WikiEmbedInline embed when inLink:
                yield return new Run { Text = "[[" + embed.Target + "]]" };
                yield break;
            case WikiEmbedInline embed:
                yield return new InlineUIContainer { Child = RenderEmbed(embed, editor) };
                yield break;
            case LineBreakInline { IsHard: false }:
                yield return new Run { Text = " " };
                yield break;
            case LineBreakInline:
                yield return new LineBreak();
                yield break;
            case MathInline math:
                yield return new InlineUIContainer { Child = MathView.Inline(math.Expression, math.Layout, inlineFontSize, palette) };
                yield break;
            case FootnoteRefInline note when inLink:
                yield return new Run { Text = "[" + note.Label + "]", FontSize = inlineFontSize * 0.85 };
                yield break;
            case FootnoteRefInline note:
                var footnotePath = embeddedDocumentPath;
                var footnoteLink = new Hyperlink();
                footnoteLink.Click += async (_, _) =>
                {
                    if (editor is null) return;
                    try
                    {
                        // Embedded footnotes live in the embedded note: open it, never import it.
                        if (footnotePath is not null)
                        {
                            var before = editor.CurrentNote;
                            await editor.OpenTargetAsync(footnotePath);
                            if (ReferenceEquals(before, editor.CurrentNote)) return;
                        }

                        editor.GoToFootnote(note.Label);
                    }
                    catch (Exception ex)
                    {
                        DiagnosticsService.LogError("Preview", "Footnote not reachable", ex);
                    }
                };
                footnoteLink.Inlines.Add(new Run { Text = "[" + note.Label + "]", FontSize = inlineFontSize * 0.85 });
                yield return footnoteLink;
                yield break;
            case MarkedInline marked:
                foreach (var child in WrapSpan(marked.Children, span =>
                {
                    span.Foreground = palette.Brush("AccentFillColorDefaultBrush");
                }, editor, inLink))
                {
                    yield return child;
                }

                yield break;
            case SuperscriptInline sup:
                foreach (var child in WrapSpan(sup.Children, span => Script(span, FontVariants.Superscript), editor, inLink))
                {
                    yield return child;
                }

                yield break;
            case SubscriptInline sub:
                foreach (var child in WrapSpan(sub.Children, span => Script(span, FontVariants.Subscript), editor, inLink))
                {
                    yield return child;
                }

                yield break;
            case InsertedInline inserted:
                foreach (var child in WrapSpan(inserted.Children, span =>
                {
                    span.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
                }, editor, inLink))
                {
                    yield return child;
                }

                yield break;
            default:
                yield break;
        }
    }

    /// <summary>
    /// Raises or lowers text with the font's OpenType variants; RichTextBlock has no baseline shift. The smaller size
    /// keeps letters the font has no variant glyph for distinct from the text around them.
    /// </summary>
    private void Script(Span span, FontVariants variant)
    {
        Typography.SetVariants(span, variant);
        span.FontSize = inlineFontSize * 0.85;
    }

    private Microsoft.UI.Xaml.Documents.Inline CreateLink(LinkInline link, EditorViewModel? editor)
    {
        var url = link.Url ?? string.Empty;
        var target = PreviewLinks.Classify(url, localDocumentPath);
        var (path, _) = LinkResolver.SplitFragment(url);
        if (target == PreviewTarget.Other && path.StartsWith("file:", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(path, UriKind.Absolute, out var localUri))
            path = localUri.LocalPath;
        var sourcePath = embeddedDocumentPath;
        var children = link.Children.SelectMany(child => CreateInlines(child, editor, inLink: true)).ToList();
        if (children.Count == 0)
        {
            children.Add(new Run { Text = PreviewLinks.DisplayUrl(url) });
        }

        var local = target == PreviewTarget.Other && !string.IsNullOrEmpty(path) && DocumentStore.IsMarkdown(path);
        if (children.Any(HoldsElements))
        {
            // A Hyperlink cannot contain an InlineUIContainer (images, formulas): the link becomes a button around them.
            var paragraph = new Paragraph();
            foreach (var child in children)
            {
                paragraph.Inlines.Add(child);
            }

            var content = new RichTextBlock { IsTextSelectionEnabled = false, FontSize = inlineFontSize };
            content.Blocks.Add(paragraph);
            var button = new HyperlinkButton { Content = content, Padding = new Thickness(0) };
            if (local)
            {
                MarkIfMissing(path, brush => button.Foreground = brush);
            }

            button.Click += async (_, _) => await OpenLinkAsync(target, url, path, sourcePath, editor);
            ToolTipService.SetToolTip(button, PreviewLinks.DisplayUrl(url));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, PreviewLinks.PlainText(link.Children));
            return new InlineUIContainer { Child = button };
        }

        var hyper = new Hyperlink();
        hyper.Click += async (_, _) => await OpenLinkAsync(target, url, path, sourcePath, editor);
        foreach (var child in children)
        {
            hyper.Inlines.Add(child);
        }

        if (local)
        {
            MarkIfMissing(path, brush => hyper.Foreground = brush);
        }

        return hyper;
    }

    /// <summary>A link to a Markdown file that does not exist is drawn in the critical color.</summary>
    private void MarkIfMissing(string path, Action<Brush> mark)
    {
        // Even File.Exists on a network path opens a session with that host.
        if (LocalPaths.IsNetworkPath(path))
        {
            return;
        }

        var critical = palette.Brush("SystemFillColorCriticalBrush");
        probes.Add((() => File.Exists(path) ? path : null, found =>
        {
            if (found is null)
            {
                mark(critical);
            }
        }));
    }

    private static async Task ShowAttachmentAsync(Image preview, string uri, Action failed)
    {
        if (await ArchiveAssets.AttachmentImageAsync(uri) is { } source)
        {
            preview.Source = source;
        }
        else
        {
            failed();
        }
    }

    private static async Task ShowDataImageAsync(Image preview, byte[] data, Action failed)
    {
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            using var random = stream.AsRandomAccessStream();
            if (PreviewLinks.LooksLikeSvg(data))
            {
                var svg = new SvgImageSource();
                if (await svg.SetSourceAsync(random) != SvgImageSourceLoadStatus.Success)
                {
                    failed();
                    return;
                }

                preview.Source = svg;
            }
            else
            {
                var bitmap = new BitmapImage();
                await bitmap.SetSourceAsync(random);
                preview.Source = bitmap;
            }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            // Bytes that no image codec reads fall back like an image that failed to load.
            failed();
        }
    }

    /// <summary>BitmapImage cannot decode SVG.</summary>
    private static ImageSource Source(Uri uri, bool svg, Action failed)
    {
        if (!svg)
        {
            return new BitmapImage(uri);
        }

        var source = new SvgImageSource(uri);
        source.OpenFailed += (_, _) => failed();
        return source;
    }

    private static bool HoldsElements(Microsoft.UI.Xaml.Documents.Inline inline) => inline switch
    {
        InlineUIContainer or Hyperlink => true,
        Span span => span.Inlines.Any(HoldsElements),
        _ => false
    };

    private static async Task OpenLinkAsync(PreviewTarget target, string url, string path, string? sourcePath, EditorViewModel? editor)
    {
        try
        {
            switch (target)
            {
                case PreviewTarget.Anchor when editor is not null:
                    var anchor = url.TrimStart('#');
                    if (sourcePath is not null) await editor.OpenTargetAsync(sourcePath + "#" + anchor);
                    else editor.GoToHeading(anchor);
                    break;
                case PreviewTarget.Web:
                    await Launcher.LaunchUriAsync(new Uri(url));
                    break;
                case PreviewTarget.Attachment:
                    await ArchiveAssets.OpenAsync(path);
                    break;
                case PreviewTarget.Network:
                    await LocalFileLauncher.ExplainNetworkPathAsync(url);
                    break;
                case PreviewTarget.Other when editor is not null:
                    await editor.OpenTargetAsync(url);
                    break;
            }
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Preview", "Link not opened", ex);
        }
    }

    private IEnumerable<Microsoft.UI.Xaml.Documents.Inline> WrapSpan(
        IReadOnlyList<PreviewInline> children,
        Action<Span> configure,
        EditorViewModel? editor,
        bool inLink)
    {
        var span = new Span();
        configure(span);
        foreach (var child in children.SelectMany(item => CreateInlines(item, editor, inLink)))
        {
            span.Inlines.Add(child);
        }

        yield return span;
    }

    /// <param name="inLink">Inside link text the enclosing button takes the click, so there is no zoom flyout.</param>
    private InlineUIContainer CreateImage(LinkInline image, bool inLink)
    {
        var container = new InlineUIContainer();
        var target = PreviewLinks.ClassifyImage(image.Url, localDocumentPath);
        if (target == ImageTarget.Network)
        {
            // Never loaded, not even with remote images on: Windows would fetch it over SMB or WebDAV.
            var network = new TextBlock { Text = image.Url, Opacity = 0.7, FontSize = inlineFontSize };
            ToolTipService.SetToolTip(network, Strings.Format(Strings.DefaultMap, "LocalFileNetworkBlocked", image.Url));
            container.Child = network;
            return container;
        }

        if (target == ImageTarget.Remote && !SettingsService.Instance.Preview.LoadRemoteImages)
        {
            if (inLink || !Uri.TryCreate(image.Url, UriKind.Absolute, out var remote))
            {
                container.Child = new TextBlock { Text = image.Url, FontSize = inlineFontSize };
                return container;
            }

            // The image stays unloaded; opening it in the browser is the user's choice.
            var blocked = new HyperlinkButton { Content = image.Url, FontSize = inlineFontSize };
            blocked.Click += async (_, _) => await OpenLinkAsync(PreviewTarget.Web, remote.AbsoluteUri, remote.AbsoluteUri, null, null);
            ToolTipService.SetToolTip(blocked, Strings.T("PreviewRemoteImageBlocked"));
            container.Child = blocked;
            return container;
        }

        // A failed image shows its alt text (or URL) instead of an empty box.
        var alt = PreviewLinks.PlainText(image.Children);
        var fallback = alt.Length > 0 ? alt : PreviewLinks.DisplayUrl(image.Url);
        var data = target == ImageTarget.Data ? PreviewLinks.DataImageBytes(image.Url) : null;
        if (target == ImageTarget.Data && data is null)
        {
            var unshown = new TextBlock { Text = fallback, TextWrapping = TextWrapping.Wrap, FontSize = inlineFontSize };
            ToolTipService.SetToolTip(unshown, Strings.Format(Strings.DefaultMap, "PreviewDataImageNotShown", PreviewLinks.MaxDataImageBytes / (1024 * 1024)));
            container.Child = unshown;
            return container;
        }

        try
        {
            var preview = new Image
            {
                MaxHeight = 360,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            if (alt.Length > 0)
            {
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(preview, alt);
            }

            var fontSize = inlineFontSize;
            void Fail() => container.Child = new TextBlock { Text = fallback, TextWrapping = TextWrapping.Wrap, FontSize = fontSize };
            preview.ImageFailed += (_, _) => Fail();
            if (target == ImageTarget.Attachment)
            {
                _ = ShowAttachmentAsync(preview, image.Url, Fail);
            }
            else if (data is not null)
            {
                _ = SafeTask.RunAsync("Preview", () => ShowDataImageAsync(preview, data, Fail));
            }
            else if (target == ImageTarget.Remote)
            {
                var uri = new Uri(image.Url);
                preview.Source = Source(uri, uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase), Fail);
            }
            else
            {
                var (url, document) = (image.Url, localDocumentPath);
                probes.Add((() => LinkResolver.TryResolveLocal(url, document), local =>
                {
                    if (local is null || !LinkResolver.IsSafeLocalImage(local))
                    {
                        container.Child = new TextBlock { Text = url, FontSize = fontSize };
                        return;
                    }

                    preview.Source = Source(new Uri(Path.GetFullPath(local)),
                        Path.GetExtension(local).Equals(".svg", StringComparison.OrdinalIgnoreCase), Fail);
                }));
            }

            container.Child = preview;
            if (inLink)
            {
                return container;
            }

            Flyout? flyout = null;
            preview.Tapped += (_, args) =>
            {
                args.Handled = true;
                if (preview.Source is not { } source)
                {
                    return;
                }

                flyout ??= new Flyout
                {
                    Content = new ScrollViewer
                    {
                        ZoomMode = ZoomMode.Enabled,
                        MinZoomFactor = 0.5f,
                        MaxZoomFactor = 4,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Width = 720,
                        Height = 520,
                        Content = new Image { Source = source, Stretch = Stretch.Uniform }
                    },
                    Placement = FlyoutPlacementMode.Bottom
                };
                flyout.ShowAt(preview);
            };
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Preview", "Image not loaded", ex);
            container.Child = new TextBlock { Text = PreviewLinks.DisplayUrl(image.Url), FontSize = inlineFontSize };
        }

        return container;
    }
}
