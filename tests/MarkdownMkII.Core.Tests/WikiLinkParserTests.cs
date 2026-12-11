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

    // Find and the preview must agree on every candidate, including where each link starts and ends.
    [Theory]
    [InlineData("See [[Note]] here", "4:8:Note::Note:False")]
    [InlineData("![[Pic.png|Logo]]", "0:17:Pic.png::Logo:True")]
    [InlineData("[[#Local]]", "0:10::Local:Local:False")]
    [InlineData("a [[Budget|]] b", "2:11:Budget::Budget:False")]
    [InlineData("[[Budget#]]", "0:11:Budget::Budget:False")]
    [InlineData("the matrix [[1, 2], [3, 4]] is singular", "")]
    [InlineData("| [[Plan\\|P]] | x |\n|---|---|\n", "2:11:Plan::P:False")]
    [InlineData("[[One\nTwo]]", "")]
    [InlineData("`[[Code]]` \\[[Escaped]]", "")]
    [InlineData("- item [[A#H|x]]\n> quote ![[B]]\r\nnext", "7:9:A:H:x:False;25:6:B::B:True")]
    [InlineData("[[A]][[B]]", "0:5:A::A:False;5:5:B::B:False")]
    [InlineData("# Heading [[H]]", "10:5:H::H:False")]
    [InlineData("*[[E]]*", "1:5:E::E:False")]
    [InlineData("[[a]b]]", "")]
    [InlineData("[[#]] [[ |x]]", "")]
    [InlineData("![[x.png|200]]", "0:14:x.png::200:True")]
    [InlineData("> - [[Deep]]", "4:8:Deep::Deep:False")]
    [InlineData("---\nr: \"[[F]]\"\n---\n[[B]]\n", "19:5:B::B:False")]
    [InlineData("[[A#B#C]]", "0:9:A:B#C:A#B#C:False")]
    [InlineData("[[ Spaced Name | Alias ]]", "0:25:Spaced Name::Alias:False")]
    public void FindAgreesWithTheInlineParser(string markdown, string expected)
    {
        static string Format(int start, int length, string target, string? heading, string label, bool embed)
            => $"{start}:{length}:{target}:{heading}:{label}:{embed}";

        var parsed = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview).Descendants<WikiLinkInline>()
            .Select(link => Format(link.Span.Start, link.Span.Length, link.Target, link.Heading, link.Text, link.IsEmbed));
        var found = WikiLinks.Find(markdown)
            .Select(hit => Format(hit.Start, hit.Length, hit.Target, hit.Heading, hit.Label, hit.IsEmbed));
        Assert.Equal(expected, string.Join(';', parsed));
        Assert.Equal(expected, string.Join(';', found));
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

    [Theory]
    [InlineData("[[Note#Next Steps]]", "Note.md#next-steps")]
    [InlineData("[[#Getting Started]]", "#getting-started")]
    [InlineData("![[Note#C#]]", "Note.md#c")]
    [InlineData("[[Note#^block-1]]", "Note.md#^block-1")]
    [InlineData("[[#🎉]]", "#🎉")]
    public void HeadingFragmentsAreTheHeadingIds(string markdown, string url)
        => Assert.Equal(url, SingleLink(markdown).Url);

    [Fact]
    public void ExportedHeadingLinkMatchesTheHeadingId()
    {
        var html = DocumentParser.ToHtml("See [[#Getting Started]].\n\n## Getting Started\n");
        Assert.Contains("href=\"#getting-started\"", html);
        Assert.Contains("id=\"getting-started\"", html);
    }

    [Fact]
    public void EmbeddedSectionKeepsTheWrittenHeading()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-embed-heading-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "other.md"), "# C#\nSharp\n\n# C\nPlain\n");
            var preview = PreviewBuilder.Build("![[other#C#]]", Path.Combine(folder, "doc.md"), [folder]);
            var embed = Assert.IsType<WikiEmbedInline>(Assert.Single(Assert.IsType<ParagraphBlockIr>(Assert.Single(preview.Blocks)).Inlines));
            Assert.False(embed.Missing);
            Assert.Equal("C#", embed.Heading);
            Assert.Contains(embed.Children.OfType<ParagraphBlockIr>().SelectMany(block => block.Inlines), inline => inline is TextInline { Text: "Sharp" });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
