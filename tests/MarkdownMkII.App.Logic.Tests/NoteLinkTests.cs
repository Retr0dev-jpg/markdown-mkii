using MarkdownMkII.Core;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class NoteLinkTests
{
    private const string Id = "3f2a0000000000000000000000000c9";

    [Fact]
    public void WithoutSelectionTheNoteTitleIsTheVisibleLabel()
    {
        var result = EditorRules.InsertNoteLink("See ", 4, 0, Id, "Budget 2026");

        Assert.Equal($"See [Budget 2026](note://{Id})", result.Text);
        Assert.Equal("Budget 2026", result.Text.Substring(result.SelectionStart, result.SelectionLength));
    }

    [Fact]
    public void WithSelectionTheSelectedTextIsTheLabel()
    {
        var result = EditorRules.InsertNoteLink("See the budget now", 4, 10, Id, "Budget 2026");

        Assert.Equal($"See [the budget](note://{Id}) now", result.Text);
    }

    [Theory]
    [InlineData("Il \"piano\"", "Il \"piano\"")]
    [InlineData("Draft] v2", "Draft] v2")]
    [InlineData(@"C:\notes [old]", @"C:\notes [old]")]
    public void TitlesWithLinkSyntaxStillParseAsOneLink(string title, string visible)
    {
        var result = EditorRules.InsertNoteLink("", 0, 0, Id, title);

        var paragraph = Assert.IsType<ParagraphBlockIr>(Assert.Single(DocumentParser.Parse(result.Text).Preview.Blocks));
        var link = Assert.IsType<LinkInline>(Assert.Single(paragraph.Inlines));
        Assert.StartsWith($"note://{Id}", link.Url, StringComparison.Ordinal);
        Assert.Equal(visible, string.Concat(link.Children.OfType<TextInline>().Select(t => t.Text)));
    }

    [Fact]
    public void LinkTextEscapesBracketsAndBackslashes()
        => Assert.Equal(@"a\[b\]c\\d", EditorRules.EscapeLinkText(@"a[b]c\d"));

    [Theory]
    [InlineData("Some text", 5, "text", true)]
    [InlineData("Some text", 5, "next", false)]
    [InlineData("Some", 2, "text", false)]
    [InlineData("Some", -1, "S", false)]
    [InlineData("Some", 9, "", false)]
    public void ExtractedRangeIsCheckedWithoutThrowingWhenTheTextChanged(string text, int start, string selected, bool expected)
        => Assert.Equal(expected, EditorRules.Holds(text, start, selected));
}
