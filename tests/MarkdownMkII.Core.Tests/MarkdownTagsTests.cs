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
}
