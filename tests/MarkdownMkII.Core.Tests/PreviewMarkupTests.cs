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

    [Fact]
    public void Citation_Is_Italic_Like_The_Exported_Cite_Element()
    {
        var paragraph = Assert.IsType<ParagraphBlockIr>(Assert.Single(PreviewBuilder.Build("\"\"The Art of Computer Programming\"\"").Blocks));
        var citation = Assert.IsType<EmphasisInline>(Assert.Single(paragraph.Inlines));
        Assert.Equal("The Art of Computer Programming", Assert.IsType<TextInline>(Assert.Single(citation.Children)).Text);
    }

    [Fact]
    public void Heading_Ids_Front_Matter_And_List_Starts_Need_No_Fallbacks()
    {
        var preview = PreviewBuilder.Build("---\ntitle: T\n---\n# Hello, World!\n\n#\n");
        Assert.Equal("title: T", Assert.IsType<FrontMatterIr>(preview.Blocks[0]).Raw.Trim());
        var headings = preview.Blocks.OfType<HeadingBlockIr>().ToList();
        Assert.Equal("hello-world", headings[0].Id);
        Assert.False(string.IsNullOrEmpty(headings[1].Id));
        Assert.Equal(1, ListBlockIr.ParseStart("?", '1'));
        Assert.Equal(7, ListBlockIr.ParseStart("7", '1'));
    }
}
