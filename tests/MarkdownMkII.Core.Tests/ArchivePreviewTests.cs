using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

/// <summary>Preview of archive notes: links become wiki:// lookups, relative media become attachments.</summary>
public class ArchivePreviewTests
{
    private static readonly NotePreviewContext Empty = new("n1", new Dictionary<string, EmbeddedNote>());

    [Theory]
    [InlineData("[[Re: Budget]]", "wiki://Re%3A%20Budget")]
    [InlineData("[[Re:Budget]]", "wiki://Re%3ABudget")]
    [InlineData("[[Project: Alpha#Goals]]", "wiki://Project%3A%20Alpha#goals")]
    [InlineData("[x](<C:/notes/a.md>)", "wiki://C%3A%2Fnotes%2Fa")]
    [InlineData("[x](tel:+3912345)", "wiki://tel%3A%2B3912345")]
    public void Titles_With_A_Colon_Are_Note_Links(string markdown, string expected)
        => Assert.Equal(expected, SingleLink(PreviewBuilder.Build(markdown, notes: Empty)).Url);

    [Theory]
    [InlineData("[a](https://example.com/x)")]
    [InlineData("[a](http://example.com/x)")]
    [InlineData("[a](mailto:me@example.com)")]
    [InlineData("[a](note://0123456789abcdef)")]
    [InlineData("[a](wiki://Other)")]
    [InlineData("[a](attachment://0123abcd)")]
    [InlineData("[a](attachment-name://n1/a.png)")]
    [InlineData("[a](file:///C:/notes/a.pdf)")]
    [InlineData("[a](data:text/plain;base64,SGk=)")]
    [InlineData("[a](zotero://select/items/ABC)")]
    [InlineData("![a](data:image/png;base64,iVBORw0KGgo=)")]
    public void Known_Schemes_Stay_Unchanged(string markdown)
    {
        var expected = markdown[(markdown.IndexOf('(') + 1)..^1];
        Assert.Equal(expected, SingleLink(PreviewBuilder.Build(markdown, notes: Empty)).Url);
    }

    // C:/pics/a.png is a full path only on Windows; elsewhere it is a relative name like any other.
    [Fact]
    public void Media_Keep_A_Full_Windows_Path()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal("C:/pics/a.png", SingleLink(PreviewBuilder.Build("![a](<C:/pics/a.png>)", notes: Empty)).Url);
    }

    [Theory]
    [InlineData("![a](https://example.com/a.png)", "https://example.com/a.png")]
    [InlineData("![a](./img/a%20b.png)", PreviewBuilder.AttachmentNameScheme + "n1/a%20b.png")]
    public void Media_Keep_Absolute_Urls_And_Map_Relative_Names_To_Attachments(string markdown, string expected)
        => Assert.Equal(expected, SingleLink(PreviewBuilder.Build(markdown, notes: Empty)).Url);

    [Fact]
    public void Embeds_With_The_Extension_Or_Escapes_Find_Their_Note()
    {
        var meeting = new EmbeddedNote("m1", "Meeting", "Meeting body");
        var spaced = new EmbeddedNote("ab", "A B", "Spaced body");
        // Keys as ArchiveAssets stores them: the note id and the raw wikilink target.
        var notes = new NotePreviewContext("n1", new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase)
        {
            ["n1"] = new("n1", "", "Host"),
            ["m1"] = meeting,
            ["Meeting.md"] = meeting,
            ["ab"] = spaced,
            ["A%20B"] = spaced
        });

        var embeds = PreviewBuilder.Build("![[Meeting.md]]\n\n![[A%20B]]", notes: notes).Blocks
            .OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines).OfType<WikiEmbedInline>().ToList();

        Assert.Equal(["Meeting", "A B"], embeds.Select(embed => embed.Target));
        Assert.All(embeds, embed => Assert.False(embed.Missing));
        Assert.Same(meeting, notes.Resolve("Meeting"));
        Assert.Same(meeting, notes.Resolve("note://m1"));
        Assert.Same(meeting, notes.Resolve("wiki:Meeting.md"));
        Assert.Same(spaced, notes.Resolve("A B"));
        Assert.Null(notes.Resolve("Other"));
    }

    [Fact]
    public void Inside_An_Embedded_Note_Self_Embeds_And_Images_Belong_To_That_Note()
    {
        const string host = "# Details\nA details\n\n# Embed\n![[B]]\n";
        var b = new EmbeddedNote("b", "B", "# Details\nB details\n\n# Usage\n![[#Details]]\n\n![chart](./chart.png)\n");
        var notes = new NotePreviewContext("a", new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase)
        {
            ["a"] = new("a", "", host),
            ["b"] = b,
            ["B"] = b
        });

        var embedded = Embeds(PreviewBuilder.Build(host, notes: notes).Blocks).Single();
        var self = Embeds(embedded.Children).Single();
        var image = embedded.Children.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines).OfType<LinkInline>().Single();

        Assert.False(self.Missing);
        var text = self.Children.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines).OfType<TextInline>().Select(inline => inline.Text).ToList();
        Assert.Contains("B details", text);
        Assert.DoesNotContain("A details", text);
        Assert.Equal(PreviewBuilder.AttachmentNameScheme + "b/chart.png", image.Url);
    }

    private static IEnumerable<WikiEmbedInline> Embeds(IEnumerable<PreviewBlock> blocks)
        => blocks.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines).OfType<WikiEmbedInline>();

    private static LinkInline SingleLink(PreviewDocument preview)
        => Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
}
