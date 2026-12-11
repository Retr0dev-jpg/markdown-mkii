using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

public class PreviewMarkupTests
{
    [Fact]
    public void Raw_Html_Stays_Literal_Text_In_The_Preview_And_The_Highlighter()
    {
        const string markdown = "<div>block</div>\n\nSome <b>bold</b> text\n";
        var preview = PreviewBuilder.Build(markdown);

        Assert.DoesNotContain(preview.Blocks, block => block is HtmlStubIr);
        var text = string.Concat(preview.Blocks.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines).OfType<TextInline>().Select(inline => inline.Text));
        Assert.Contains("<div>block</div>", text, StringComparison.Ordinal);
        Assert.Contains("<b>bold</b>", text, StringComparison.Ordinal);
        Assert.DoesNotContain(MarkdownSpanClassifier.Classify(markdown), span => span.Kind == MarkdownSpanKind.Html);
    }
}
