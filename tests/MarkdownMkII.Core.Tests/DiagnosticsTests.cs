using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class DiagnosticsTests
{
    [Fact]
    public void Detects_Unclosed_Fence_And_Empty_Link()
    {
        var issues = MarkdownDiagnostics.Analyze("```csharp\nvar x = 1;\n\n[]()\n");
        Assert.Contains(issues, i => i.Code == "fence");
        Assert.Contains(issues, i => i.Code == "link");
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
            ["heading-skip", "heading", "heading", "heading"],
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
    public void HeadingRail_Plans_Marks()
    {
        var outline = TocExtractor.Extract("# One\n\n## Two\n\ntext\n");
        var marks = HeadingRail.Plan(outline, 6, 200, currentLine: 0);
        Assert.True(marks.Count >= 1);
        Assert.Contains(marks, mark => mark.Title == "One" && mark.Current);
    }
}
