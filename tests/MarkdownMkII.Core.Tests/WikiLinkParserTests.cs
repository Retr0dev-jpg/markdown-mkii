using Markdig;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MdLinkInline = Markdig.Syntax.Inlines.LinkInline;

namespace MarkdownMkII.Core.Tests;

public class WikiLinkParserTests
{
    private static MdLinkInline SingleLink(string markdown)
        => Assert.Single(Markdig.Markdown.Parse(markdown, PipelineFactory.Preview).Descendants<MdLinkInline>());

    [Theory]
    [InlineData("voice-memo.m4a")]
    [InlineData("song.ogg")]
    [InlineData("track.flac")]
    [InlineData("clip.mov")]
    [InlineData("film.mkv")]
    [InlineData("photo.avif")]
    [InlineData("scan.tiff")]
    public void CommonMediaTypesAreFilesNotNotes(string target)
    {
        Assert.True(WikiIndex.IsMediaTarget(target));
        Assert.Equal(target, SingleLink("[[" + target + "]]").Url);
    }

    [Fact]
    public void MediaEmbedOfAnUnknownImageTypeIsALinkNotAMissingNote()
    {
        var preview = PreviewBuilder.Build("![[voice-memo.m4a]]", Path.Combine(Path.GetTempPath(), "doc.md"));
        var link = Assert.IsType<LinkInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
        Assert.False(link.IsImage);
        Assert.EndsWith("voice-memo.m4a", link.Url);
    }

    [Fact]
    public void WikiLinksCarryTheirPartsInsteadOfATitleSentinel()
    {
        var wiki = Assert.IsType<WikiLinkInline>(SingleLink("![[Note#Part|Shown]]"));
        Assert.True(wiki.IsEmbed);
        Assert.Equal("Note", wiki.Target);
        Assert.Equal("Part", wiki.Heading);
        Assert.Equal("Shown", wiki.Alias);
        Assert.True(string.IsNullOrEmpty(wiki.Title));
    }

    [Fact]
    public void OrdinaryLinkTitledEmbedIsNotTranscluded()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-embed-title-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "Other.md"), "Secret body");
            var preview = PreviewBuilder.Build("[see](Other.md \"embed\")", Path.Combine(folder, "doc.md"), [folder]);
            var inlines = Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines;
            Assert.DoesNotContain(inlines, inline => inline is WikiEmbedInline);
            Assert.Contains(inlines, inline => inline is LinkInline { Title: "embed" });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void SingleClosingBracketEndsTheCandidate()
        => Assert.Empty(Markdig.Markdown.Parse("the matrix [[1, 2], [3, 4]] is singular", PipelineFactory.Preview).Descendants<WikiLinkInline>());

    [Theory]
    [InlineData("[[Budget|]]", false)]
    [InlineData("[[Budget|  ]]", false)]
    [InlineData("[[Budget#]]", false)]
    [InlineData("![[Budget|]]", true)]
    public void BlankAliasOrHeadingFallsBackToTheTarget(string markdown, bool embed)
    {
        var wiki = Assert.IsType<WikiLinkInline>(SingleLink(markdown));
        Assert.Equal("Budget", wiki.Target);
        Assert.Null(wiki.Heading);
        Assert.Null(wiki.Alias);
        Assert.Equal(embed, wiki.IsEmbed);
        Assert.Equal("Budget.md", wiki.Url);
        Assert.Equal("Budget", Assert.IsType<Markdig.Syntax.Inlines.LiteralInline>(wiki.FirstChild).Content.ToString());
    }

    [Fact]
    public void EscapedPipeInATableSeparatesTheAlias()
    {
        var wiki = Assert.IsType<WikiLinkInline>(SingleLink("| [[Project Plan\\|Plan]] | done |\n|---|---|\n"));
        Assert.Equal("Project Plan", wiki.Target);
        Assert.Equal("Plan", wiki.Alias);
        Assert.Equal("Project Plan.md", wiki.Url);
    }

    [Fact]
    public void ExportedEmbedsHaveNoTitleAndOnlyImagesBecomeImages()
    {
        var picture = DocumentParser.ToHtml("![[pic.png]]");
        Assert.Contains("<img src=\"pic.png\"", picture);
        Assert.DoesNotContain("title=", picture);

        var manual = DocumentParser.ToHtml("![[manual.pdf]]");
        Assert.DoesNotContain("<img", manual);
        Assert.Contains("<a href=\"manual.pdf\">manual.pdf</a>", manual);
    }
}
