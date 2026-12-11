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
}
