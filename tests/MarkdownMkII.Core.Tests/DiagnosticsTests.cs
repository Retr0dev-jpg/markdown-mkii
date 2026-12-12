using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class DiagnosticsTests
{
    [Fact]
    public void Detects_Unclosed_Fence_And_Empty_Link()
    {
        // An unclosed fence runs to the end of the note, so the empty link must come before it.
        var issues = MarkdownDiagnostics.Analyze("[]()\n\n```csharp\nvar x = 1;\n");
        Assert.Contains(issues, i => i.Code == "fence" && i.Line == 2);
        Assert.Contains(issues, i => i.Code == "link" && i.Line == 0);
    }

    [Fact]
    public void Detects_Single_Trailing_Space_But_Not_Hard_Break()
    {
        var trailing = MarkdownDiagnostics.Analyze("hello \n");
        Assert.Contains(trailing, i => i.Code == "whitespace");
        var hardBreak = MarkdownDiagnostics.Analyze("hello  \n");
        Assert.DoesNotContain(hardBreak, i => i.Code == "whitespace");
        var inFence = MarkdownDiagnostics.Analyze("```\ncode \n```\n");
        Assert.DoesNotContain(inFence, i => i.Code == "whitespace");
    }

    [Fact]
    public void Detects_Duplicate_Headings()
    {
        var issues = MarkdownDiagnostics.Analyze("# Hello\n\ntext\n\n# Hello\n");
        Assert.Contains(issues, i => i.Code == "heading");
    }

    [Fact]
    public void Detects_Skipped_Heading_Levels()
    {
        var issues = MarkdownDiagnostics.Analyze("# Hello\n\n### Nested\n");
        Assert.Contains(issues, i => i.Code == "heading-skip");
        var ok = MarkdownDiagnostics.Analyze("# Hello\n\n## Nested\n");
        Assert.DoesNotContain(ok, i => i.Code == "heading-skip");
    }

    [Fact]
    public void Detects_Empty_Image_Alt()
    {
        var issues = MarkdownDiagnostics.Analyze("![ok](a.png)\n![](b.png)\n");
        Assert.Contains(issues, i => i.Code == "alt");
        Assert.DoesNotContain(
            MarkdownDiagnostics.Analyze("![cat](b.png)\n"),
            i => i.Code == "alt");
    }

    // Next issue (F8) takes the first issue after the caret, so the list must follow the text.
    [Fact]
    public void Issues_Are_Ordered_By_Line()
    {
        var issues = MarkdownDiagnostics.Analyze("# Title\n\na \n\n#### Deep\n\n![](pic.png)\n\n[]()\n\n# Title\n");
        Assert.True(issues.Count >= 4);
        Assert.Equal(issues.Select(issue => issue.Line).Order(), issues.Select(issue => issue.Line));
    }

    [Fact]
    public void Parsed_Document_Reuses_Its_Outline_For_The_Same_Issues()
    {
        var path = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"), "doc.md");
        const string text = "# One\n\n### Skipped\n\n# One\n\nSee [[#One]], [[#Missing]], [[#^blk]] and [[#^gone]].\n\nBlock text ^blk\n";
        var parsed = DocumentParser.Parse(text, path);
        Assert.Equal(MarkdownDiagnostics.Analyze(text, path), parsed.Diagnostics);
        Assert.Equal(
            ["heading-skip", "heading", "wiki-heading", "wiki-heading"],
            parsed.Diagnostics.Select(issue => issue.Code));
        Assert.Equal([2, 4, 6, 6], parsed.Diagnostics.Select(issue => issue.Line));
    }

    [Theory]
    [InlineData("- ```bash\n  npm i\n  ```\n")]
    [InlineData("1. ```js\n   run();\n   ```\n")]
    [InlineData("> ```\n> code\n> ```\n")]
    [InlineData("Use ``a`b`` for a literal tick\n")]
    [InlineData("An escaped \\` is not code\n")]
    [InlineData("Text\n\n    indented ` code\n")]
    public void Valid_Code_Gives_No_Fence_Or_Backtick_Warning(string text)
        => Assert.DoesNotContain(MarkdownDiagnostics.Analyze(text), issue => issue.Code is "fence" or "code");

    [Fact]
    public void Unclosed_Fence_In_A_List_Item_And_A_Stray_Backtick_Are_Reported_On_Their_Line()
    {
        Assert.Contains(MarkdownDiagnostics.Analyze("Intro\n\n- ```bash\n  npm i\n"), issue => issue.Code == "fence" && issue.Line == 2);
        Assert.Contains(MarkdownDiagnostics.Analyze("# Title\n\nPress the ` key\n"), issue => issue.Code == "code" && issue.Line == 2);
    }

    [Fact]
    public void Trailing_Whitespace_Follows_The_Real_Code_Blocks()
    {
        var issues = MarkdownDiagnostics.Analyze("- ```bash\n  npm i \n  ```\n\nText \n\n    code \n");
        Assert.Equal([4], issues.Where(issue => issue.Code == "whitespace").Select(issue => issue.Line));
    }

    [Fact]
    public void Link_And_Image_Examples_In_Code_Are_Not_Checked()
    {
        var path = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"), "doc.md");
        var issues = MarkdownDiagnostics.Analyze("```md\n![](logo.png)\n[]()\n```\n\nUse `![](x.png)` or `[]()`.\n", path);
        Assert.DoesNotContain(issues, issue => issue.Code is "link" or "alt" or "image");
    }

    [Fact]
    public void Image_Titles_And_Angle_Brackets_Are_Not_Part_Of_The_Path()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "logo.png"), [0x89]);
            File.WriteAllBytes(Path.Combine(folder, "my image.png"), [0x89]);
            var document = Path.Combine(folder, "doc.md");
            var issues = MarkdownDiagnostics.Analyze(
                "![logo](logo.png \"Logo\")\n\n![logo](logo.png 'Logo')\n\n![x](<my image.png>)\n\n![gone](gone.png \"Gone\")\n", document);
            Assert.Equal([6], issues.Where(issue => issue.Code == "image").Select(issue => issue.Line));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Network_Images_Are_Never_Probed()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"));
        // A missing device or UNC path is reported only if the file system was asked about it. Markdown reads a
        // doubled backslash as one, so the prefixes are written doubled to reach the parser as \\?\ and \\server.
        var device = @"\\\\?\" + Path.Combine(folder, "absent.png");
        var issues = MarkdownDiagnostics.Analyze(
            "![x](<" + device + ">) ![y](<\\\\\\\\server\\share\\absent.png>) ![z](//server/share/absent.png)\n", Path.Combine(folder, "doc.md"));
        Assert.DoesNotContain(issues, issue => issue.Code == "image");
    }

    [Fact]
    public void Web_Data_And_Script_Images_Are_Not_Reported_Missing()
    {
        var path = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"), "doc.md");
        var issues = MarkdownDiagnostics.Analyze(
            "![a](https://example.com/a.png) ![b](data:image/png;base64,AAAA) ![c](javascript:alert(1)) ![d](gone.png)\n", path);
        Assert.Equal(["gone.png"], issues.Where(issue => issue.Code == "image").Select(issue => issue.Subject));
    }

    [Fact]
    public void Archive_Note_Checks_Links_To_Its_Own_Headings()
    {
        var issues = MarkdownDiagnostics.Analyze("# Introduction\n\nSee [[#Introdution]], [[#Introduction]] and [[Other#X]].\n");
        Assert.Equal(new MarkdownIssue(2, "wiki-heading", "Introdution"), Assert.Single(issues));
    }

    // Core holds no interface text: each issue has a stable code and the name it is about, and the app words it.
    [Fact]
    public void Issues_Carry_A_Code_And_Their_Subject()
    {
        var path = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"), "doc.md");
        var issues = MarkdownDiagnostics.Analyze("# A\n\n### B\n\n# A\n\n[[Missing]] [[#Nope]] ![x](gone.png) ![](y.png)\n", path);
        Assert.Equal(
            [
                new MarkdownIssue(2, "heading-skip", "B"),
                new MarkdownIssue(4, "heading", "A"),
                new MarkdownIssue(6, "image", "gone.png"),
                new MarkdownIssue(6, "alt"),
                new MarkdownIssue(6, "image", "y.png"),
                new MarkdownIssue(6, "wiki", "Missing"),
                new MarkdownIssue(6, "wiki-heading", "Nope")
            ],
            issues);
    }

    // The preview links these files as written, so the diagnostics must not call them missing; an embed shows only text.
    [Fact]
    public void Wikilinks_Resolve_Like_The_Preview()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var file in new[] { "LICENSE", "notes.txt", "README.markdown", "report.docx", "other.md" })
            {
                File.WriteAllText(Path.Combine(folder, file), "# Top\n");
            }

            var fromRoot = "/" + Path.GetRelativePath(Path.GetPathRoot(folder)!, folder).Replace('\\', '/') + "/other";
            var issues = MarkdownDiagnostics.Analyze(
                "[[LICENSE]] [[notes.txt#Top]] [[README.markdown]] [[report.docx]] [[other]] [[" + fromRoot + "]] [[gone]]\n\n" +
                "![[notes.txt]] ![[LICENSE]] ![[report.docx]]\n",
                Path.Combine(folder, "doc.md"));
            Assert.Equal([new MarkdownIssue(0, "wiki", "gone"), new MarkdownIssue(2, "wiki", "report.docx")], issues);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Media_Fragments_And_Huge_Notes_Are_Not_Read_For_Headings()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "lecture.mp4"), new byte[4096]);
            File.WriteAllBytes(Path.Combine(folder, "report.pdf"), new byte[4096]);
            File.WriteAllText(Path.Combine(folder, "big.md"), "# Only\n" + new string('x', 2_100_000));
            var issues = MarkdownDiagnostics.Analyze(
                "![[lecture.mp4#t=60]] [[report.pdf#page=3]] [[big#Missing]]\n", Path.Combine(folder, "doc.md"));
            Assert.Empty(issues);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Headings_Of_Other_Notes_Are_Read_Again_Only_When_The_File_Changes()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var other = Path.Combine(folder, "other.md");
            File.WriteAllText(other, "# A\n");
            var written = File.GetLastWriteTimeUtc(other);
            Assert.Empty(MarkdownDiagnostics.Analyze("[[other#A]]\n", Path.Combine(folder, "doc1.md")));

            // Same length and time: the cached headings answer; the edit is seen once the time moves. Each step uses
            // another document, which probes its links afresh.
            File.WriteAllText(other, "# B\n");
            File.SetLastWriteTimeUtc(other, written);
            Assert.Empty(MarkdownDiagnostics.Analyze("[[other#A]]\n", Path.Combine(folder, "doc2.md")));
            File.SetLastWriteTimeUtc(other, written.AddSeconds(5));
            Assert.Single(MarkdownDiagnostics.Analyze("[[other#A]]\n", Path.Combine(folder, "doc3.md")));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    // Reparses run after every typing pause: a document reuses what its links found for a few seconds, so a note on
    // a mapped network drive does not cost a round trip per link per pause.
    [Fact]
    public void Wikilink_Targets_Are_Probed_At_Most_Every_Few_Seconds()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mkii-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "other.md"), "# A\n");
            const string links = "[[other]] [[other#A]]\n";
            var document = Path.Combine(folder, "doc.md");
            Assert.Empty(MarkdownDiagnostics.Analyze(links, document));

            File.Delete(Path.Combine(folder, "other.md"));
            Assert.Empty(MarkdownDiagnostics.Analyze(links, document));
            Assert.Equal(["wiki", "wiki"], MarkdownDiagnostics.Analyze(links, Path.Combine(folder, "fresh.md")).Select(issue => issue.Code));

            // Locking forgets them with the other caches of local files.
            Markdown.WikiIndex.ClearHeadingCache();
            Assert.Equal(["wiki", "wiki"], MarkdownDiagnostics.Analyze(links, document).Select(issue => issue.Code));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
