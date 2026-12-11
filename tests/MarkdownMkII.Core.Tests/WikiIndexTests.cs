using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

public class WikiIndexTests
{
    [Fact]
    public void Find_Reads_Targets_Headings_Labels_And_Embeds()
    {
        var hits = WikiLinks.Find("See [[note#Hello|Hi]] and ![[other]] and [[#Local]]").ToList();
        Assert.Equal("note", hits[0].Target);
        Assert.Equal("Hello", hits[0].Heading);
        Assert.Equal("Hi", hits[0].Label);
        Assert.True(hits[1].IsEmbed);
        Assert.Equal(string.Empty, hits[2].Target);
        Assert.Equal("Local", hits[2].Heading);
    }

    [Fact]
    public void Embeds_Inline_Note_And_Heading_Section()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-embed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var target = Path.Combine(dir, "notes.md");
            var source = Path.Combine(dir, "doc.md");
            File.WriteAllText(target, "# Hello\n\nInside hello\n\n# Other\n\nSkip me\n");
            File.WriteAllText(source, "Intro\n\n![[notes#Hello]]\n");
            var parsed = DocumentParser.Parse(File.ReadAllText(source), source, vaultFolders: [dir]);
            var embed = parsed.Preview.Blocks
                .OfType<ParagraphBlockIr>()
                .SelectMany(block => block.Inlines)
                .OfType<WikiEmbedInline>()
                .Single();
            Assert.False(embed.Missing);
            Assert.Contains(embed.Children, child => child is HeadingBlockIr { Level: 1 });
            Assert.DoesNotContain(
                embed.Children.OfType<ParagraphBlockIr>(),
                child => child.Inlines.OfType<TextInline>().Any(text => text.Text.Contains("Skip me")));
            Assert.Contains("Inside hello", WikiIndex.ExtractHeadingSection(File.ReadAllText(target), "Hello"));
            Assert.DoesNotContain("Skip me", WikiIndex.ExtractHeadingSection(File.ReadAllText(target), "Hello"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("Intro text\n\n## Overview\n\nBody\n", "Meeting notes")]
    [InlineData("> # Quoted title\n\ntext\n", "Meeting notes")]
    [InlineData("## Overview\n\n# Real title\n", "Real title")]
    [InlineData("---\ntitle: From front matter\n---\n# Heading\n", "From front matter")]
    public void NoteTitle_Uses_Only_A_Top_Level_H1(string markdown, string expected)
        => Assert.Equal(expected, WikiIndex.NoteTitle(Path.Combine("vault", "Meeting notes.md"), markdown));

    [Fact]
    public void WikiLinks_AtCaret_And_MarkdownLinkAt()
    {
        var wiki = "See [[note#Hello|Hi]] here";
        var hit = WikiLinks.AtCaret(wiki, wiki.IndexOf("note", StringComparison.Ordinal));
        Assert.NotNull(hit);
        Assert.Equal("note", hit.Value.Target);
        Assert.Equal("Hello", hit.Value.Heading);
        Assert.Null(WikiLinks.AtCaret(wiki, 0));

        var md = "a [x](foo.md#h) b";
        var link = WikiLinks.MarkdownLinkAt(md, md.IndexOf("foo", StringComparison.Ordinal));
        Assert.NotNull(link);
        Assert.Equal("foo.md#h", link.Value.Url);
        Assert.Null(WikiLinks.MarkdownLinkAt("plain", 0));
    }
}
