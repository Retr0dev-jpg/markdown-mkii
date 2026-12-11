using MarkdownMkII.Core.Markdown;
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
}
