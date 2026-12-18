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

    [Theory]
    [InlineData("![[Note]] ![[pic.png]] ![[#Section]] [[Link]] `![[Code]]` ![[Other#Part]]", new[] { "Note", "Other" })]
    [InlineData("[[Link]] and [[Other|o]], no embed", new string[0])]
    [InlineData("", new string[0])]
    public void NoteEmbedsAreTheEmbedsOfOtherNotes(string text, string[] targets)
        => Assert.Equal(targets, WikiLinks.NoteEmbeds(text).Select(hit => hit.Target));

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
    [InlineData("[[manual.pdf#page=12|setup]]", "[setup](manual.pdf#page=12)")]
    [InlineData("[[clip.mp4#t=60]]", "[clip.mp4](clip.mp4#t=60)")]
    [InlineData("[[scan.pdf#a#b/c]]", "[scan.pdf](scan.pdf#a%23b%2Fc)")]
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

    [Fact]
    public void RenamingAHeadingKeepsTheTableOfContentsWorking()
    {
        var text = MarkdownEditing.InsertTableOfContents("## Getting started\n\nBody\n", 0, "TOC").Text;
        Assert.Contains("- [Getting started](#getting-started)", text);

        var renamed = MarkdownEditing.RenameHeading(text, text.IndexOf("## Getting started", StringComparison.Ordinal), "Quick start");
        Assert.NotNull(renamed);
        var result = renamed.Value.Result.Text;
        var toc = Markdig.Markdown.Parse(result, PipelineFactory.Preview).Descendants<Markdig.Syntax.Inlines.LinkInline>().Single();
        Assert.Equal("#" + TocExtractor.Extract(result).Single(node => node.Title == "Quick start").Id, toc.Url);
    }

    [Theory]
    [InlineData("[x](#old-heading) [y](#old-heading \"T\")", "[x](#new-heading) [y](#new-heading \"T\")")]
    [InlineData("[x](#Old%20Heading) [y](<#Old Heading>)", "[x](<#New Heading>) [y](<#New Heading>)")]
    [InlineData("[[#Old Heading|label]] [[#old-heading]]", "[[#New Heading|label]] [[#New Heading]]")]
    [InlineData("```md\n[x](#old-heading)\n```\n", "```md\n[x](#old-heading)\n```\n")]
    public void RenamedHeadingLinksStayValid(string links, string expected)
        => Assert.Equal(expected, WikiLinks.RewriteHeading(links, string.Empty, "Old Heading", "New Heading"));

    [Fact]
    public void WikilinkHeadingDropsCharactersAWikilinkCannotHold()
    {
        var result = WikiLinks.RewriteHeading("See [[#Old]].\n", string.Empty, "Old", "Q&A | FAQ");
        var hit = Assert.Single(WikiLinks.Find(result));
        Assert.Equal("Q&A  FAQ", hit.Heading);
        var id = TocExtractor.Extract("## Q&A | FAQ\n").Single().Id;
        Assert.Equal("#" + id, Assert.IsType<WikiLinkInline>(Markdig.Markdown.Parse(result, PipelineFactory.Preview).Descendants<WikiLinkInline>().Single()).Url);
    }

    [Theory]
    [InlineData("## C\n\n## C#\n\n[[#C#]] [x](#c)\n", "C", "Go", "[[#C#]] [x](#go)")]
    [InlineData("## 🎉\n\n## ✅\n\n[[#✅]] [[#🎉]]\n", "🎉", "Party", "[[#✅]] [[#Party]]")]
    public void HeadingsWithCollidingIdsAreNotRenamedTogether(string text, string heading, string newTitle, string links)
    {
        var renamed = MarkdownEditing.RenameHeading(text, text.IndexOf("## " + heading + "\n", StringComparison.Ordinal), newTitle);
        Assert.NotNull(renamed);
        Assert.EndsWith(links + "\n", renamed.Value.Result.Text);
    }

    [Fact]
    public void RenamingAgainKeepsTheLinkAnEarlierRenameWrote()
    {
        var once = MarkdownEditing.RenameHeading("## Old\n\nSee [[#Old]].\n", 0, "Q&A | FAQ")!.Value.Result.Text;
        Assert.Equal("## Q&A | FAQ\n\nSee [[#Q&A  FAQ]].\n", once);
        Assert.Equal("## FAQ\n\nSee [[#FAQ]].\n", MarkdownEditing.RenameHeading(once, 0, "FAQ")!.Value.Result.Text);
    }

    // The preview matches these links by anchor (Obsidian leaves ':' out of heading links), so a rename keeps them.
    [Fact]
    public void LinksThePreviewMatchesByAnchorFollowTheRenamedHeading()
        => Assert.Equal(
            "## Setup\n\nSee [[#Setup]] and [[#Setup|the steps]].\n",
            MarkdownEditing.RenameHeading("## Step 1: Install\n\nSee [[#Step 1 Install]] and [[#step 1  install|the steps]].\n", 0, "Setup")!.Value.Result.Text);

    // Repeated ids get -1, -2: a rename can give its heading, and the headings after it, other ids.
    [Theory]
    [InlineData(1, "Go")]
    [InlineData(0, "Go")]
    [InlineData(3, "Later")]
    [InlineData(2, "Intro")]
    [InlineData(0, "Notes")]
    [InlineData(1, "C")]
    public void EveryTableOfContentsLinkStaysOnItsHeading(int heading, string newTitle)
    {
        var text = MarkdownEditing.InsertTableOfContents("## C\n\n## C#\n\n## Notes\n\n## Notes\n", 0, "TOC").Text;
        Assert.Contains("- [C](#c)\n- [C#](#c-1)\n- [Notes](#notes)\n- [Notes](#notes-1)\n", text);
        var line = TocExtractor.Extract(text).Where(node => node.Title != "TOC").ElementAt(heading).SourceLine;

        var renamed = MarkdownEditing.RenameHeading(text, new LineMap(text).OffsetOfLine(line), newTitle)!.Value.Result.Text;

        var ids = TocExtractor.Extract(renamed).Where(node => node.Title != "TOC").Select(node => "#" + node.Id);
        Assert.Equal(ids, Markdig.Markdown.Parse(renamed, PipelineFactory.Preview).Descendants<Markdig.Syntax.Inlines.LinkInline>().Select(link => link.Url));
    }

    [Fact]
    public void RenamingIntoAnotherHeadingsTitleKeepsEachLinkOnItsHeading()
    {
        const string text = "## A\n\n## B\n\nSee [[#A]], [[#B]], [b](<#B>) and [c](#b).\n";
        var renamed = MarkdownEditing.RenameHeading(text, 0, "B")!.Value.Result.Text;
        Assert.Equal("## B\n\n## B\n\nSee [[#B]], [[#b-1]], [b](<#b-1>) and [c](#b-1).\n", renamed);

        // Renamed after the heading with that title, the link takes the id the title cannot give.
        const string after = "## B\n\n## A\n\nSee [[#B]], [[#A]].\n";
        Assert.Equal("## B\n\n## B\n\nSee [[#B]], [[#b-1]].\n", MarkdownEditing.RenameHeading(after, after.IndexOf("## A", StringComparison.Ordinal), "B")!.Value.Result.Text);
    }

    [Theory]
    [InlineData("See [spec](<Project Plan.md>) now", "Project", "Project Plan.md")]
    [InlineData("See [spec](spec.md \"Spec\") now", "spec.md", "spec.md")]
    [InlineData("[![logo](logo.png)](Home.md)", "Home.md", "Home.md")]
    [InlineData("[![logo](logo.png)](Home.md)", "logo.png", "logo.png")]
    public void MarkdownLinkUnderTheCaretIsFound(string text, string caretAt, string url)
        => Assert.Equal(url, WikiLinks.MarkdownLinkAt(text, text.IndexOf(caretAt, StringComparison.Ordinal))?.Url);

    [Fact]
    public void MarkdownLinkInCodeIsNotFollowed()
        => Assert.Null(WikiLinks.MarkdownLinkAt("Use `[x](a.md)` here", 8));

    // The front matter commands write and quote such values, so F12 follows them; conversions leave front matter alone.
    [Fact]
    public void LinksInFrontMatterCanBeFollowed()
    {
        const string text = "---\nup: \"[[Project Plan]]\"\nsource: \"[spec](docs/spec.md)\"\nrelated:\n    - \"[[Other#Part|o]]\"\n---\n# Notes\n";

        var up = WikiLinks.AtCaret(text, text.IndexOf("Project", StringComparison.Ordinal));
        Assert.Equal(("Project Plan", text.IndexOf("[[Project", StringComparison.Ordinal), "[[Project Plan]]".Length), (up?.Target, up?.Start, up?.Length));
        var related = WikiLinks.AtCaret(text, text.IndexOf("Other", StringComparison.Ordinal));
        Assert.Equal(("Other", "Part"), (related?.Target, related?.Heading));
        Assert.Null(WikiLinks.AtCaret(text, text.IndexOf("up:", StringComparison.Ordinal)));

        var source = WikiLinks.MarkdownLinkAt(text, text.IndexOf("spec]", StringComparison.Ordinal));
        Assert.Equal(("docs/spec.md", text.IndexOf("[spec]", StringComparison.Ordinal)), (source?.Url, source?.Start));

        Assert.Empty(WikiLinks.Find(text));
        Assert.Equal(text, WikiLinks.ToMarkdownLinks(text));
    }
}
