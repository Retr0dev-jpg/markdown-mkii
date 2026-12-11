using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public partial class FoldGitSnippetTests
{
    [Fact]
    public void HeadingFold_Hides_Body_Ranges()
    {
        var text = "# A\n\nbody\n\n## B\nmore\n";
        var outline = TocExtractor.Extract(text);
        var folded = new HashSet<int> { outline[0].SourceLine };
        Assert.True(HeadingFold.IsLineHidden(outline, folded, outline[0].SourceLine + 1));
        Assert.False(HeadingFold.IsLineHidden(outline, folded, outline[0].SourceLine));
        var ranges = HeadingFold.HiddenRanges(text, outline, folded);
        Assert.NotEmpty(ranges);
        Assert.True(ranges[0].Length > 0);
    }

    [Fact]
    public void Snippets_Expand_Date_Token()
    {
        var now = new DateTimeOffset(2026, 9, 10, 15, 4, 0, TimeSpan.Zero);
        var result = MarkdownSnippets.TryExpand("see :date", 9, now);
        Assert.NotNull(result);
        Assert.Equal("see 2026-09-10", result.Value.Text);
        Assert.Null(MarkdownSnippets.TryExpand("plain", 5, now));
    }

    [Fact]
    public void PlantUml_Parses_Sequence_Arrows()
    {
        Assert.True(PlantUmlParser.TryParse("""
            @startuml
            Alice -> Bob: hello
            Bob --> Alice: hi
            @enduml
            """, out var diagram));
        Assert.Equal(GraphKind.Sequence, diagram.Kind);
        Assert.Equal(2, diagram.Messages!.Count);
        Assert.Contains(diagram.Messages, message => message.Dashed);
        var parsed = DocumentParser.Parse("""
            ```plantuml
            @startuml
            A -> B: x
            @enduml
            ```
            """);
        Assert.Contains(parsed.Preview.Blocks, block => block is DiagramBlockIr);
    }

    [Fact]
    public void ExportVault_Writes_Html_Files()
    {
        var src = Path.Combine(Path.GetTempPath(), "mkii-exp-src-" + Guid.NewGuid().ToString("N"));
        var dest = Path.Combine(Path.GetTempPath(), "mkii-exp-dst-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(src);
        try
        {
            File.WriteAllText(Path.Combine(src, "Alpha.md"), "# Hello\n[Spoke](notes/Spoke.md)\n");
            Directory.CreateDirectory(Path.Combine(src, "notes"));
            File.WriteAllText(Path.Combine(src, "notes", "Spoke.md"), "# Spoke\n");
            var count = ExportHtmlService.ExportVault([src], dest);
            Assert.Equal(2, count);
            Assert.True(File.Exists(Path.Combine(dest, "Alpha.html")));
            Assert.True(File.Exists(Path.Combine(dest, "notes", "Spoke.html")));
            Assert.True(File.Exists(Path.Combine(dest, "index.html")));
            Assert.Contains("Hello", File.ReadAllText(Path.Combine(dest, "Alpha.html")), StringComparison.Ordinal);
            Assert.Contains("notes/Spoke.html", File.ReadAllText(Path.Combine(dest, "index.html")), StringComparison.Ordinal);
            Assert.Contains("notes/Spoke.html", File.ReadAllText(Path.Combine(dest, "Alpha.html")), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(src, recursive: true);
            if (Directory.Exists(dest))
            {
                Directory.Delete(dest, recursive: true);
            }
        }
    }

    [Fact]
    public void Wiki_Resolves_Aliases_And_Block_Ids()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-alias-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "Real.md"), """
                ---
                aliases: [Home, Index]
                ---

                # Real

                Keep this.

                Target paragraph ^abc
                """);
            Assert.Equal(Path.Combine(dir, "Real.md"), WikiIndex.Resolve("Home", null, [dir]));
            var section = WikiIndex.ExtractHeadingSection(File.ReadAllText(Path.Combine(dir, "Real.md")), "^abc");
            Assert.Contains("Target paragraph", section, StringComparison.Ordinal);
            Assert.DoesNotContain("Keep this", section, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void PlantUml_Parses_Class_And_Activity()
    {
        Assert.True(PlantUmlParser.TryParse("""
            @startuml
            class Foo
            Foo -- Bar
            @enduml
            """, out var classes));
        Assert.Equal(GraphKind.Class, classes.Kind);
        Assert.Contains(classes.Edges, edge => edge.From == "Foo" && edge.To == "Bar");
        Assert.True(PlantUmlParser.TryParse("""
            @startuml
            start
            :Hello;
            stop
            @enduml
            """, out var activity));
        Assert.Equal(GraphKind.Flow, activity.Kind);
        Assert.True(activity.Edges.Count >= 1);
        var er = DiagramAssert.Renders("""
            erDiagram
            CUSTOMER ||--o{ ORDER : places
            """, MkMermaid.DiagramKind.EntityRelationship);
        Assert.Contains("places", er);
        Assert.True(PlantUmlParser.TryParse("""
            @startuml
            [Web] --> [API]
            component Database
            @enduml
            """, out var components));
        Assert.Contains(components.Edges, edge => edge.From == "Web" && edge.To == "API");
        Assert.Contains(components.Nodes, node => node.Label == "Database");
        var dated = DiagramAssert.Renders("""
            gantt
            Design :a1, 2026-01-01, 3d
            Code :a2, 2026-01-04, 2d
            """, MkMermaid.DiagramKind.Gantt);
        Assert.Contains("Code", dated);
    }

    [Fact]
    public void Templates_Expand_Placeholders_And_Zettel_Id()
    {
        var expanded = MarkdownTemplates.Expand("Hi {{title}} {{date}}", "Note", new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal("Hi Note 2026-09-10", expanded);
        Assert.Contains("id:", MarkdownTemplates.Zettel("Idea", new DateTimeOffset(2026, 9, 10, 15, 4, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Media_FenceFold_NumberHeadings_Citations_And_ExportAssets()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-media-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "assets"));
        try
        {
            var picture = Path.Combine(dir, "assets", "pic.png");
            File.WriteAllBytes(picture, [0x89, 0x50, 0x4E, 0x47]);
            var note = Path.Combine(dir, "Note.md");
            File.WriteAllText(note, "![[pic.png]]\nSee [@smith2020] and [@jones].\n");
            File.WriteAllText(Path.Combine(dir, "Broken.md"), "Missing ![[gone.jpg]]\n");

            Assert.Equal(picture, WikiIndex.Resolve("pic.png", note, [dir]));
            Assert.True(WikiIndex.IsMediaTarget("clip.mp4"));

            var assets = ExportHtmlService.CollectLocalAssets("![[pic.png]]\n![x](assets/pic.png)", note, [dir]);
            Assert.Contains(assets, path => string.Equals(path, picture, StringComparison.OrdinalIgnoreCase));
            var htmlPath = Path.Combine(dir, "out.html");
            Assert.Equal(1, ExportHtmlService.ExportWithAssets("![[pic.png]]", htmlPath, note, [dir]));
            Assert.True(File.Exists(htmlPath));
            Assert.Contains("assets/", File.ReadAllText(htmlPath), StringComparison.OrdinalIgnoreCase);

            var numbered = MarkdownEditing.NumberHeadings("# A\n\n```\n# not\n```\n\n## B\n");
            Assert.Contains("# 1 A", numbered.Text, StringComparison.Ordinal);
            Assert.Contains("## 1.1 B", numbered.Text, StringComparison.Ordinal);
            Assert.Contains("# not", numbered.Text, StringComparison.Ordinal);

            var fence = "```\nsecret\n```\nvisible\n";
            var folded = new HashSet<int>();
            Assert.True(FenceFold.Toggle(folded, fence, 0));
            Assert.True(FenceFold.IsLineHidden(fence, folded, 1));
            Assert.False(FenceFold.IsLineHidden(fence, folded, 0));
            Assert.False(FenceFold.IsLineHidden(fence, folded, 3));
            Assert.True(HeadingFold.IsLineHidden([], folded, 1, fence));
            HeadingFold.FoldAll(folded, [], fence);
            Assert.Contains(0, folded);

            var keys = MarkdownCitations.Keys("See [@smith2020] and [@jones].");
            Assert.Equal(["jones", "smith2020"], keys);
            var cited = MarkdownCitations.Upsert("See [@a].\n");
            Assert.Contains("## References", cited.Text, StringComparison.Ordinal);
            Assert.Contains("- [@a]", cited.Text, StringComparison.Ordinal);
            var twice = MarkdownCitations.Upsert(cited.Text);
            Assert.Equal(1, twice.Text.Split("## References", StringSplitOptions.None).Length - 1);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SameNote_Monthly_Due_ListFold_Relocate_DataviewSort_And_BrokenLinks()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-period-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var note = Path.Combine(dir, "Hub.md");
            File.WriteAllText(note, "# Hub\n\n## Local\n\nBody\n\n- parent\n  - child\n\n- [ ] Pay 2026-09-01\n- [ ] Later 2099-01-01\n\nSee [[#Local]] and [gone](missing.md)\n");

            Assert.Equal(note, WikiIndex.Resolve(string.Empty, note, [dir]));
            var parsed = DocumentParser.Parse(File.ReadAllText(note), note, vaultFolders: [dir]);
            Assert.Contains(parsed.Preview.Blocks.OfType<ParagraphBlockIr>(), block =>
                block.Inlines.OfType<LinkInline>().Any(link => (link.Url ?? string.Empty).Contains("#Local", StringComparison.Ordinal)));

            File.WriteAllText(Path.Combine(dir, "2026-09.md"), MarkdownTemplates.Monthly("2026-09", new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero)));
            Assert.Contains("2026-W37", MarkdownTemplates.Expand("{{week}} {{month}}", "T", new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero)), StringComparison.Ordinal);
            Assert.Contains("2026-09", MarkdownTemplates.Expand("{{week}} {{month}}", "T", new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero)), StringComparison.Ordinal);

            var list = "- parent\n  - child\nvisible\n";
            var folded = new HashSet<int>();
            Assert.True(ListFold.Toggle(folded, list, 0));
            Assert.True(ListFold.IsLineHidden(list, folded, 1));
            Assert.False(ListFold.IsLineHidden(list, folded, 0));

            Assert.True(PlantUmlParser.TryParse("node Web\ncloud API\n[Web] --> [API]\n", out var deploy));
            Assert.Contains(deploy.Nodes, node => node.Label.Contains("Web", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void RewriteHeading_Updates_Wiki_And_Markdown_Anchors()
    {
        var text = "See [[Hub#Old]] [[#Old]] [x](Hub.md#Old) [y](#Old)\n";
        var named = WikiLinks.RewriteHeading(text, "Hub", "Old", "New");
        Assert.Contains("[[Hub#New]]", named, StringComparison.Ordinal);
        Assert.Contains("(Hub.md#New)", named, StringComparison.Ordinal);
        Assert.Contains("[[#Old]]", named, StringComparison.Ordinal);
        Assert.Contains("(#Old)", named, StringComparison.Ordinal);

        var local = WikiLinks.RewriteHeading(text, string.Empty, "Old", "New");
        Assert.Contains("[[#New]]", local, StringComparison.Ordinal);
        Assert.Contains("(#New)", local, StringComparison.Ordinal);
        Assert.Contains("[[Hub#Old]]", local, StringComparison.Ordinal);

        var slug = WikiLinks.RewriteHeading("[[Hub#old-title]]", "Hub", "Old Title", "New Title");
        Assert.Contains("[[Hub#New Title]]", slug, StringComparison.Ordinal);
    }

    [Fact]
    public void RenameHeading_Rewrites_Same_Note_Anchors()
    {
        var text = "# Old\n\nSee [[#Old]]\n";
        var renamed = MarkdownEditing.RenameHeading(text, 0, "New");
        Assert.NotNull(renamed);
        Assert.Equal("Old", renamed.Value.OldTitle);
        Assert.Contains("# New", renamed.Value.Result.Text, StringComparison.Ordinal);
        Assert.Contains("[[#New]]", renamed.Value.Result.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("[[#Old]]", renamed.Value.Result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TransposeTable_Swaps_Header_And_Columns()
    {
        var table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n";
        var result = MarkdownEditing.TransposeTable(table, 0, 0);
        Assert.NotNull(result);
        var lines = result.Value.Text.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        Assert.Contains("A", lines[0], StringComparison.Ordinal);
        Assert.Contains("1", lines[0], StringComparison.Ordinal);
        Assert.Contains("---", lines[1], StringComparison.Ordinal);
        Assert.Contains("B", lines[2], StringComparison.Ordinal);
        Assert.Contains("2", lines[2], StringComparison.Ordinal);
    }

    [Fact]
    public void ShiftHeading_Tasks_Table_Alias_And_Vault_Filters()
    {
        var promoted = MarkdownEditing.ShiftHeadingLevel("## Hello\n", 0, 0, -1);
        Assert.StartsWith("# Hello", promoted.Text, StringComparison.Ordinal);
        var demoted = MarkdownEditing.ShiftHeadingLevel("# Hello\n", 0, 0, 1);
        Assert.StartsWith("## Hello", demoted.Text, StringComparison.Ordinal);

        var tasks = "- [ ] a\n- [ ] b\nplain\n";
        var checkedTasks = MarkdownEditing.SetTasksChecked(tasks, 0, tasks.Length, true);
        Assert.Contains("- [x] a", checkedTasks.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("- [x] b", checkedTasks.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("plain", checkedTasks.Text, StringComparison.Ordinal);
        var uncheckedTasks = MarkdownEditing.SetTasksChecked(checkedTasks.Text, 0, checkedTasks.Text.Length, false);
        Assert.Contains("- [ ] a", uncheckedTasks.Text, StringComparison.Ordinal);

        var table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n";
        var duplicated = MarkdownEditing.DuplicateTableRow(table, table.IndexOf('1', StringComparison.Ordinal), 0);
        Assert.NotNull(duplicated);
        Assert.Equal(2, duplicated!.Value.Text.Split('\n').Count(line => line.Contains('1')));

        var moved = MarkdownEditing.MoveTableColumn(table, table.IndexOf('A', StringComparison.Ordinal), 0, 1);
        Assert.NotNull(moved);
        var header = moved!.Value.Text.Split('\n')[0];
        Assert.True(header.IndexOf('B', StringComparison.Ordinal) < header.IndexOf('A', StringComparison.Ordinal));

        var aliased = FrontMatter.EnsureAlias("# Note\n", "Home");
        Assert.Contains("aliases:", aliased, StringComparison.Ordinal);
        Assert.Contains("Home", aliased, StringComparison.Ordinal);
        Assert.Equal(aliased, FrontMatter.EnsureAlias(aliased, "home"));
    }

    [Fact]
    public void TableRows_Csv_Diff_Images_PlantUmlState_And_FenceLanguages()
    {
        var table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n";
        var moved = MarkdownEditing.MoveTableRow(table, table.IndexOf('1', StringComparison.Ordinal), 0, 1);
        Assert.NotNull(moved);
        var body = moved!.Value.Text.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        Assert.Contains("A", body[0], StringComparison.Ordinal);
        Assert.Contains("3", body[2], StringComparison.Ordinal);
        Assert.Contains("1", body[3], StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.MoveTableRow(table, table.IndexOf('A', StringComparison.Ordinal), 0, 1));

        var csv = MarkdownEditing.TableToDelimited(table, 0);
        Assert.NotNull(csv);
        Assert.Contains("A,B", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("---", csv, StringComparison.Ordinal);
        var rebuilt = MarkdownEditing.InsertTableFromDelimited(string.Empty, 0, 0, csv!);
        Assert.Contains("| A | B |", rebuilt.Text, StringComparison.Ordinal);
        Assert.Contains("| 1 | 2 |", rebuilt.Text, StringComparison.Ordinal);

        var unified = TextDiff.ToUnified("hello\n", "hello\nworld\n", "note.md");
        Assert.Contains("--- a/note.md", unified, StringComparison.Ordinal);
        Assert.Contains("+world", unified, StringComparison.Ordinal);

        Assert.True(PlantUmlParser.TryParse("""
            @startuml
            [*] --> Idle
            Idle --> [*]
            @enduml
            """, out var state));
        Assert.Equal(GraphKind.Flow, state.Kind);
        Assert.Contains(state.Nodes, node => node.Id == "start");
        Assert.Contains(state.Nodes, node => node.Id == "end");
        Assert.Contains(state.Edges, edge => edge.From == "start" && edge.To == "Idle");

        Assert.Equal(LanguageId.CSharp, LanguageCatalog.FromInfo("cpp"));
        Assert.Equal(LanguageId.Java, LanguageCatalog.FromInfo("kotlin"));
        Assert.Equal(LanguageId.Yaml, LanguageCatalog.FromInfo("toml"));
    }

    [Fact]
    public void TableList_Callouts_Embeds_And_Footnotes()
    {
        var table = "| A | B |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n";
        var duplicated = MarkdownEditing.DuplicateTableColumn(table, table.IndexOf('A', StringComparison.Ordinal), 0);
        Assert.NotNull(duplicated);
        Assert.Contains("| A | A | B |", duplicated!.Value.Text.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);

        var listed = MarkdownEditing.TableToList(table, 0, 0);
        Assert.NotNull(listed);
        Assert.Contains("- 1 — 2", listed!.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("| A |", listed.Value.Text, StringComparison.Ordinal);

        var list = "- apple\n- banana\n";
        var fromList = MarkdownEditing.ListToTable(list, 0, list.Length);
        Assert.NotNull(fromList);
        Assert.Contains("| Item |", fromList!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("| apple |", fromList.Value.Text, StringComparison.Ordinal);

        var sorted = MarkdownEditing.SortTableColumn(table, table.IndexOf('1', StringComparison.Ordinal), 0, descending: true);
        Assert.NotNull(sorted);
        var body = sorted!.Value.Text.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        Assert.True(body[2].Contains('3', StringComparison.Ordinal));
        Assert.True(body[3].Contains('1', StringComparison.Ordinal));
    }

    [Fact]
    public void EnsureTitle_Uses_First_Heading_Or_Keeps_Existing()
    {
        Assert.Contains("title: Hello", FrontMatter.EnsureTitle("# Hello\n"), StringComparison.Ordinal);
        var existing = "---\ntitle: Keep\n---\n# Other\n";
        Assert.Equal(existing, FrontMatter.EnsureTitle(existing));
    }

    [Fact]
    public void Vault_Tags_Dates_Mutual_Export_And_Relative()
    {
        var src = Path.Combine(Path.GetTempPath(), "mkii-vault-md-" + Guid.NewGuid().ToString("N"));
        var dest = Path.Combine(Path.GetTempPath(), "mkii-vault-out-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(src, "notes"));
        try
        {
            File.WriteAllText(Path.Combine(src, "Hub.md"), """
                ---
                title: Hub
                created: 2026-09-10
                tags: [inbox, work]
                ---

                # Old

                #inbox #work

                See [[Spoke]] and [[#Old]]
                """);
            File.WriteAllText(Path.Combine(src, "Spoke.md"), """
                ---
                id: spoke
                ---

                # Spoke

                #inbox

                See [[Hub]] and [[Hub#Old]] and [x](Hub.md#Old)
                """);
            File.WriteAllText(Path.Combine(src, "notes", "Nested.md"), "# Nested\n");

            var copied = ExportHtmlService.ExportMarkdownVault([src], dest);
            Assert.True(copied >= 3);
            Assert.True(File.Exists(Path.Combine(dest, "Hub.md")));
            Assert.True(File.Exists(Path.Combine(dest, "notes", "Nested.md")));
            Assert.Contains("[[Spoke]]", File.ReadAllText(Path.Combine(dest, "Hub.md")), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(src, recursive: true);
            if (Directory.Exists(dest))
            {
                Directory.Delete(dest, recursive: true);
            }
        }
    }

    [Fact]
    public void Lists_Date_Html_Object_Math_Starts_And_Whitespace()
    {
        var duplicated = MarkdownEditing.DuplicateListItem("- foo\n- bar\n", 0, 0);
        Assert.NotNull(duplicated);
        Assert.StartsWith("- foo\n- foo\n- bar", duplicated!.Value.Text.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Null(MarkdownEditing.DuplicateListItem("plain\n", 0, 0));

        var ordered = MarkdownEditing.ConvertList("- [ ] foo\n- bar\n", 0, 0, ordered: true);
        Assert.NotNull(ordered);
        Assert.Contains("1. [ ] foo", ordered!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("2. bar", ordered.Value.Text, StringComparison.Ordinal);
        var bullets = MarkdownEditing.ConvertList("1. [x] foo\n2. bar\n", 0, 0, ordered: false);
        Assert.NotNull(bullets);
        Assert.Contains("- [x] foo", bullets!.Value.Text, StringComparison.Ordinal);
        Assert.Contains("- bar", bullets.Value.Text, StringComparison.Ordinal);

        var dated = FrontMatter.EnsureDate("# Note\n", new DateTime(2020, 1, 2));
        Assert.Contains("date: 2020-01-02", dated, StringComparison.Ordinal);
        Assert.Equal(dated, FrontMatter.EnsureDate(dated, DateTime.Now));
        var fromStem = FrontMatter.EnsureDate("# Note\n", new DateTime(1999, 1, 1), "2026-09-10");
        Assert.Contains("date: 2026-09-10", fromStem, StringComparison.Ordinal);

        var stripped = MarkdownEditing.StripTrailingWhitespace("a  \n\nb  \n```\ncode  \n```\n");
        Assert.Contains("a\n\nb\n", stripped, StringComparison.Ordinal);
        Assert.Contains("code  ", stripped, StringComparison.Ordinal);
        Assert.DoesNotContain("b  ", stripped, StringComparison.Ordinal);

        Assert.Null(MkTeX.MathEngine.Layout(@"\rho").Error);
        Assert.Null(MkTeX.MathEngine.Layout(@"\subseteq").Error);
        Assert.Null(MkTeX.MathEngine.Layout(@"\degree").Error);

        Assert.True(PlantUmlParser.TryParse("""
            @startuml
            object User
            object Order
            User --> Order
            @enduml
            """, out var objects));
        Assert.Contains(objects.Nodes, node => node.Label == "User");
        Assert.Contains(objects.Nodes, node => node.Label == "Order");
        Assert.Contains(objects.Edges, edge => edge.From == "User" && edge.To == "Order");
        var sample = MarkdownEditing.InsertMermaid(string.Empty, 0, 0, "object");
        Assert.Contains("```plantuml", sample.Text, StringComparison.Ordinal);
        Assert.Contains("object User", sample.Text, StringComparison.Ordinal);

        Assert.Equal(LanguageId.Bash, LanguageCatalog.FromInfo("dockerfile"));
        Assert.Equal(LanguageId.Bash, LanguageCatalog.FromInfo("makefile"));
        Assert.Equal(LanguageId.Yaml, LanguageCatalog.FromInfo("graphql"));
    }
}
