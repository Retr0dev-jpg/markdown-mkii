using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

/// <summary>Embed cycles, depth and count limits, in local files and archive notes.</summary>
public class EmbedLimitTests
{
    private static string LocalDocument => Path.Combine(Path.GetTempPath(), "mkii-embeds-" + Guid.NewGuid().ToString("N") + ".md");

    private static NotePreviewContext Archive(string markdown, params EmbeddedNote[] others)
    {
        var embedded = new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase) { ["p1"] = new("p1", "", markdown) };
        foreach (var note in others)
        {
            embedded[note.Id] = note;
            embedded[note.Title] = note;
        }

        return new NotePreviewContext("p1", embedded);
    }

    [Fact]
    public void A_Section_That_Embeds_Itself_Expands_Once_In_A_Local_File()
    {
        var preview = PreviewBuilder.Build("# Overview\nSee ![[#Overview]]\n", LocalDocument);

        var outer = Embeds(preview.Blocks).Single();
        Assert.False(outer.Missing);
        var inner = Embeds(outer.Children).Single();
        Assert.True(inner.Missing);
        Assert.Empty(inner.Children);
    }

    [Fact]
    public void A_Section_That_Embeds_Itself_Expands_Once_In_An_Archive_Note()
    {
        const string markdown = "# Overview\nSee ![[#Overview]]\n";
        var preview = PreviewBuilder.Build(markdown, notes: Archive(markdown));

        var outer = Embeds(preview.Blocks).Single();
        Assert.False(outer.Missing);
        Assert.True(Embeds(outer.Children).Single().Missing);
    }

    [Fact]
    public void Sections_Embedding_Each_Other_Stop_At_The_First_Repeat()
    {
        var preview = PreviewBuilder.Build("# A\n![[#B]]\n\n# B\n![[#A]]\n", LocalDocument);

        var b = Embeds(preview.Blocks).First();
        var a = Embeds(b.Children).Single();
        Assert.False(a.Missing);
        Assert.True(Embeds(a.Children).Single().Missing);
    }

    [Fact]
    public void Repeated_Self_Embeds_Do_Not_Fan_Out_Exponentially()
    {
        var markdown = "# S\n" + string.Concat(Enumerable.Repeat("![[#S]] ", 4)) + "\n";
        var preview = PreviewBuilder.Build(markdown, LocalDocument);

        Assert.Equal(4, AllEmbeds(preview.Blocks).Count(embed => !embed.Missing));
    }

    [Fact]
    public void An_Archive_Note_That_Embeds_Itself_Shows_A_Placeholder_At_Once()
    {
        const string markdown = "Intro\n\n![[Plan]]\n";
        var notes = Archive(markdown);
        var self = new Dictionary<string, EmbeddedNote>(notes.Embedded, StringComparer.OrdinalIgnoreCase) { ["Plan"] = notes.Embedded["p1"] };

        var embed = Embeds(PreviewBuilder.Build(markdown, notes: notes with { Embedded = self }).Blocks).Single();

        Assert.True(embed.Missing);
        Assert.Empty(embed.Children);
    }

    [Fact]
    public void An_Embedded_Archive_Section_Can_Embed_Its_Sibling()
    {
        const string markdown = "# A\n![[#B]]\n\n# B\nSibling text\n\n# C\n![[#A]]\n";
        var preview = PreviewBuilder.Build(markdown, notes: Archive(markdown));

        var a = Embeds(preview.Blocks).Last();
        var b = Embeds(a.Children).Single();
        Assert.False(b.Missing);
        Assert.Contains(b.Children.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines), inline => inline is TextInline { Text: "Sibling text" });
    }

    private static IEnumerable<WikiEmbedInline> Embeds(IEnumerable<PreviewBlock> blocks)
        => blocks.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines).OfType<WikiEmbedInline>();

    private static IEnumerable<WikiEmbedInline> AllEmbeds(IEnumerable<PreviewBlock> blocks)
        => Embeds(blocks).SelectMany(embed => AllEmbeds(embed.Children).Prepend(embed));
}
