using MarkdownMkII.Core.Markdown;
using Markdig.Syntax;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class WikiLinkCommandTests
{
    private const string CodeSamples = "```bash\nif [[ -f \"$f\" ]]; then\n```\n\n    [[Indented]]\n\nUse `[[Template]]` or \\[[Escaped]] with [[Note#Old]] and [[#Old]].\n";

    [Fact]
    public void FindSkipsCodeAndEscapedBrackets()
        => Assert.Equal(["Note", ""], WikiLinks.Find(CodeSamples).Select(hit => hit.Target));

    [Fact]
    public void ConversionsLeaveCodeSamplesAlone()
    {
        var converted = WikiLinks.ToMarkdownLinks(CodeSamples);
        Assert.StartsWith("```bash\nif [[ -f \"$f\" ]]; then\n```\n\n    [[Indented]]\n\nUse `[[Template]]` or \\[[Escaped]] with [Note](", converted);
        Assert.DoesNotContain("[[Note", converted);

        var unwrapped = WikiLinks.Unwrap(CodeSamples);
        Assert.StartsWith("```bash\nif [[ -f \"$f\" ]]; then\n```\n\n    [[Indented]]\n\nUse `[[Template]]` or \\[[Escaped]] with Note#Old and Old.", unwrapped);
    }

    [Fact]
    public void HeadingRenameLeavesWikilinksInCodeAlone()
    {
        var renamed = WikiLinks.RewriteHeading("```md\n[[#Old]]\n```\n\n[[#Old|label]] `[[#Old]]`\n", string.Empty, "Old", "New");
        Assert.Equal("```md\n[[#Old]]\n```\n\n[[#New|label]] `[[#Old]]`\n", renamed);
    }

    [Fact]
    public void CaretInsideCodeIsNotOnAWikilink()
    {
        Assert.Null(WikiLinks.AtCaret(CodeSamples, CodeSamples.IndexOf("Template", StringComparison.Ordinal)));
        Assert.Equal("Note", WikiLinks.AtCaret(CodeSamples, CodeSamples.IndexOf("Note", StringComparison.Ordinal))?.Target);
    }

    [Theory]
    [InlineData("See [[My Note]]", "See [My Note](<My Note.md>)")]
    [InlineData("[[Spec#Open Questions]]", "[Spec](Spec.md#open-questions)")]
    [InlineData("[[report.pdf]]", "[report.pdf](report.pdf)")]
    [InlineData("[[Plan (draft)|the plan]]", "[the plan](<Plan (draft).md>)")]
    [InlineData("[[Note#^block-1|a [b c]]", "[a \\[b c](Note.md#^block-1)")]
    [InlineData("[[#Next Steps]]", "[Next Steps](#next-steps)")]
    public void WikilinksBecomeValidMarkdownLinks(string wiki, string markdown)
        => Assert.Equal(markdown, WikiLinks.ToMarkdownLinks(wiki));

    [Fact]
    public void ConvertedLinksAreLinksToTheSameTargets()
    {
        const string source = "See [[My Note]] and [[Spec#Open Questions]] and [[report.pdf]] and [[Plan (draft)|plan]].";
        var links = Markdig.Markdown.Parse(WikiLinks.ToMarkdownLinks(source), PipelineFactory.Preview)
            .Descendants<Markdig.Syntax.Inlines.LinkInline>();
        Assert.Equal(["My Note.md", "Spec.md#open-questions", "report.pdf", "Plan (draft).md"], links.Select(link => link.Url));
    }

    [Theory]
    [InlineData("[README](https://github.com/org/repo/blob/main/README.md)")]
    [InlineData("[mail](mailto:someone@example.md)")]
    [InlineData("[share](//host/share/a.md)")]
    [InlineData("![diagram](flow.md)")]
    [InlineData("`[x](a.md)`")]
    [InlineData("[x][ref]\n\n[ref]: a.md\n")]
    [InlineData("[![logo](logo.png)](Home.md)")]
    public void OnlyRelativeNoteLinksBecomeWikilinks(string markdown)
        => Assert.Equal(markdown, WikiLinks.ToWikilinks(markdown));

    [Theory]
    [InlineData("[My Note](My%20Note.md)", "[[My Note]]")]
    [InlineData("[installation\nguide](install.md)", "[[install|installation guide]]")]
    [InlineData("[x](<My Note.md#Next Steps> \"title\")", "[[My Note#Next Steps|x]]")]
    [InlineData("[**Bold** note](./notes/a.md)", "[[notes/a|Bold note]]")]
    public void MarkdownNoteLinksBecomeWikilinks(string markdown, string wiki)
        => Assert.Equal(wiki, WikiLinks.ToWikilinks(markdown));

    [Fact]
    public void ConversionRoundTripKeepsTheTargets()
    {
        var back = WikiLinks.ToWikilinks(WikiLinks.ToMarkdownLinks("See [[My Note]], [[Spec#Open Questions|spec]] and [[Plan (draft)]]."));
        Assert.Equal("See [[My Note]], [[Spec#open-questions|spec]] and [[Plan (draft)]].", back);
    }
}
