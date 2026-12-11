using Markdig.Extensions.CustomContainers;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class CalloutEditingTests
{
    [Fact]
    public void CycleCalloutKind_Uses_The_Picker_Kinds_And_Keeps_The_Title()
    {
        Assert.Equal(["info", "warning", "danger", "tip", "note", "abstract"], MarkdownEditing.CalloutKinds);
        Assert.Equal(":::abstract\nx\n:::\n", Cycle(":::note\nx\n:::\n"));
        Assert.Equal(":::info\nx\n:::\n", Cycle(":::abstract\nx\n:::\n"));
        Assert.Equal(":::danger Custom title\nx\n:::\n", Cycle(":::warning Custom title\nx\n:::\n"));
        Assert.Equal("  ::::info\nx\n::::\n", Cycle("  ::::custom\nx\n::::\n"));
    }

    private static string Cycle(string text) => MarkdownEditing.CycleCalloutKind(text, 0, 0)!.Value.Text;
}
