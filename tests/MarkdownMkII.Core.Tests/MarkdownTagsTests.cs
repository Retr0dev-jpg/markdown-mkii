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
}
