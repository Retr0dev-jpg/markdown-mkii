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

    [Fact]
    public void Embeds_Stop_After_Four_Levels()
    {
        var chain = "BCDEF".Select((name, index) => new EmbeddedNote(name.ToString(), name.ToString(), index < 4 ? $"![[{"BCDEF"[index + 1]}]]" : "Leaf")).ToArray();
        const string markdown = "![[B]]";

        var level = Embeds(PreviewBuilder.Build(markdown, notes: Archive(markdown, chain)).Blocks).Single();
        var expanded = new List<string>();
        while (!level.Missing)
        {
            expanded.Add(level.Target);
            level = Embeds(level.Children).Single();
        }

        Assert.Equal(["B", "C", "D", "E"], expanded);
        Assert.Equal("F", level.Target);
    }

    [Fact]
    public void At_Most_32_Embeds_Are_Expanded_In_A_Local_File()
    {
        var markdown = "# S\nSection text\n\n# Hub\n" + string.Concat(Enumerable.Repeat("![[#S]] ", 40)) + "\n";
        var embeds = AllEmbeds(PreviewBuilder.Build(markdown, LocalDocument).Blocks).ToList();

        Assert.Equal(40, embeds.Count);
        Assert.Equal(32, embeds.Count(embed => !embed.Missing));
        Assert.All(embeds.Skip(32), embed => Assert.True(embed.Missing && embed.Children.Count == 0));
    }

    [Fact]
    public void Repeated_Nested_Archive_Embeds_Share_The_Limit_Of_32()
    {
        var c = new EmbeddedNote("c", "C", "Leaf");
        var b = new EmbeddedNote("b", "B", string.Concat(Enumerable.Repeat("![[C]] ", 10)));
        var markdown = string.Concat(Enumerable.Repeat("![[B]] ", 10));

        var embeds = AllEmbeds(PreviewBuilder.Build(markdown, notes: Archive(markdown, b, c)).Blocks).ToList();

        Assert.Equal(32, embeds.Count(embed => !embed.Missing));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sections_Are_Found_By_Title_Anchor_Or_Block_Id(bool archive)
    {
        const string markdown = "# Getting Started\nIntro text\n\n## Sub Part\nSub text\n\nSetext Title\n============\nSetext text\n\n# Other\nOther text ^block1\n\n" +
                                "![[#getting-started]] ![[#Sub Part]] ![[#^block1]] ![[#Setext Title]] ![[#Missing]]\n";
        var preview = archive ? PreviewBuilder.Build(markdown, notes: Archive(markdown)) : PreviewBuilder.Build(markdown, LocalDocument);

        var embeds = Embeds(preview.Blocks).ToList();
        Assert.Equal(5, embeds.Count);
        Assert.Equal(["Intro text", "Sub text"], Texts(embeds[0]));
        Assert.Equal(["Sub text"], Texts(embeds[1]));
        Assert.Equal(["Other text ^block1"], Texts(embeds[2]));
        Assert.Equal(["Setext text"], Texts(embeds[3]));
        Assert.True(embeds[4].Missing);
    }

    private static List<string> Texts(WikiEmbedInline embed)
        => embed.Children.OfType<ParagraphBlockIr>().Select(block => string.Concat(block.Inlines.OfType<TextInline>().Select(inline => inline.Text))).ToList();

    private static IEnumerable<WikiEmbedInline> Embeds(IEnumerable<PreviewBlock> blocks)
        => blocks.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines).OfType<WikiEmbedInline>();

    private static IEnumerable<WikiEmbedInline> AllEmbeds(IEnumerable<PreviewBlock> blocks)
        => Embeds(blocks).SelectMany(embed => AllEmbeds(embed.Children).Prepend(embed));
}
