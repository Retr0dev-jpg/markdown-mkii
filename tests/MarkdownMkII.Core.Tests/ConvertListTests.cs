using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

/// <summary>Convert list changes marker widths; blocks nested in an item must move with its content column.</summary>
public class ConvertListTests
{
    [Fact]
    public void Nested_Code_Moves_With_A_Wider_Ordered_Marker()
    {
        const string text = "- one\n  ```\n  code\n  ```\n- two\n";
        var result = MarkdownEditing.ConvertList(text, 0, text.Length, ordered: true);
        Assert.NotNull(result);
        Assert.Equal("1. one\n   ```\n   code\n   ```\n2. two\n", result.Value.Text);
    }

    [Fact]
    public void Continuation_Moves_With_A_Narrower_Bullet_Marker()
    {
        const string text = "10. ten\n    more text\n11. eleven\n";
        var result = MarkdownEditing.ConvertList(text, 0, text.Length, ordered: false);
        Assert.NotNull(result);
        Assert.Equal("- ten\n  more text\n- eleven\n", result.Value.Text);
    }

    [Fact]
    public void Top_Level_Code_After_The_List_Stays_Put()
    {
        const string text = "- one\n\n```\ntop\n```\n";
        var result = MarkdownEditing.ConvertList(text, 0, text.Length, ordered: true);
        Assert.NotNull(result);
        Assert.Equal("1. one\n\n```\ntop\n```\n", result.Value.Text);
    }

    [Fact]
    public void A_Selection_Ending_Inside_Nested_Code_Moves_The_Whole_Block()
    {
        const string text = "- one\n  ```\n  code\n  ```\n";
        var end = text.IndexOf("code", StringComparison.Ordinal);
        var result = MarkdownEditing.ConvertList(text, 0, end, ordered: true);
        Assert.NotNull(result);
        Assert.Equal("1. one\n   ```\n   code\n   ```\n", result.Value.Text);
    }
}
