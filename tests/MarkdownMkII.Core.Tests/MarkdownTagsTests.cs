using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class MarkdownTagsTests
{
    [Fact]
    public void Extracts_Hash_Tags_And_Front_Matter()
    {
        var tags = MarkdownTags.Extract(
            "---\ntags: alpha, beta\n---\n# Title\n\nSee #gamma and #gamma.\n\n```\n#notatag\n```\n",
            new Dictionary<string, string> { ["tags"] = "alpha, beta" });
        Assert.Contains("alpha", tags);
        Assert.Contains("beta", tags);
        Assert.Contains("gamma", tags);
        Assert.DoesNotContain("notatag", tags, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("Title", tags, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Anchors_Urls_Code_And_Front_Matter_Lines_Are_Not_Tags()
    {
        const string text = "---\ncolor: \"#ff0000\"\n---\n" +
            "Use `#include <x>` or `x #define`.\n" +
            "See https://x.com/#readme, <https://y.com/#anchor> and [[#Heading]].\n" +
            "Escaped \\#literal, entity &#35;hex, (#paren) and math $#m$.\n\n" +
            "    #indented code\n\n" +
            "> ```\n> #quoted code\n> ```\n\n" +
            "- [Installation](#installation)\n\n" +
            "Real #kept tag.";
        Assert.Equal(["kept"], MarkdownTags.Extract(text));
    }

    [Fact]
    public void Tags_Follow_Formatting_And_Line_Breaks()
    {
        Assert.Equal(["bold", "next", "task"], MarkdownTags.Extract("**#bold** text\n- [ ] do it #task\n  #next line"));
    }

    [Fact]
    public void Unicode_And_Nested_Tags_Are_Kept_Whole_And_Long_Ones_Are_Rejected()
    {
        var tags = MarkdownTags.Extract("#Übersicht #évènement #日本 #project/alpha #trail/ #" + new string('x', 70));
        Assert.Equal(["project/alpha", "trail", "évènement", "Übersicht", "日本"], tags);
    }

    [Fact]
    public void Front_Matter_Tags_Are_Unquoted_List_Items()
    {
        FrontMatter.TryParse("tags: [\"go\", \"web\"]\n", out var flow);
        Assert.Equal(["go", "web"], MarkdownTags.Extract(string.Empty, flow));
        FrontMatter.TryParse("tags:\n  - c#\n  - \"#ui\"\n", out var block);
        Assert.Equal(["c#", "ui"], MarkdownTags.Extract(string.Empty, block));
        FrontMatter.TryParse("tag: a b, c\n", out var plain);
        Assert.Equal(["a", "b", "c"], MarkdownTags.Extract(string.Empty, plain));
    }
}
