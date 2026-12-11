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
}
