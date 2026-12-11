using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class FindReplaceTests
{
    [Fact]
    public void Finds_Wraps_And_Replaces()
    {
        var text = "Alpha alpha ALPHA";
        var options = new FindReplaceOptions { MatchCase = false, WrapAround = true };
        var all = FindReplace.FindAll(text, "alpha", options);
        Assert.Equal(3, all.Count);
        var previous = FindReplace.FindPrevious(text, "alpha", 6, options);
        Assert.NotNull(previous);
        Assert.Equal(0, previous.Value.Start);
        var (replaced, count) = FindReplace.ReplaceAll(text, "alpha", "beta", options);
        Assert.Equal(3, count);
        Assert.DoesNotContain("alpha", replaced, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Regex_Finds_And_Invalid_Pattern_Is_Empty()
    {
        var matches = FindReplace.FindAll("a1 b22 c", @"\d+", new FindReplaceOptions { UseRegex = true });
        Assert.Equal(2, matches.Count);
        var invalid = FindReplace.FindAll("abc", "(", new FindReplaceOptions { UseRegex = true });
        Assert.Empty(invalid);
        var (replaced, count) = FindReplace.ReplaceAll("a1 b22", @"(\d+)", "N$1", new FindReplaceOptions { UseRegex = true });
        Assert.Equal(2, count);
        Assert.Equal("aN1 bN22", replaced);
    }

    [Fact]
    public void WholeWord_Skips_Substrings()
    {
        var matches = FindReplace.FindAll("cat catalog", "cat", new FindReplaceOptions { WholeWord = true });
        Assert.Single(matches);
        Assert.Equal(0, matches[0].Start);
    }

    [Fact]
    public void Restricts_To_Selection_Range()
    {
        var text = "alpha beta alpha";
        var options = new FindReplaceOptions { RangeStart = 6, RangeLength = 4 };
        var matches = FindReplace.FindAll(text, "alpha", options);
        Assert.Empty(matches);
        var inRange = FindReplace.FindAll(text, "beta", options);
        Assert.Single(inRange);
        var (replaced, count) = FindReplace.ReplaceAll(text, "a", "X", new FindReplaceOptions { RangeStart = 0, RangeLength = 5 });
        Assert.Equal(2, count);
        Assert.StartsWith("XlphX", replaced);
        Assert.Contains("beta", replaced, StringComparison.Ordinal);
    }

    [Fact]
    public void Regex_Anchors_Match_Each_Line()
    {
        const string text = "## One\ntext  \n## Two\nmore \n## Three";
        var options = new FindReplaceOptions { UseRegex = true };
        Assert.Equal(3, FindReplace.FindAll(text, "^## ", options).Count);
        var (stripped, count) = FindReplace.ReplaceAll(text, "[ \\t]+$", "", options);
        Assert.Equal(2, count);
        Assert.Equal("## One\ntext\n## Two\nmore\n## Three", stripped);
    }

    [Theory]
    [InlineData("cafe\u0301 latte", "cafe")]
    [InlineData("\U0001D400x", "x")]
    [InlineData("x\U0001D400", "x")]
    public void WholeWord_Treats_Combining_Marks_And_Supplementary_Letters_As_Word_Characters(string text, string query)
        => Assert.Empty(FindReplace.FindAll(text, query, new FindReplaceOptions { WholeWord = true }));

    [Fact]
    public void ReplaceMatch_Uses_Captures_And_Rejects_Stale_Selections()
    {
        var options = new FindReplaceOptions { UseRegex = true };
        var edit = FindReplace.ReplaceMatch("a1 b22", @"(\d+)", "<$1>", new FindMatch(1, 1), options);
        Assert.NotNull(edit);
        Assert.Equal("a<1> b22", edit.Value.Text);
        Assert.Equal(1, edit.Value.SelectionStart);
        Assert.Equal(3, edit.Value.SelectionLength);
        Assert.Null(FindReplace.ReplaceMatch("a1 b22", @"(\d+)", "x", new FindMatch(0, 2), options));
    }

    [Fact]
    public void Literal_Replacement_Keeps_Dollar_Signs()
    {
        var (text, count) = FindReplace.ReplaceAll("cost 5", "5", "$5", new FindReplaceOptions());
        Assert.Equal(1, count);
        Assert.Equal("cost $5", text);
    }

    [Fact]
    public void Empty_Regex_Matches_Are_Ignored()
    {
        var options = new FindReplaceOptions { UseRegex = true };
        Assert.Empty(FindReplace.FindAll("abc", "x*", options));
        Assert.Equal(("abc", 0), FindReplace.ReplaceAll("abc", "^", "> ", options));
    }

    [Fact]
    public void A_Regex_That_Times_Out_Replaces_Nothing()
    {
        var text = new string('a', 40) + "!";
        Assert.Equal((text, 0), FindReplace.ReplaceAll(text, "(a+)+$", "x", new FindReplaceOptions { UseRegex = true }));
    }

    [Fact]
    public void Without_Wrap_Around_The_Search_Stops_At_The_Ends()
    {
        var options = new FindReplaceOptions { WrapAround = false };
        Assert.Null(FindReplace.FindNext("one two one", "one", 9, options));
        Assert.Null(FindReplace.FindPrevious("one two one", "one", 0, options));
        Assert.Equal(new FindMatch(8, 3), FindReplace.FindNext("one two one", "one", 1, options));
    }
}
