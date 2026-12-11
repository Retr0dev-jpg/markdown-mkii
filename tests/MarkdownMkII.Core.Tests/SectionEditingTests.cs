using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class SectionEditingTests
{
    [Fact]
    public void DuplicateHeadingSection_At_The_End_Starts_The_Copy_On_A_New_Line()
    {
        var copy = MarkdownEditing.DuplicateHeadingSection("# A\ntext", 0)!.Value;
        Assert.Equal("# A\ntext\n# A\ntext", copy.Text);
        Assert.Equal("# A\ntext", copy.Text.Substring(copy.SelectionStart, copy.SelectionLength));

        Assert.Equal("# A\r\ntext\r\n# A\r\ntext", MarkdownEditing.DuplicateHeadingSection("# A\r\ntext", 0)!.Value.Text);
        Assert.Equal("# A\nx\n# A\nx\n# B\ny", MarkdownEditing.DuplicateHeadingSection("# A\nx\n# B\ny", 0)!.Value.Text);
    }

    [Fact]
    public void MoveHeadingSection_Without_A_Sibling_Leaves_The_Text_Unchanged()
    {
        const string text = "# Title\n## A\ntext";
        var caret = text.IndexOf("## A", StringComparison.Ordinal);

        var up = MarkdownEditing.MoveHeadingSection(text, caret, -1)!.Value;
        Assert.Equal(text, up.Text);
        Assert.Equal(caret, up.SelectionStart);
        Assert.Equal(text, MarkdownEditing.MoveHeadingSection(text, caret, 1)!.Value.Text);
        Assert.Null(MarkdownEditing.MoveHeadingSection("no headings\nhere", 0, 1));
    }

    [Fact]
    public void MoveHeadingSection_Swaps_Only_Headings_With_The_Same_Nesting()
    {
        const string text = "## One\nintro\n> ## Quoted\n> body\n\noutro\n## Two\ntwo body\n";
        const string swapped = "## Two\ntwo body\n## One\nintro\n> ## Quoted\n> body\n\noutro\n";
        Assert.Equal(swapped, MarkdownEditing.MoveHeadingSection(text, text.IndexOf("intro", StringComparison.Ordinal), 1)!.Value.Text);
        Assert.Equal(swapped, MarkdownEditing.MoveHeadingSection(text, text.IndexOf("two body", StringComparison.Ordinal), -1)!.Value.Text);

        const string quoted = "## One\n> ## A\n> a\n> ## B\n> b\n## Two\n";
        Assert.Equal("## One\n> ## B\n> b\n> ## A\n> a\n## Two\n", MarkdownEditing.MoveHeadingSection(quoted, quoted.IndexOf("> a", StringComparison.Ordinal), 1)!.Value.Text);
        Assert.Equal(quoted, MarkdownEditing.MoveHeadingSection(quoted, quoted.IndexOf("> b", StringComparison.Ordinal), 1)!.Value.Text);
    }

    [Fact]
    public void UnwrapDetails_Only_Unwraps_The_Innermost_Block_Around_The_Caret()
    {
        const string text = "<details>\n<summary>X</summary>\n\nbody\n</details>\n\nOther para";
        Assert.Null(MarkdownEditing.UnwrapDetails(text, text.IndexOf("Other", StringComparison.Ordinal)));
        Assert.Null(MarkdownEditing.UnwrapDetails("Intro\n\n" + text, 0));
        Assert.Equal("body\n\nOther para", MarkdownEditing.UnwrapDetails(text, text.IndexOf("body", StringComparison.Ordinal))!.Value.Text);

        const string nested = "<details>\n<summary>Outer</summary>\n\n<details>\n<summary>Inner</summary>\n\nin\n</details>\n\nafter\n</details>\n";
        Assert.Equal(
            "<details>\n<summary>Inner</summary>\n\nin\n</details>\n\nafter\n",
            MarkdownEditing.UnwrapDetails(nested, nested.IndexOf("after", StringComparison.Ordinal))!.Value.Text);
        Assert.Equal(
            "<details>\n<summary>Outer</summary>\n\nin\n\nafter\n</details>\n",
            MarkdownEditing.UnwrapDetails(nested, nested.IndexOf("in\n", StringComparison.Ordinal))!.Value.Text);

        Assert.Equal("x\n", MarkdownEditing.UnwrapDetails("<details open>\n<summary>S</summary>\n\nx\n</details>\n", 20)!.Value.Text);
        Assert.Null(MarkdownEditing.UnwrapDetails("```\n<details>\nx\n</details>\n```\n", 15));
        Assert.Null(MarkdownEditing.UnwrapDetails("Use `<details>` and `</details>` here", 8));
    }

    [Fact]
    public void ToSetextHeading_Keeps_The_Paragraph_Above_Out_Of_The_Heading()
    {
        var setext = MarkdownEditing.ToSetextHeading("Intro text\n# Title\n", "Intro text\n".Length)!.Value;

        Assert.Equal("Intro text\n\nTitle\n=====\n", setext.Text);
        Assert.Equal("Title", setext.Text.Substring(setext.SelectionStart, setext.SelectionLength));
        Assert.Equal("Title", Assert.Single(TocExtractor.Extract(setext.Text)).Title);
        Assert.Equal("Intro\n\nTitle\n=====\n", MarkdownEditing.ToSetextHeading("Intro\n\n# Title\n", 8)!.Value.Text);
    }

    [Fact]
    public void ToSetextHeading_Drops_The_Atx_Closing_Sequence()
    {
        Assert.Equal("Title\n=====\n", MarkdownEditing.ToSetextHeading("# Title #\n", 0)!.Value.Text);
        Assert.Equal("Sub\n---\n", MarkdownEditing.ToSetextHeading("## Sub ##  \n", 0)!.Value.Text);
        Assert.Equal("C#\n===\n", MarkdownEditing.ToSetextHeading("# C#\n", 0)!.Value.Text);
        Assert.Equal("A \\#\n====\n", MarkdownEditing.ToSetextHeading("# A \\#\n", 0)!.Value.Text);
    }

    [Fact]
    public void NormalizeListMarkers_Leaves_Rules_And_Unclosed_Code_Alone()
    {
        Assert.Equal("Text\n\n* * *\n\n- item\n", MarkdownEditing.NormalizeListMarkers("Text\n\n* * *\n\n* item\n").Text);
        Assert.Equal("*  *\t*\n", MarkdownEditing.NormalizeListMarkers("*  *\t*\n").Text);
        Assert.Equal("- a\n```\n* bullet\n", MarkdownEditing.NormalizeListMarkers("* a\n```\n* bullet\n").Text);
    }

    [Fact]
    public void Setext_Commands_Only_Change_A_Real_Heading()
    {
        const string front = "---\ntitle: x\n---\n# Note\n";
        Assert.Null(MarkdownEditing.FromSetextHeading(front, front.IndexOf("title", StringComparison.Ordinal)));

        const string fenced = "```bash\n# comment\n```\n# Real\n";
        Assert.Null(MarkdownEditing.ToSetextHeading(fenced, fenced.IndexOf("# comment", StringComparison.Ordinal)));
        Assert.Equal("```bash\n# comment\n```\n\nReal\n====\n", MarkdownEditing.ToSetextHeading(fenced, fenced.IndexOf("# Real", StringComparison.Ordinal))!.Value.Text);
    }

    [Fact]
    public void WrapDetails_Escapes_And_Shortens_The_Summary_On_Character_Boundaries()
    {
        var line = new string('a', 79) + "😀 more";
        Assert.Contains("<summary>" + new string('a', 79) + "😀</summary>", MarkdownEditing.WrapDetails(line, 0, line.Length).Text);
        Assert.Contains("<summary>a &lt;b&gt; &amp; c</summary>", MarkdownEditing.WrapDetails("a <b> & c", 0, 9).Text);
    }
}
