using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class MarkdownCitationsTests
{
    [Fact]
    public void A_Removed_Citation_Leaves_The_Bibliography()
    {
        var first = MarkdownCitations.Upsert("See [@a] and [@b].\n");
        Assert.Equal("See [@a] and [@b].\n\n## References\n\n- [@a]\n- [@b]\n", first.Text);

        var second = MarkdownCitations.Upsert(first.Text.Replace(" and [@b]", string.Empty, StringComparison.Ordinal));
        Assert.Equal("See [@a].\n\n## References\n\n- [@a]\n", second.Text);
    }

    [Fact]
    public void Citations_In_Code_Are_Not_Keys()
    {
        Assert.Equal(["a"], MarkdownCitations.Keys("See [@a].\n\n```\n[@fenced]\n```\n\nand `[@inline]`.\n"));
    }

    [Fact]
    public void The_Bibliography_Keeps_Manual_Entries_Prose_And_Subsections()
    {
        const string manual = "Intro [@a].\n\n## References\n\n- Smith, J. (2020). Manual entry.\n\n### Appendix\n\nLong appendix text.\n";
        Assert.Equal(
            "Intro [@a].\n\n## References\n\n- Smith, J. (2020). Manual entry.\n- [@a]\n\n### Appendix\n\nLong appendix text.\n",
            MarkdownCitations.Upsert(manual).Text);

        const string mixed = "See [@a] [@c].\n\n## References\n\n- [@a]\n- [@b]\n\nNote: see above.\n";
        Assert.Equal(
            "See [@a] [@c].\n\n## References\n\n- [@a]\n- [@c]\n\nNote: see above.\n",
            MarkdownCitations.Upsert(mixed).Text);

        const string empty = "Text [@a].\n\n## References\n## Next\n";
        Assert.Equal("Text [@a].\n\n## References\n\n- [@a]\n\n## Next\n", MarkdownCitations.Upsert(empty).Text);
    }

    [Fact]
    public void Every_Key_In_A_Bracket_Group_Is_Found()
    {
        Assert.Equal(
            ["a", "b", "c", "d", "e", "smith.2020"],
            MarkdownCitations.Keys("See [@a; @b], [see @c, p. 3], [-@d], [@e.] and [@smith.2020]. Mail me@x.org or [x @y](http://y)."));
    }
}
