using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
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
}
