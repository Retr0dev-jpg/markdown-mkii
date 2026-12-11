using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public partial class FoldGitSnippetTests
{

    [Fact]
    public void Snippets_Export_And_GitLog_Cover_Vault_Tools()
    {
        var now = new DateTimeOffset(2026, 9, 10, 15, 4, 0, TimeSpan.Zero);
        var week = MarkdownSnippets.TryExpand("w :week", 7, now);
        Assert.NotNull(week);
        Assert.Equal("w 2026-W37", week.Value.Text);
        var file = MarkdownSnippets.TryExpand(":filename", 9, now, "Note.md");
        Assert.Equal("Note", file!.Value.Text);
        var stamped = FrontMatter.StampUpdated("# Hi\n", now);
        Assert.Contains("updated: 2026-09-10", stamped, StringComparison.Ordinal);
        Assert.Equal(["Home", "Index"], FrontMatter.Aliases(new Dictionary<string, string> { ["aliases"] = "[Home, Index]" }));
        var block = MarkdownEditing.InsertBlockId("Hello", 0, 0, "abc");
        Assert.Contains("^abc", block.Text, StringComparison.Ordinal);
        Assert.Equal("href=\"Note.html#x\"", ExportHtmlService.RewriteMarkdownHrefs("href=\"Note.md#x\""));
        Assert.Equal("href=\"notes/Spoke.html\"", ExportHtmlService.RewriteMarkdownHrefs("href=\"notes/Spoke.md\""));
    }

    [Fact]
    public void Usecase_Tags_Unwrap_Details_Blame_And_Vault_Keys()
    {
        Assert.True(PlantUmlParser.TryParse("""
            @startuml
            actor User
            User --> (Login)
            (Login) --> (Home)
            @enduml
            """, out var usecase));
        Assert.Contains(usecase.Nodes, node => node.Label == "User");
        Assert.Contains(usecase.Edges, edge => edge.From == "User" && edge.To == "Login");
        var sample = MarkdownEditing.InsertMermaid(string.Empty, 0, 0, "usecase");
        Assert.Contains("```plantuml", sample.Text, StringComparison.Ordinal);
        Assert.Contains("actor User", sample.Text, StringComparison.Ordinal);

        var tagged = FrontMatter.EnsureTags("# Note\n", "inbox");
        Assert.Contains("tags:", tagged, StringComparison.Ordinal);
        Assert.Contains("inbox", tagged, StringComparison.Ordinal);
        Assert.Equal(tagged, FrontMatter.EnsureTags(tagged, "Inbox"));

        Assert.Equal("See Hi and Other", WikiLinks.Unwrap("See [[Note|Hi]] and [[Other]]"));
        Assert.Equal("![[pic.png]]", WikiLinks.Unwrap("![[pic.png]]"));

        var details = MarkdownEditing.WrapDetails("hello", 0, 5, "Tip");
        Assert.Contains("<details>", details.Text, StringComparison.Ordinal);
        Assert.Contains("<summary>Tip</summary>", details.Text, StringComparison.Ordinal);
        Assert.Contains("hello", details.Text, StringComparison.Ordinal);

        var section = MarkdownEditing.DuplicateHeadingSection("# A\n\nbody\n\n# B\n", 0);
        Assert.NotNull(section);
        Assert.Equal(2, section!.Value.Text.Split('\n').Count(line => line.StartsWith("# A", StringComparison.Ordinal)));
    }

    [Fact]
    public void Wiki_Urls_Ids_Lists_Setext_And_Git_Stat()
    {
        var lists = MarkdownEditing.NormalizeListMarkers("* item\n+ other\n* [ ] task\n- keep\n1. numbered\n```\n* fenced\n```\n");
        Assert.Contains("- item", lists.Text, StringComparison.Ordinal);
        Assert.Contains("- other", lists.Text, StringComparison.Ordinal);
        Assert.Contains("- [ ] task", lists.Text, StringComparison.Ordinal);
        Assert.Contains("- keep", lists.Text, StringComparison.Ordinal);
        Assert.Contains("1. numbered", lists.Text, StringComparison.Ordinal);
        Assert.Contains("* fenced", lists.Text, StringComparison.Ordinal);

        var setext = MarkdownEditing.ToSetextHeading("# Title\n\nbody\n", 0);
        Assert.NotNull(setext);
        Assert.StartsWith("Title\n=====", setext!.Value.Text, StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.ToSetextHeading("### H3\n", 0));
        Assert.Null(MarkdownEditing.ToSetextHeading("Title\n=====\n", 0));

        var h2 = MarkdownEditing.ToSetextHeading("## Sub\n", 0);
        Assert.NotNull(h2);
        Assert.StartsWith("Sub\n---", h2!.Value.Text, StringComparison.Ordinal);

        var yaml = "---\ntitle: A\ntags: inbox\n---\n# Note\n";
        var withoutTags = FrontMatter.RemoveKey(yaml, "tags");
        Assert.Contains("title: A", withoutTags, StringComparison.Ordinal);
        Assert.DoesNotContain("tags:", withoutTags, StringComparison.Ordinal);
        var stripped = FrontMatter.RemoveKey(withoutTags, "title");
        Assert.Equal("# Note\n", stripped);
        Assert.Equal(yaml, FrontMatter.RemoveKey(yaml, "missing"));

        var table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n";
        var tsv = MarkdownEditing.TableToDelimited(table, 0, '\t');
        Assert.NotNull(tsv);
        Assert.Contains("A\tB", tsv, StringComparison.Ordinal);
        Assert.Contains("1\t2", tsv, StringComparison.Ordinal);
    }

    [Fact]
    public void Setext_Details_TableHtml_YamlRename_Fixme_And_NumStat()
    {
        var setext = MarkdownEditing.ToSetextHeading("# Title\n\nbody\n", 0);
        Assert.NotNull(setext);
        var atx = MarkdownEditing.FromSetextHeading(setext!.Value.Text, 0);
        Assert.NotNull(atx);
        Assert.StartsWith("# Title", atx!.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("=====", atx.Value.Text, StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.FromSetextHeading("# Title\n", 0));

        var wrapped = MarkdownEditing.WrapDetails("hello", 0, 5, "Tip");
        var unwrapped = MarkdownEditing.UnwrapDetails(wrapped.Text, 0);
        Assert.NotNull(unwrapped);
        Assert.Contains("hello", unwrapped!.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<details>", unwrapped.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<summary>", unwrapped.Value.Text, StringComparison.Ordinal);

        var yaml = "---\ntitle: A\ntags: inbox\n---\n# Note\n";
        var renamed = FrontMatter.RenameKey(yaml, "tags", "topics");
        Assert.Contains("topics: inbox", renamed, StringComparison.Ordinal);
        Assert.DoesNotContain("tags:", renamed, StringComparison.Ordinal);
        Assert.Equal(yaml, FrontMatter.RenameKey(yaml, "tags", "title"));
        Assert.Equal(yaml, FrontMatter.RenameKey(yaml, "missing", "topics"));

        var table = "| A | B |\n| --- | --- |\n| 1 | 22 |\n";
        var html = MarkdownEditing.TableToHtml(table, 0);
        Assert.NotNull(html);
        Assert.Contains("<th>A</th>", html, StringComparison.Ordinal);
        Assert.Contains("<td>22</td>", html, StringComparison.Ordinal);
        var formatted = MarkdownEditing.FormatTable("|A|B|\n|---|---|\n|1|22|\n", 0, 0);
        Assert.NotNull(formatted);
        Assert.Contains("| A ", formatted!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("| 22", formatted.Value.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Quotes_Lists_Description_Diff_Details_And_Setext_Query()
    {
        var nested = MarkdownEditing.NestQuote("said\n", 0, 0);
        Assert.StartsWith("> said", nested.Text, StringComparison.Ordinal);
        var unnested = MarkdownEditing.UnnestQuote(nested.Text, 0, 0);
        Assert.StartsWith("said", unnested.Text, StringComparison.Ordinal);

        var sorted = MarkdownEditing.SortListItems("- zeta\n- Alpha\n- beta\n", 0, 0);
        Assert.NotNull(sorted);
        var sortedLines = sorted!.Value.Text.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        Assert.Contains("Alpha", sortedLines[0], StringComparison.Ordinal);
        Assert.Contains("beta", sortedLines[1], StringComparison.Ordinal);
        Assert.Contains("zeta", sortedLines[2], StringComparison.Ordinal);

        var reversed = MarkdownEditing.ReverseSelectedLines("a\nb\nc\n", 0, 5);
        Assert.StartsWith("c", reversed.Text, StringComparison.Ordinal);

        var described = FrontMatter.EnsureDescription("# Title\n\nHello world from the vault.\n");
        Assert.Contains("description: Hello world from the vault.", described, StringComparison.Ordinal);
        Assert.Equal(described, FrontMatter.EnsureDescription(described));

        Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo("patch"));
        var tokens = CodeTokenizer.Tokenize("--- a\n+++ b\n+added\n-removed\n", "diff");
        Assert.Contains(tokens, token => token.Kind == CodeTokenKind.Keyword);
        Assert.Contains(tokens, token => token.Kind == CodeTokenKind.TypeName);
        Assert.Contains(tokens, token => token.Kind == CodeTokenKind.Comment);
    }

    [Fact]
    public void Lists_Status_Tables_Comments_Ends_And_GitNameStatus()
    {
        var moved = MarkdownEditing.MoveListItem("- a\n- b\n- c\n", 0, 0, 1);
        Assert.NotNull(moved);
        Assert.StartsWith("- b\n- a\n- c", moved!.Value.Text.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
        var deleted = MarkdownEditing.DeleteListItem("- a\n- b\n", 0, 0);
        Assert.NotNull(deleted);
        Assert.StartsWith("- b", deleted!.Value.Text.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.DeleteListItem("plain\n", 0, 0));

        var status = FrontMatter.EnsureStatus("# Note\n");
        Assert.Contains("status: draft", status, StringComparison.Ordinal);
        Assert.Equal(status, FrontMatter.EnsureStatus(status, "published"));
        var custom = FrontMatter.EnsureStatus("# Note\n", "wip");
        Assert.Contains("status: wip", custom, StringComparison.Ordinal);

        Assert.Null(MkTeX.MathEngine.Layout(@"\wedge").Error);
        Assert.Null(MkTeX.MathEngine.Layout(@"\therefore").Error);
        Assert.Equal(LanguageId.CSharp, LanguageCatalog.FromInfo("swift"));
        Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo("status"));
        Assert.Equal(LanguageId.Java, LanguageCatalog.FromInfo("dart"));
    }

    [Fact]
    public void Indent_Callout_Author_Block_Images_Reflog_And_Numeric_Query()
    {
        var indented = MarkdownEditing.IndentList("- a\n- b\n", 0, 0);
        Assert.NotNull(indented);
        Assert.StartsWith("  - a\n  - b", indented!.Value.Text.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
        var outdented = MarkdownEditing.OutdentList(indented.Value.Text, 0, 0);
        Assert.NotNull(outdented);
        Assert.StartsWith("- a\n- b", outdented!.Value.Text.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.IndentList("plain\n", 0, 0));

        var callout = MarkdownEditing.QuoteToCallout("> said\n", 0, 0);
        Assert.NotNull(callout);
        Assert.Contains(":::info", callout!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("said", callout.Value.Text, StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.QuoteToCallout("plain\n", 0, 0));

        var authored = FrontMatter.EnsureAuthor("# Note\n", "Marco");
        Assert.Contains("author: Marco", authored, StringComparison.Ordinal);
        Assert.Equal(authored, FrontMatter.EnsureAuthor(authored, "Other"));
        var css = FrontMatter.EnsureCssclass("# Note\n", "wide");
        Assert.Contains("cssclass:", css, StringComparison.Ordinal);
        Assert.Contains("wide", css, StringComparison.Ordinal);
        Assert.Equal(css, FrontMatter.EnsureCssclass(css, "Wide"));

        Assert.Equal(LanguageId.Rust, LanguageCatalog.FromInfo("zig"));
        Assert.Equal(LanguageId.Bash, LanguageCatalog.FromInfo("cmake"));
        Assert.Equal(LanguageId.CSharp, LanguageCatalog.FromInfo("protobuf"));
        Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo("reflog"));
    }

    [Fact]
    public void Callout_Tasks_Lang_Stash_Hr_And_Duplicate_Blocks()
    {
        var quoted = MarkdownEditing.CalloutToQuote(":::info\nsaid\n:::\n", 0, 0);
        Assert.NotNull(quoted);
        Assert.Contains("> said", quoted!.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(":::", quoted.Value.Text, StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.CalloutToQuote("plain\n", 0, 0));
        Assert.Null(MarkdownEditing.UnwrapCallout("plain\n", 0, 0));

        var tasks = MarkdownEditing.LinesToTaskList("hello\nworld\n", 0, 12);
        Assert.NotNull(tasks);
        Assert.Contains("- [ ] hello", tasks!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("- [ ] world", tasks.Value.Text, StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.LinesToTaskList("- [ ] foo\n", 0, 0));
        var fromList = MarkdownEditing.LinesToTaskList("- a\n", 0, 0);
        Assert.NotNull(fromList);
        Assert.Contains("- [ ] a", fromList!.Value.Text, StringComparison.Ordinal);
        var fromOrdered = MarkdownEditing.LinesToTaskList("1. [x] done\n", 0, 0);
        Assert.NotNull(fromOrdered);
        Assert.Contains("- [x] done", fromOrdered!.Value.Text, StringComparison.Ordinal);

        var sentence = MarkdownEditing.SentenceCase("hello world. next", 0, "hello world. next".Length);
        Assert.Equal("Hello world. Next", sentence.Text);

        var lang = FrontMatter.EnsureLang("# Note\n", "it");
        Assert.Contains("lang: it", lang, StringComparison.Ordinal);
        Assert.Equal(lang, FrontMatter.EnsureLang(lang, "en"));
        var typed = FrontMatter.EnsureType("# Note\n", "note");
        Assert.Contains("type: note", typed, StringComparison.Ordinal);
        Assert.Equal(typed, FrontMatter.EnsureType(typed, "wiki"));

        Assert.Equal(LanguageId.Xml, LanguageCatalog.FromInfo("svelte"));
        Assert.Equal(LanguageId.Xml, LanguageCatalog.FromInfo("astro"));
        Assert.Equal(LanguageId.Yaml, LanguageCatalog.FromInfo("terraform"));
        Assert.Equal(LanguageId.Yaml, LanguageCatalog.FromInfo("hcl"));
        Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo("stash"));
    }

    [Fact]
    public void Dataview_Or_In_Deployment_BlockRefs_Tags_And_Yaml_Project()
    {
        var stripped = MarkdownEditing.TaskListToLines("- [ ] hello\n- [x] done\nplain\n", 0, 0);
        Assert.NotNull(stripped);
        Assert.StartsWith("hello", stripped!.Value.Text, StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.TaskListToLines("plain\n", 0, 0));

        var project = FrontMatter.EnsureProject("# Note\n", "vault");
        Assert.Contains("project: vault", project, StringComparison.Ordinal);
        Assert.Equal(project, FrontMatter.EnsureProject(project, "other"));
        var priority = FrontMatter.EnsurePriority("# Note\n", "5");
        Assert.Contains("priority: 5", priority, StringComparison.Ordinal);
        var sorted = FrontMatter.SortKeys("---\nz: 1\na: 2\n---\nbody\n");
        var aAt = sorted.IndexOf("a:", StringComparison.Ordinal);
        var zAt = sorted.IndexOf("z:", StringComparison.Ordinal);
        Assert.True(aAt >= 0 && zAt > aAt);

        Assert.True(PlantUmlParser.TryParse("artifact App\nnode Server\n[App] --> [Server]\n", out var deploy));
        Assert.Contains(deploy.Nodes, node => node.Label.Contains("App", StringComparison.Ordinal));
        Assert.Equal(GraphKind.Flow, deploy.Kind);
        var sample = MarkdownEditing.InsertMermaid("", 0, 0, "deployment");
        Assert.Contains("artifact App", sample.Text, StringComparison.Ordinal);

        Assert.Null(MkTeX.MathEngine.Layout("\\iota").Error);
        Assert.Null(MkTeX.MathEngine.Layout("\\leftrightarrow").Error);
        Assert.Equal(LanguageId.Markdown, LanguageCatalog.FromInfo("mdx"));
        Assert.Equal(LanguageId.Bash, LanguageCatalog.FromInfo("nix"));
        Assert.Equal(LanguageId.CSharp, LanguageCatalog.FromInfo("prisma"));
        Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo("tags"));
    }

    [Fact]
    public void Empty_Embeds_Callout_BlockIds_Branches_And_Mindmap()
    {
        var cycled = MarkdownEditing.CycleCalloutKind(":::info\nsaid\n:::\n", 0, 0);
        Assert.NotNull(cycled);
        Assert.Contains(":::warning", cycled!.Value.Text, StringComparison.Ordinal);
        var ids = MarkdownEditing.AssignMissingBlockIds("# Hello\n# Other\n");
        Assert.NotNull(ids);
        Assert.Contains("^hello", ids!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("^other", ids.Value.Text, StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.AssignMissingBlockIds("# Hello ^hello\n"));

        var series = FrontMatter.EnsureSeries("# Note\n", "alpha");
        Assert.Contains("series: alpha", series, StringComparison.Ordinal);
        Assert.Equal(series, FrontMatter.EnsureSeries(series, "beta"));
        var license = FrontMatter.EnsureLicense("# Note\n", "MIT");
        Assert.Contains("license: MIT", license, StringComparison.Ordinal);
        var source = FrontMatter.EnsureSource("# Note\n", "https://example.com");
        Assert.Contains("source: https://example.com", source, StringComparison.Ordinal);

        var mind = DiagramAssert.Renders("mindmap\n  root((Idea))\n    Topic\n    Other\n", MkMermaid.DiagramKind.Mindmap);
        Assert.Contains("Idea", mind);
        Assert.Contains("Other", mind);
    }

    [Fact]
    public void Regex_Descriptions_Worktrees_GitGraph_And_Edits()
    {
        var duplicated = MarkdownEditing.DuplicateLine("a\nb\n", 0, 0);
        Assert.Contains("a\na\n", duplicated.Text, StringComparison.Ordinal);
        var callout = MarkdownEditing.InsertCallout("body", 0, 4, "tip");
        Assert.Contains(":::tip", callout.Text, StringComparison.Ordinal);
        Assert.Contains("body", callout.Text, StringComparison.Ordinal);
        var stripped = MarkdownEditing.StripBlockIds("# Hello ^hello\ncode\n");
        Assert.NotNull(stripped);
        Assert.Contains("# Hello\n", stripped!.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("^hello", stripped.Value.Text, StringComparison.Ordinal);

        var cover = FrontMatter.EnsureCover("# Note\n", "cover.png");
        Assert.Contains("cover: cover.png", cover, StringComparison.Ordinal);
        Assert.Equal(cover, FrontMatter.EnsureCover(cover, "other.png"));
        var canonical = FrontMatter.EnsureCanonical("# Note\n", "https://example.com/note");
        Assert.Contains("canonical: https://example.com/note", canonical, StringComparison.Ordinal);
        var keywords = FrontMatter.EnsureKeywords("# Note\n", "alpha");
        Assert.Contains("keywords:", keywords, StringComparison.Ordinal);
        Assert.Contains("alpha", keywords, StringComparison.Ordinal);
        Assert.Equal(keywords, FrontMatter.EnsureKeywords(keywords, "ALPHA"));

        var graph = DiagramAssert.Renders("gitGraph\n    commit\n    commit id: \"A\"\n    commit id: \"B\"\n", MkMermaid.DiagramKind.GitGraph);
        Assert.Contains("A", graph);
        Assert.Contains("B", graph);
    }

    [Fact]
    public void Between_Cover_Submodules_Timeline_And_Bullets()
    {
        var cycled = MarkdownEditing.CycleBulletMarker("- a\n* b\n", 0, 0);
        Assert.NotNull(cycled);
        Assert.StartsWith("* a\n", cycled!.Value.Text);

        var subtitle = FrontMatter.EnsureSubtitle("# Note\n", "Lead");
        Assert.Contains("subtitle: Lead", subtitle, StringComparison.Ordinal);
        Assert.Equal(subtitle, FrontMatter.EnsureSubtitle(subtitle, "Other"));
        var category = FrontMatter.EnsureCategory("# Note\n", "wiki");
        Assert.Contains("category: wiki", category, StringComparison.Ordinal);
        var version = FrontMatter.EnsureVersion("# Note\n");
        Assert.Contains("version: 1.0.0", version, StringComparison.Ordinal);

        var timeline = DiagramAssert.Renders("timeline\n    title History\n    2020 : Start\n    2024 : Now\n", MkMermaid.DiagramKind.Timeline);
        Assert.Contains("Start", timeline);
    }

    [Fact]
    public void Number_Date_Config_Journey_Unwrap_And_Comments()
    {
        var fenced = "```csharp\nx\n```\n";
        var unwrapped = MarkdownEditing.UnwrapFence(fenced, 12, 0);
        Assert.NotNull(unwrapped);
        Assert.Contains("x", unwrapped!.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("```", unwrapped.Value.Text, StringComparison.Ordinal);

        var comments = MarkdownEditing.StripHtmlComments("hi <!-- secret --> there\n```\n<!-- keep -->\n```\n");
        Assert.NotNull(comments);
        Assert.Contains("hi", comments!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("there", comments.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", comments.Value.Text, StringComparison.Ordinal);
        Assert.Contains("keep", comments.Value.Text, StringComparison.Ordinal);

        var publisher = FrontMatter.EnsurePublisher("# Note\n", "House");
        Assert.Contains("publisher: House", publisher, StringComparison.Ordinal);
        Assert.Equal(publisher, FrontMatter.EnsurePublisher(publisher, "Other"));
        var audience = FrontMatter.EnsureAudience("# Note\n", "dev");
        Assert.Contains("audience: dev", audience, StringComparison.Ordinal);
        var copyright = FrontMatter.EnsureCopyright("# Note\n");
        Assert.Contains("copyright: All rights reserved", copyright, StringComparison.Ordinal);

        var journey = DiagramAssert.Renders("journey\n    title Day\n    section Home\n      Wake: 5: Me\n      Coffee: 3: Me\n", MkMermaid.DiagramKind.Journey);
        Assert.Contains(journey, t => t.Contains("Wake", StringComparison.Ordinal));
    }

    [Fact]
    public void True_False_Quadrant_Shortlog_Ignore_And_Yaml()
    {
        var fenced = "```csharp\nx\n```\n";
        var language = MarkdownEditing.SetFenceLanguage(fenced, 12, "python");
        Assert.NotNull(language);
        Assert.Contains("```python", language!.Value.Text, StringComparison.Ordinal);

        var emptied = FrontMatter.StripEmptyKeys("---\ntitle: x\nstatus:\n---\n# H\n");
        Assert.Contains("title: x", emptied, StringComparison.Ordinal);
        Assert.DoesNotContain("status:", emptied, StringComparison.Ordinal);
        var summary = FrontMatter.EnsureSummary("# Note\n", "Brief");
        Assert.Contains("summary: Brief", summary, StringComparison.Ordinal);
        var location = FrontMatter.EnsureLocation("# Note\n", "Rome");
        Assert.Contains("location: Rome", location, StringComparison.Ordinal);
        var revision = FrontMatter.EnsureRevision("# Note\n");
        Assert.Contains("revision: 1", revision, StringComparison.Ordinal);

        var quadrant = DiagramAssert.Renders("quadrantChart\n    title Reach\n    Campaign A: [0.3, 0.6]\n    Campaign B: [0.45, 0.23]\n", MkMermaid.DiagramKind.Quadrant);
        Assert.Contains("Campaign A", quadrant);
    }

    [Fact]
    public void Url_Sankey_Cherry_Hooks_And_Yaml()
    {
        Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo("cherry"));
        Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo("hooks"));

        var subject = FrontMatter.EnsureSubject("# Note\n", "Inbox");
        Assert.Contains("subject: Inbox", subject, StringComparison.Ordinal);
        var organization = FrontMatter.EnsureOrganization("# Note\n", "Acme");
        Assert.Contains("organization: Acme", organization, StringComparison.Ordinal);
        var identifier = FrontMatter.EnsureIdentifier("# Note\n", "ISBN-1");
        Assert.Contains("identifier: ISBN-1", identifier, StringComparison.Ordinal);

        var sankey = DiagramAssert.Renders("sankey-beta\nA,B,10\nB,C,5\n", MkMermaid.DiagramKind.Sankey);
        Assert.Contains(sankey, t => t.StartsWith("A", StringComparison.Ordinal));

        var mermaid = MarkdownEditing.InsertMermaid("", 0, 0, "sankey");
        Assert.Contains("sankey-beta", mermaid.Text, StringComparison.Ordinal);
    }
}
